using System.Reflection;
using Brutal.Numerics;
using Torpedia;
using Torpedia.Ui;

namespace TorpediaML;

/// <summary>
/// The game popup that lists the mods with a newer release in a table, and the mods that enabled mods require and that
/// are not installed, are disabled or are at a version outside a range. The player checks the mods to update and presses
/// Update: each checked mod is downloaded with a loading bar, checked and staged, and its row then says Ready or Not
/// updated. A mod that only needs enabling is ready at once. Once at least one is ready the popup offers a restart, as
/// staged mods replace the installed ones only at the next start. Closing the popup enables the ready mods that were
/// disabled, and disables every enabled mod with a required mod listed here that is not ready. The table scrolls once it has more rows than fit. It goes in the game's own popup queue and is drawn on
/// the game's main thread; the install run updates the rows from a background thread.
/// </summary>
internal sealed class ModUpdatePopup : Popup
{
    private enum State
    {
        Idle,
        Waiting,
        Downloading,
        Asking,
        Ready,
        Failed,
    }

    // The rows shown before the table scrolls.
    private const int _visibleRows = 10;

    private static readonly GameString _viewRelease = GameString.GetOrCreate("TorpediaML.ModUpdates.ViewRelease", "View release");

    private static readonly GameString _close = GameString.GetOrCreate("TorpediaML.ModUpdates.Close", "Close");

    private static readonly GameString _later = GameString.GetOrCreate("TorpediaML.ModUpdates.Later", "Later");

    private static readonly GameString _restart = GameString.GetOrCreate("TorpediaML.ModUpdates.Restart", "Restart now");

    private static readonly GameString _cancel = GameString.GetOrCreate("TorpediaML.ModUpdates.Cancel", "Cancel");

    private static readonly GameString _skip = GameString.GetOrCreate("TorpediaML.ModUpdates.Skip", "Skip this mod");

    private static readonly GameString _accept = GameString.GetOrCreate("TorpediaML.ModUpdates.Accept", "Accept");

    private static readonly GameString[] _runningFooter = [_cancel];

    // Skip is last, the button Enter presses, so a warning is never accepted by Enter.
    private static readonly GameString[] _askingFooter = [_accept, _skip];

    private static readonly TableColumn[] _columns =
        [TableColumn.Fixed, TableColumn.Stretch(), TableColumn.Fixed, TableColumn.Fixed, TableColumn.Fixed];

    private static readonly string[] _headers = ["", "Mod", "Installed", "Latest", ""];

    // The button indices in OnFooterClicked follow these arrays; index 1 of both is the Update button, labelled with the
    // number of checked mods.
    private readonly GameString[] _idleFooter = [_close, _close];

    private readonly GameString[] _readyFooter = [_later, _close, _restart];

    // The Update button's label for each number of checked mods.
    private readonly GameString[] _updateLabels;

    private readonly Row[] _rows;

    private readonly object _scan;

    private readonly IEnumerable<(string Id, bool Enabled)> _manifest;

    private readonly IReadOnlyDictionary<string, string> _folders;

    // Every enabled mod as it will be once the mods made ready in this popup are applied. Read and written only by the
    // install run, and only one run is active at a time.
    private Dictionary<string, ModFacts>? _enabled;

    private volatile bool _running;

    // The warning the player is asked to accept, and the answer the install run waits for.
    private volatile string? _question;

    private TaskCompletionSource<bool>? _answer;

    private CancellationTokenSource? _cancelRun;

    private ModUpdatePopup(List<ModUpdate> updates, object scan, IEnumerable<(string Id, bool Enabled)> manifest, IReadOnlyDictionary<string, string> folders)
        : base("Mod updates")
    {
        _rows = [.. updates.Select(update => new Row(update))];
        _scan = scan;
        _manifest = manifest;
        _folders = folders;
        _updateLabels = new GameString[_rows.Length + 1];
        _updateLabels[0] = GameString.GetOrCreate("TorpediaML.ModUpdates.Update", "Update selected");
        for (int i = 1; i < _updateLabels.Length; i++)
        {
            _updateLabels[i] = GameString.GetOrCreate("TorpediaML.ModUpdates.Update" + i, i == 1 ? "Update 1 mod" : $"Update {i} mods");
        }
    }

    protected override bool ReadingBody => true;

    protected override GameString[] FooterLabels
    {
        get
        {
            if (_question is not null)
            {
                return _askingFooter;
            }
            if (_running)
            {
                return _runningFooter;
            }
            GameString[] footer = AnyReady ? _readyFooter : _idleFooter;
            footer[1] = _updateLabels[CheckedCount];
            return footer;
        }
    }

    // The Update button is disabled while no mod is checked.
    protected override uint FooterDisabledMask => _question is null && !_running && CheckedCount == 0 ? 1u << 1 : 0u;

    private static float ButtonHeight => ButtonWidgets.MeasureButton(_viewRelease.DisplayString, default).Y;

    private static float ReasonsHeight => 120f * UiMetrics.UiScale;

    private bool AnyReady => Array.Exists(_rows, row => row.State == State.Ready);

    private bool AnyFailed => Array.Exists(_rows, row => row.State == State.Failed);

    private int CheckedCount => _rows.Count(row => row.Checked && row.Checkable);

    private string Message
    {
        get
        {
            if (_question is string question)
            {
                return question + " Accept, or skip this mod.";
            }
            if (_running)
            {
                return "Updating the checked mods.";
            }
            int ready = _rows.Count(row => row.State == State.Ready);
            if (ready > 0)
            {
                return (ready == 1 ? "1 mod is ready." : $"{ready} mods are ready.")
                    + " Restart the game to use the new versions, or they are used the next time you start it."
                    + DisableNote;
            }
            int required = _rows.Count(row => row.Update.RequiredBy is not null);
            int newer = _rows.Length - required;
            return (newer == 0 ? "" : newer == 1 ? "1 mod has a newer release. " : $"{newer} mods have a newer release. ")
                + (required == 0 ? ""
                    : (required == 1 ? "1 mod that an enabled mod requires is" : $"{required} mods that enabled mods require are")
                        + " not installed, disabled or at a version that does not fit. Check a mod to download or enable it.")
                + DisableNote
                + (Array.Exists(_rows, row => row.Update.GoBack)
                    ? " A mod marked go back is replaced with a lower version. A save made with the installed version may not load with it."
                    : "");
        }
    }

    private (HashSet<string> Disable, List<string> Enable) Closing =>
        ModInstall.Closing([.. _rows.Select(row => (row.Update, row.State == State.Ready))]);

    private string DisableNote =>
        Closing.Disable is { Count: > 0 } unmet
            ? $" Closing this disables {string.Join(", ", unmet)}, which cannot load without a mod listed here that is not ready."
            : "";

    private float TableHeight =>
        TableWidgets.LineRowHeight() + (TableWidgets.ContentRowHeight(ButtonHeight) * Math.Min(_rows.Length, _visibleRows));

    public static void Open(List<ModUpdate> updates, object scan, IEnumerable<(string Id, bool Enabled)> manifest, IReadOnlyDictionary<string, string> folders) =>
        Push(new ModUpdatePopup(updates, scan, manifest, folders));

    protected override float2 MeasureBody(float textRoom)
    {
        float2 message = TextWidgets.MeasureReading(Message, textRoom);
        float selectAll = ButtonHeight;
        return new float2(
            MathF.Max(message.X, 560f * UiMetrics.UiScale),
            message.Y + selectAll + TableHeight + (AnyFailed ? ReasonsHeight : 0f));
    }

    protected override void DrawContent()
    {
#if DEBUG
        AnswerForTest();
#endif
        TextWidgets.Reading(Message, TextColourId.Body, TextBlock(Align.Centre), ReadingFace.Body, Align.Centre);
        bool idle = !_running && _question is null;
        bool all = Array.TrueForAll(_rows, row => row.Checked || !row.Checkable);
        if (CheckboxWidgets.Checkbox("TorpediaML.ModUpdates.All", "Select all", ref all, enabled: idle && Array.Exists(_rows, row => row.Checkable)))
        {
            foreach (Row row in _rows)
            {
                row.Checked = all && row.Checkable;
            }
        }
        float height = ButtonHeight;
        float text = TextWidgets.MeasureText("0", TextStyle.Body, 0f, wrap: false).Y;
        float statusWidth = ButtonWidgets.MeasureButton(_viewRelease.DisplayString, default).X;
        PanelWidgets.BeginScrollRegion("TorpediaML.ModUpdates", new float2(BodyWidth, TableHeight));
        if (TableWidgets.BeginTable("TorpediaML.ModUpdates.Table", _columns))
        {
            TableWidgets.TableHeader(_headers);
            for (int i = 0; i < _rows.Length; i++)
            {
                Row row = _rows[i];
                TableWidgets.NextRow(height);
                TableWidgets.Cell(0);
                // Drawn disabled, never left out: the table needs an item in every cell.
                CheckboxWidgets.Checkbox("TorpediaML.ModUpdates.Check." + i, "", ref row.Checked, enabled: idle && row.Checkable);
                Cell(1, row.Update.RequiredBy is null ? row.Update.Id : $"{row.Update.Id} (required by {string.Join(", ", row.Update.RequiredBy)})");
                Cell(2, row.Update.Added ? "Not installed" : row.Update.Enable ? row.Update.Installed + " (disabled)" : row.Update.Installed);
                Cell(3, row.Update.GoBack ? row.Update.Latest + " (go back)" : row.Update.Latest);
                switch (row.State)
                {
                    case State.Idle when row.Update.ReleaseUrl.Length == 0:
                        Cell(4, "Installed");
                        break;
                    case State.Idle:
                        TableWidgets.Cell(4);
                        if (ButtonWidgets.Button("TorpediaML.ModUpdates.Release." + i, _viewRelease.DisplayString))
                        {
                            Updater.OpenInBrowser(row.Update.ReleaseUrl);
                        }
                        break;
                    case State.Downloading:
                        TableWidgets.Cell(4);
                        BarWidgets.Bar(row.Percent / 100f, new float2(statusWidth, height));
                        break;
                    case State.Waiting:
                        Cell(4, "Waiting");
                        break;
                    case State.Asking:
                        Cell(4, "Needs an answer");
                        break;
                    case State.Ready:
                        Cell(4, "Ready");
                        break;
                    default:
                        Cell(4, row.Update.Added ? "Not downloaded" : row.Update.Enable && row.Update.Latest.Length == 0 ? "Not enabled" : "Not updated");
                        break;
                }
            }
            TableWidgets.EndTable();
        }
        PanelWidgets.EndScrollRegion();
        if (AnyFailed)
        {
            PanelWidgets.BeginScrollRegion("TorpediaML.ModUpdates.Reasons", new float2(BodyWidth, ReasonsHeight));
            foreach (Row row in _rows)
            {
                if (row.State == State.Failed)
                {
                    TextWidgets.Text(row.Update.Id + ": " + row.Reason, 0f, wrap: true);
                }
            }
            PanelWidgets.EndScrollRegion();
        }

        void Cell(int column, string value)
        {
            TableWidgets.Cell(column);
            TableWidgets.CentreInCell(height, text);
            TextWidgets.Text(value, TextStyle.Body);
        }
    }

    protected override void OnFooterClicked(int index)
    {
        if (_question is not null)
        {
            _answer?.TrySetResult(index == 0);
            return;
        }
        if (_running)
        {
            _cancelRun?.Cancel();
            return;
        }
        switch (index, AnyReady)
        {
            case (1, _):
                Start();
                break;
            case (2, true):
                WriteManifest();
                // The staged mods are applied at the next start either way.
                try
                {
                    Updater.Restart();
                }
                catch (Exception e)
                {
                    LogFile.Error("the game could not be restarted: " + e);
                }
                Active = false;
                break;
            default:
                WriteManifest();
                Active = false;
                break;
        }
    }

#if DEBUG
    private bool _testStarted;

    private bool _testClosed;

    // Stands in for the player when TestHooks.PopupAnswer is set.
    private void AnswerForTest()
    {
        if (TestHooks.PopupAnswer is not string answer || _testClosed)
        {
            return;
        }
        if (_question is not null)
        {
            _answer?.TrySetResult(true);
            return;
        }
        if (_running)
        {
            return;
        }
        if (answer == "accept" && !_testStarted)
        {
            _testStarted = true;
            foreach (Row row in _rows)
            {
                row.Checked = row.Checkable;
            }
            Start();
            if (_running)
            {
                return;
            }
        }
        _testClosed = true;
        OnFooterClicked(0);
        TestHooks.Say("mod update popup closed: " + string.Join(", ", _rows.Select(row => $"{row.Update.Id} {row.State}{(row.Reason.Length > 0 ? $" ({row.Reason})" : "")}")));
    }
#endif

    private void WriteManifest()
    {
        (HashSet<string> disable, List<string> enable) = Closing;
        try
        {
            if (disable.Count > 0)
            {
                GameMods.Disable(disable);
                LogFile.Write($"disabled {string.Join(", ", disable)}: a mod it requires is not ready");
            }
            if (enable.Count > 0)
            {
                GameMods.Enable(enable, _scan);
                LogFile.Write($"enabled {string.Join(", ", enable)}, which an enabled mod requires");
            }
        }
        catch (Exception e)
        {
            LogFile.Error($"the game's mod list could not be changed to disable {string.Join(", ", disable)} and enable {string.Join(", ", enable)}: {e}");
        }
    }

    private void Start()
    {
        List<string> ids = [.. _rows.Where(row => row.Checked && row.Checkable).Select(row => row.Update.Id)];
        if (ids.Count == 0)
        {
            return;
        }
        HashSet<string> notChecked = [.. _rows.Where(row => !row.Checked && row.State != State.Ready).Select(row => row.Update.Id)];
        foreach (Row row in _rows)
        {
            if (row.Checked && row.Checkable)
            {
                row.Checked = false;
                row.Reason = "";
                row.State = State.Waiting;
            }
        }
        CancellationTokenSource cancel = new();
        _cancelRun = cancel;
        _running = true;
        Task.Run(() => Run(ids, notChecked, cancel.Token));
    }

    // Installs the checked mods one at a time, a mod another one requires first. One mod failing does not stop the
    // others; cancelling stops the run and leaves the rows not yet ready as they were before it.
    private async Task Run(List<string> ids, HashSet<string> notChecked, CancellationToken cancel)
    {
        try
        {
            string root = ModInstall.UpdatesRoot;
            Directory.CreateDirectory(root);
            _enabled ??= GameMods.Enabled(_scan, _manifest);
            string gameVersion = GameMods.GameVersion;
            // A mod listed here because another requires it goes first, as the other is checked against it.
            IEnumerable<string> Requires(string id) =>
                (_enabled.TryGetValue(id, out ModFacts? facts) ? facts.Requires.Select(required => required.Id) : [])
                    .Concat(_rows.Where(row => row.Update.RequiredBy?.Contains(id) == true).Select(row => row.Update.Id));
            foreach (string id in ModInstall.Ordered(ids, Requires))
            {
                await Install(Array.Find(_rows, row => row.Update.Id == id)!, root, _enabled, gameVersion, notChecked, cancel);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            LogFile.Write("mod updates cancelled");
        }
        catch (Exception e)
        {
            LogFile.Error("mod updates failed: " + e);
            foreach (Row row in _rows)
            {
                if (row.State is State.Waiting or State.Downloading or State.Asking)
                {
                    row.Reason = e.Message;
                    row.State = State.Failed;
                }
            }
        }
        finally
        {
            foreach (Row row in _rows)
            {
                if (row.State is State.Waiting or State.Downloading or State.Asking)
                {
                    row.State = State.Idle;
                }
            }
            _question = null;
            _running = false;
        }
    }

    private async Task Install(Row row, string root, Dictionary<string, ModFacts> enabled, string gameVersion, HashSet<string> notChecked, CancellationToken cancel)
    {
        ModUpdate update = row.Update;
        string stage = Path.Combine(root, update.Id);
        try
        {
            row.Percent = 0;
            row.State = State.Downloading;
            if (update.Latest.Length == 0)
            {
                // Installed and disabled at a version that fits: nothing to download, and enabled when the popup closes.
                ModFacts there = GameMods.All(_scan)[update.Id];
                if (ModInstall.Refusal(there, update.Id, there.Version, enabled, gameVersion, notChecked) is string unmet)
                {
                    throw new InvalidDataException(unmet);
                }
                enabled[update.Id] = there;
                row.State = State.Ready;
                return;
            }
            ModInstall.Unstage(root, update.Id);
            string zip = Path.Combine(root, update.Id + ".zip");
            await ModInstall.Download(update.DownloadUrl, zip, percent => row.Percent = percent, cancel);
            if (update.File is ListedFile listed)
            {
                ModInstall.Verify(zip, listed);
            }
            ModInstall.Extract(zip, stage);
            File.Delete(zip);
            (string? version, string? newAddress, string? required, bool index) = ModUpdates.ReadToml(File.ReadAllText(Path.Combine(stage, "mod.toml")));
            // The game reads a preview's version without its -preview.N, which ReadToml adds back to match the tag.
            ModFacts staged = GameMods.Staged(root, stage);
            staged = staged with { Version = version ?? staged.Version };
            bool added = update.Added;
            string installed = added ? Path.Combine(GameMods.ManifestFile.ModsRoot, update.Id) : _folders[update.Id];
            // A folder the game does not read as this mod would be replaced as if it were its installed version.
            if (added && (Directory.Exists(installed) || File.Exists(installed)))
            {
                throw new InvalidDataException($"The Mods folder already has a folder named {update.Id}.");
            }
            if ((ModInstall.Refusal(staged, update.Id, update.Latest, enabled, gameVersion, notChecked, newInstall: added)
                ?? ModInstall.LoaderRefusal(required, Updater.Current)) is string refusal)
            {
                throw new InvalidDataException(refusal);
            }
            string code = Path.Combine(stage, "Code");
            Version game = Assembly.Load(new AssemblyName("Torpedia")).GetName().Version!;
            Version loader = typeof(Updater).Assembly.GetName().Version!;
            if (Directory.Exists(code)
                && Directory.EnumerateFiles(code, "*.dll")
                    .Select(dll => ModInstall.CodeRefusal(ModInstall.ReferencedVersion(dll), game)
                        ?? ModInstall.CodeRefusal(ModInstall.ReferencedVersion(dll, "TorpediaML.Loader"), loader, "TorpediaML"))
                    .FirstOrDefault(reason => reason is not null) is string codeRefusal)
            {
                throw new InvalidDataException(codeRefusal);
            }
            string? warning = added
                ? (ModInstall.HasCode(stage) ? $"{update.Id} has code that runs on your computer." : null)
                : ModInstall.Warning(
                    update.Id,
                    ModInstall.HasCode(installed),
                    ModInstall.HasCode(stage),
                    update.Address,
                    index ? null : newAddress,
                    leavesIndex: update.Address is null && !index,
                    update.Named,
                    update.ReleaseUrl);
            if (warning is not null && !await Ask(row, warning, cancel))
            {
                throw new InvalidDataException("You skipped this update.");
            }
            ModInstall.MarkReady(root, update.Id, installed);
            enabled[update.Id] = staged;
            row.State = State.Ready;
            LogFile.Write($"{update.Id} {update.Latest} is staged and {(added ? "is installed to" : "replaces")} {installed} at the next start");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            ModInstall.Unstage(root, update.Id);
            row.State = State.Idle;
            throw;
        }
        catch (Exception e)
        {
            ModInstall.Unstage(root, update.Id);
            LogFile.Warn($"{update.Id} {update.Latest} was not updated: {e.Message}");
            row.Reason = e.Message.ReplaceLineEndings(" ");
            row.State = State.Failed;
        }
    }

    // Waits for the player to accept or skip the warning. Cancelling the run cancels the wait.
    private async Task<bool> Ask(Row row, string warning, CancellationToken cancel)
    {
        TaskCompletionSource<bool> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _answer = answer;
        row.State = State.Asking;
        _question = warning;
        try
        {
            using (cancel.Register(() => answer.TrySetCanceled(cancel)))
            {
                return await answer.Task;
            }
        }
        finally
        {
            _question = null;
            row.State = State.Downloading;
        }
    }

    // State, Percent and Reason are written by the install run and read on the main thread. Checked is the main
    // thread's only.
    private sealed class Row(ModUpdate update)
    {
        public readonly ModUpdate Update = update;

        public bool Checked;

        public volatile State State = update.Unavailable is null ? State.Idle : State.Failed;

        public volatile int Percent;

        public volatile string Reason = update.Unavailable ?? "";

        // A mod that is ready stays ready; any other that can be downloaded may be checked again.
        public bool Checkable => Update.Unavailable is null && State is State.Idle or State.Failed;
    }
}
