using System.Reflection;
using HarmonyLib;

namespace TorpediaML;

/// <summary>
/// Writes a line to the game's own log saying the game is modded, so the game's crash log, which holds the last lines
/// of that log, says so too.
/// </summary>
internal static class ModdedMark
{
    // Null until Write has run; the crash handler writes nothing before then.
    private static string? _line;

    internal static string Line(Version version, IReadOnlyCollection<string> ids) =>
        $"[TorpediaML] this game is modded: TorpediaML {version.ToString(3)}, code mods: {(ids.Count == 0 ? "none" : string.Join(", ", ids))}";

    /// <summary>
    /// Marks the game log. Never throws: a failure is logged to TorpediaML.log.
    /// </summary>
    public static void Write(IReadOnlyCollection<string> ids)
    {
        _line = Line(Updater.Current, ids);
        try
        {
            AddMessage(_line);
        }
        catch (Exception e)
        {
            LogFile.Error("the game log is not marked as modded: " + e.Message);
        }
    }

    // Subscribed before the game's own handlers, so the line is in the log before the game's monitor acts on the crash.
    public static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (_line is null)
        {
            return;
        }
        try
        {
            AddMessage(_line);
        }
        catch
        {
        }
    }

    // The game's log provider stamps the line like the game's own Info lines in the game log, and puts it in the ring
    // its crash log is taken from. The category only has to be non-null: the game's formatter does not print it.
    private static void AddMessage(string line)
    {
        object provider = Traverse.CreateWithType("Torpedia.App.LogPipeline").Field("_monitor").Property("LogProvider").GetValue()
            ?? throw new InvalidOperationException("The game's log provider was not found.");
        Type logLevel = AccessTools.TypeByName("Microsoft.Extensions.Logging.LogLevel");
        // 2 is LogLevel.Information.
        MethodInfo addMessage = AccessTools.Method(provider.GetType(), "AddMessage", [logLevel, typeof(string), typeof(string)])
            ?? throw new InvalidOperationException("The game's log provider has no AddMessage(LogLevel, string, string).");
        addMessage.Invoke(provider, [Enum.ToObject(logLevel, 2), "TorpediaML", line]);
    }
}
