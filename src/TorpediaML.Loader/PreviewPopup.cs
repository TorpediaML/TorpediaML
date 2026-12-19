using Brutal.Numerics;
using Torpedia;
using Torpedia.Ui;

namespace TorpediaML;

/// <summary>
/// The game popup that warns about preview versions when the player ticks a preview option in Settings > TorpediaML.
/// OK runs the accept action, which holds the tick until Apply; Cancel, or closing the popup any other way, leaves the
/// option unticked. Drawn on the game's main thread.
/// </summary>
internal sealed class PreviewPopup : Popup
{
    private const string _message = "Preview versions are for testing before a release. They can carry breaking changes"
        + " and can break your saves. Use them anyway?";

    private static readonly GameString _okay = GameString.GetOrCreate("TorpediaML.Preview.Okay", "OK");

    private static readonly GameString _cancel = GameString.GetOrCreate("TorpediaML.Preview.Cancel", "Cancel");

    // Cancel is last, the button Enter presses, so the warning is never accepted by Enter.
    private static readonly GameString[] _footer = [_okay, _cancel];

    private readonly Action _accept;

    private PreviewPopup(Action accept)
        : base("Preview versions")
    {
        _accept = accept;
    }

    protected override bool ReadingBody => true;

    protected override GameString[] FooterLabels => _footer;

    public static void Open(Action accept) => Push(new PreviewPopup(accept));

    protected override float2 MeasureBody(float textRoom) => TextWidgets.MeasureReading(_message, textRoom);

    protected override void DrawContent() =>
        TextWidgets.Reading(_message, TextColourId.Body, TextBlock(Align.Centre), ReadingFace.Body, Align.Centre);

    protected override void OnFooterClicked(int index)
    {
        if (index == 0)
        {
            _accept();
        }
        Active = false;
    }
}
