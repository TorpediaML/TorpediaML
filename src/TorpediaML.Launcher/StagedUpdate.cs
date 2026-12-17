namespace TorpediaML.Launcher;

/// <summary>
/// Applies the update the loader stages in TorpediaML\update, and removes what an earlier update left behind. The stage
/// mirrors the game folder and is complete only once it holds a file named ready.
/// </summary>
internal static class StagedUpdate
{
    /// <summary>
    /// Deletes a leftover TorpediaML.exe.old and any incomplete stage, then moves a complete stage into
    /// <paramref name="gameDirectory"/>. TorpediaML.exe is renamed to TorpediaML.exe.old first, because Windows lets a
    /// running program be renamed but not replaced. The ready marker is removed last, so an interrupted move is finished
    /// on the next start.
    /// </summary>
    /// <returns>True when a stage was applied; the caller then hands over to the new TorpediaML.exe.</returns>
    public static bool Apply(string gameDirectory)
    {
        string launcher = Path.Combine(gameDirectory, "TorpediaML.exe");
        string old = launcher + ".old";
        string stage = Path.Combine(gameDirectory, "TorpediaML", "update");
        string ready = Path.Combine(stage, "ready");
        try
        {
            File.Delete(old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        if (!Directory.Exists(stage))
        {
            return false;
        }
        if (!File.Exists(ready))
        {
            Directory.Delete(stage, recursive: true);
            return false;
        }

        foreach (string file in Directory.GetFiles(stage, "*", SearchOption.AllDirectories))
        {
            if (file == ready)
            {
                continue;
            }
            string target = Path.Combine(gameDirectory, Path.GetRelativePath(stage, file));
            if (string.Equals(target, launcher, StringComparison.OrdinalIgnoreCase) && File.Exists(launcher))
            {
                File.Move(launcher, old, overwrite: true);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(file, target, overwrite: true);
        }
        Directory.Delete(stage, recursive: true);
        return true;
    }
}
