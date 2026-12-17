using HarmonyLib;

namespace TorpediaML;

/// <summary>
/// Puts the running TorpediaML version in front of the game version in the corner of the main menu.
/// </summary>
internal static class VersionLabel
{
    private static readonly string _label = $"TorpediaML {Updater.Current.ToString(3)} enabled · ";

    // The game's version text. Null when the label is unavailable.
    private static AccessTools.FieldRef<string?>? _versionText;

    /// <summary>
    /// Hooks the main menu's footer. Never throws: a game without the expected members only goes without the label.
    /// </summary>
    public static void Show()
    {
        try
        {
            _versionText = AccessTools.StaticFieldRefAccess<string?>(AccessTools.Field("Torpedia.Ui.MainMenuUi:VersionText"));
            new Harmony("TorpediaML").Patch(
                AccessTools.Method("Torpedia.Ui.MainMenuUi:PaintFooter"),
                prefix: new HarmonyMethod(typeof(VersionLabel), nameof(BeforePaintFooter)));
        }
        catch (Exception e)
        {
            LogFile.Write("the main menu does not show the TorpediaML version: " + e.Message);
        }
    }

    internal static string? AddTo(string? versionText) =>
        versionText is null || versionText.StartsWith(_label, StringComparison.Ordinal) ? versionText : _label + versionText;

    // Runs every main menu frame, because the game sets its version text more than once while it starts.
    private static void BeforePaintFooter()
    {
        if (_versionText is null)
        {
            return;
        }
        try
        {
            ref string? text = ref _versionText();
            text = AddTo(text);
        }
        catch (Exception e)
        {
            _versionText = null;
            LogFile.Write("the main menu does not show the TorpediaML version: " + e.Message);
        }
    }
}
