using Brutal.Numerics;
using Torpedia;
using Torpedia.Ui;

namespace TorpediaML;

/// <summary>
/// The game popup that lists the mods with a newer release in a table, each row with a button that opens its release
/// page in the browser. The table scrolls once it has more rows than fit. It goes in the game's own popup queue and is
/// drawn on the game's main thread.
/// </summary>
internal sealed class ModUpdatePopup : Popup
{
    // The rows shown before the table scrolls.
    private const int _visibleRows = 10;

    private static readonly GameString _viewRelease = GameString.GetOrCreate("TorpediaML.ModUpdates.ViewRelease", "View release");

    private static readonly GameString[] _footer = [GameString.GetOrCreate("TorpediaML.ModUpdates.Close", "Close")];

    private static readonly TableColumn[] _columns = [TableColumn.Stretch(), TableColumn.Fixed, TableColumn.Fixed, TableColumn.Fixed];

    private static readonly string[] _headers = ["Mod", "Installed", "Latest", ""];

    private readonly List<ModUpdate> _updates;

    private ModUpdatePopup(List<ModUpdate> updates)
        : base("Mod updates")
    {
        _updates = updates;
    }

    protected override bool ReadingBody => true;

    protected override GameString[] FooterLabels => _footer;

    private static float ButtonHeight => ButtonWidgets.MeasureButton(_viewRelease.DisplayString, default).Y;

    private string Message => _updates.Count == 1 ? "1 mod has a newer release." : $"{_updates.Count} mods have a newer release.";

    private float TableHeight =>
        TableWidgets.LineRowHeight() + (TableWidgets.ContentRowHeight(ButtonHeight) * Math.Min(_updates.Count, _visibleRows));

    public static void Open(List<ModUpdate> updates) => Push(new ModUpdatePopup(updates));

    protected override float2 MeasureBody(float textRoom)
    {
        float2 message = TextWidgets.MeasureReading(Message, textRoom);
        return new float2(MathF.Max(message.X, 560f * UiMetrics.UiScale), message.Y + TableHeight);
    }

    protected override void DrawContent()
    {
        TextWidgets.Reading(Message, TextColourId.Body, TextBlock(Align.Centre), ReadingFace.Body, Align.Centre);
        float row = ButtonHeight;
        float text = TextWidgets.MeasureText("0", TextStyle.Body, 0f, wrap: false).Y;
        PanelWidgets.BeginScrollRegion("TorpediaML.ModUpdates", new float2(BodyWidth, TableHeight));
        if (TableWidgets.BeginTable("TorpediaML.ModUpdates.Table", _columns))
        {
            TableWidgets.TableHeader(_headers);
            for (int i = 0; i < _updates.Count; i++)
            {
                ModUpdate update = _updates[i];
                TableWidgets.NextRow(row);
                Cell(0, update.Id);
                Cell(1, update.Installed);
                Cell(2, update.Latest);
                TableWidgets.Cell(3);
                if (ButtonWidgets.Button("TorpediaML.ModUpdates." + i, _viewRelease.DisplayString))
                {
                    Updater.OpenInBrowser(update.ReleaseUrl);
                }
            }
            TableWidgets.EndTable();
        }
        PanelWidgets.EndScrollRegion();

        void Cell(int column, string value)
        {
            TableWidgets.Cell(column);
            TableWidgets.CentreInCell(row, text);
            TextWidgets.Text(value, TextStyle.Body);
        }
    }
}
