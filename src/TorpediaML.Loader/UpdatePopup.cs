using Brutal.Numerics;
using Torpedia;
using Torpedia.Ui;

namespace TorpediaML;

/// <summary>
/// The game popup that offers a newer TorpediaML, downloads it with progress and offers a restart. It goes in the game's
/// own popup queue, so it waits behind any popup the game is already showing. Drawn on the game's main thread; the
/// download updates its state from a background thread.
/// </summary>
internal sealed class UpdatePopup : Popup
{
    private enum State
    {
        Available,
        GoBack,
        Downloading,
        Ready,
        Failed,
    }

    private static readonly GameString _viewRelease = GameString.GetOrCreate("TorpediaML.Update.ViewRelease", "View release");

    private static readonly GameString _skip = GameString.GetOrCreate("TorpediaML.Update.Skip", "Skip this version");

    private static readonly GameString _later = GameString.GetOrCreate("TorpediaML.Update.Later", "Later");

    private static readonly GameString _update = GameString.GetOrCreate("TorpediaML.Update.Update", "Update");

    private static readonly GameString _cancel = GameString.GetOrCreate("TorpediaML.Update.Cancel", "Cancel");

    private static readonly GameString _restart = GameString.GetOrCreate("TorpediaML.Update.Restart", "Restart now");

    private static readonly GameString _okay = GameString.GetOrCreate("TorpediaML.Update.Okay", "OK");

    private static readonly GameString _goBack = GameString.GetOrCreate("TorpediaML.Update.GoBack", "Go back");

    // The button indices in OnFooterClicked follow these arrays.
    private static readonly GameString[] _availableFooter = [_viewRelease, _skip, _later, _update];

    // A go-back has no Skip: each check offers it again until it is accepted.
    private static readonly GameString[] _goBackFooter = [_viewRelease, _later, _goBack];

    private static readonly GameString[] _downloadingFooter = [_cancel];

    private static readonly GameString[] _readyFooter = [_later, _restart];

    private static readonly GameString[] _failedFooter = [_viewRelease, _okay];

    private readonly Release _release;

    private volatile State _state;

    private volatile int _percent;

    private volatile string _failure = "";

    private CancellationTokenSource? _download;

    private UpdatePopup(Release release)
        : base("TorpediaML update")
    {
        _release = release;
        _state = Updater.ParseTag(release.Tag, preview: true) < Updater.Current ? State.GoBack : State.Available;
    }

    protected override bool ReadingBody => true;

    protected override GameString[] FooterLabels => _state switch
    {
        State.Available => _availableFooter,
        State.GoBack => _goBackFooter,
        State.Downloading => _downloadingFooter,
        State.Ready => _readyFooter,
        _ => _failedFooter,
    };

    private string Message => _state switch
    {
        State.Available => $"TorpediaML {_release.Tag} is available. You have {Updater.Current}."
            + (_release.Notes is null ? " See the release page for the changes." : ""),
        State.GoBack => $"You have the preview TorpediaML {Updater.Current} and preview versions are off. Go back to {_release.Tag}, the latest release?",
        State.Downloading => $"Downloading {_percent}%",
        State.Ready => "The update is ready. Restart the game to finish.",
        _ => _failure,
    };

    private bool ShowsNotes => (_state is State.Available or State.GoBack) && _release.Notes is not null;

    private static float NotesHeight => 300f * UiMetrics.UiScale;

    public static void Open(Release release) => Push(new UpdatePopup(release));

    protected override float2 MeasureBody(float textRoom)
    {
        float2 message = TextWidgets.MeasureReading(Message, textRoom);
        return ShowsNotes
            ? new float2(MathF.Max(message.X, 560f * UiMetrics.UiScale), message.Y + NotesHeight)
            : message;
    }

    protected override void DrawContent()
    {
        TextWidgets.Reading(Message, TextColourId.Body, TextBlock(Align.Centre), ReadingFace.Body, Align.Centre);
        if (ShowsNotes)
        {
            PanelWidgets.BeginScrollRegion("TorpediaML.Notes", new float2(BodyWidth, NotesHeight));
            TextWidgets.Text(_release.Notes!, 0f, wrap: true);
            PanelWidgets.EndScrollRegion();
        }
    }

    protected override void OnFooterClicked(int index)
    {
        switch (_state, index)
        {
            case (State.Available or State.GoBack or State.Failed, 0):
                Updater.OpenInBrowser(Updater.ReleaseUrl(_release.Tag));
                break;
            case (State.Available, 1):
                Close(() => Updater.Skip(_release.Tag));
                break;
            case (State.Available, 3) or (State.GoBack, 2):
                Download();
                break;
            case (State.Downloading, 0):
                _download?.Cancel();
                Active = false;
                break;
            case (State.Ready, 1):
                Close(Updater.Restart);
                break;
            default:
                Active = false;
                break;
        }
    }

    // Runs the action and closes the popup, or shows why the action failed.
    private void Close(Action action)
    {
        try
        {
            action();
            Active = false;
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    private void Download()
    {
        CancellationTokenSource cancel = new();
        _download = cancel;
        _percent = 0;
        _state = State.Downloading;
        Task.Run(async () =>
        {
            try
            {
                await Updater.Stage(_release.Tag, percent => _percent = percent, cancel.Token);
                _state = State.Ready;
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                LogFile.Write("update download cancelled");
            }
            catch (Exception e)
            {
                Fail(e);
            }
        });
    }

    private void Fail(Exception e)
    {
        LogFile.Error("update failed: " + e);
        _failure = "The update failed: " + e.Message.ReplaceLineEndings(" ");
        _state = State.Failed;
    }
}
