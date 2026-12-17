namespace TorpediaML;

/// <summary>
/// TorpediaML.log in the game's log folder. Writing never throws; a line that cannot be written is dropped.
/// </summary>
internal static class LogFile
{
    private static readonly string _directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Personal), "My Games", "Torpedia", "Logs");

    private static readonly string _path = Path.Combine(_directory, "TorpediaML.log");

    private static readonly string _previousPath = Path.Combine(_directory, "TorpediaML.previous.log");

    private static readonly Lock _lock = new();

    /// <summary>
    /// Keeps the last launch's log as TorpediaML.previous.log, then starts a new log with <paramref name="firstLine"/>.
    /// </summary>
    public static void Start(string firstLine)
    {
        try
        {
            File.Move(_path, _previousPath, overwrite: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        Append(firstLine, truncate: true);
    }

    public static void Write(string message) => Append($"{DateTime.Now:HH:mm:ss.fff} {message}", truncate: false);

    private static void Append(string line, bool truncate)
    {
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                if (truncate)
                {
                    File.WriteAllText(_path, line + Environment.NewLine);
                }
                else
                {
                    File.AppendAllText(_path, line + Environment.NewLine);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
