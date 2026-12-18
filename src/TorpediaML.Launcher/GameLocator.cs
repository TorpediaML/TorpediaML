namespace TorpediaML.Launcher;

/// <summary>
/// Finds the Torpedia game folder for a TorpediaML install.
/// </summary>
internal static class GameLocator
{
    /// <summary>
    /// Returns <paramref name="installDirectory"/> when it holds Torpedia.exe, else the Torpedia folder beside it.
    /// </summary>
    public static string Find(string installDirectory)
    {
        if (File.Exists(Path.Combine(installDirectory, "Torpedia.exe")))
        {
            return installDirectory;
        }
        return Path.GetFullPath(Path.Combine(installDirectory, "..", "Torpedia"));
    }
}
