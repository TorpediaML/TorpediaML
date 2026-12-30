#if DEBUG
using System.Collections;
using HarmonyLib;

namespace TorpediaML;

/// <summary>
/// Stand-ins for the in-game tests, in Debug builds only: for the mod index, for GitHub's downloads, and for the player
/// at the mod update popup. Each is off unless its environment variable is set. A release never holds this type.
/// </summary>
internal static class TestHooks
{
    /// <summary>
    /// The file read as the index's file of all entries.
    /// </summary>
    public static string? IndexFile { get; } = Read("TORPEDIAML_TEST_INDEX");

    /// <summary>
    /// The folder a download is copied from, by the file name in its address.
    /// </summary>
    public static string? DownloadFolder { get; } = Read("TORPEDIAML_TEST_DOWNLOADS");

    /// <summary>
    /// "accept" to check every mod in the update popup and close it once they are done, "decline" to close it at once.
    /// </summary>
    public static string? PopupAnswer { get; } = Read("TORPEDIAML_TEST_POPUP");

    /// <summary>
    /// Closes the game's own popups when <see cref="PopupAnswer"/> is set, as the player would. The game shows one for a
    /// mod it could not load, and only the first popup in its queue is drawn.
    /// </summary>
    public static void CloseOtherPopups()
    {
        if (PopupAnswer is null)
        {
            return;
        }
        foreach (object popup in (IEnumerable)AccessTools.Field("Torpedia.Ui.Popup:Popups").GetValue(null)!)
        {
            if (popup is Torpedia.Ui.Popup { Active: true } other and not ModUpdatePopup)
            {
                other.Active = false;
                Say("closed the game's " + other.GetType().Name);
            }
        }
    }

    /// <summary>
    /// Prints a line the tests wait for.
    /// </summary>
    public static void Say(string text) => Console.WriteLine("TorpediaML test: " + text);

    private static string? Read(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
}
#endif
