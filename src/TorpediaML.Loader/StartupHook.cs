using TorpediaML;

/// <summary>
/// Entry point the .NET runtime calls before the game's Main when DOTNET_STARTUP_HOOKS names this assembly. The runtime
/// finds it by name, so the class must be called StartupHook and have no namespace. It never throws: a failure is
/// logged and the game starts without code mods.
/// </summary>
internal static class StartupHook
{
    public static void Initialize()
    {
        // The game starts Brutal.Monitor.Subprocess.exe, which inherits DOTNET_STARTUP_HOOKS. Only Torpedia.exe is modded.
        if (!string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "Torpedia", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        try
        {
            Loader.Start();
        }
        catch (Exception e)
        {
            LogFile.Error("TorpediaML failed to start; the game continues without code mods: " + e);
        }
    }
}
