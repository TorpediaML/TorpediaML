namespace TorpediaML;

/// <summary>
/// TorpediaML.log in the game's log folder. Each line is the time, the level, the source in brackets and the message,
/// laid out like the game's own log. Writing never throws; a line that cannot be written is dropped.
/// </summary>
internal static class LogFile
{
    private const string _loaderTag = "TorpediaML";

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
        Append(" INFO", _loaderTag, firstLine, truncate: true);
    }

    /// <summary>
    /// Writes an Info line. In all three writers <paramref name="tag"/> names the source: the loader, or a mod's id.
    /// </summary>
    public static void Write(string message, string tag = _loaderTag) => Append(" INFO", tag, message);

    public static void Warn(string message, string tag = _loaderTag) => Append(" WARN", tag, message);

    public static void Error(string message, string tag = _loaderTag) => Append("ERROR", tag, message);

    internal static string Format(DateTime time, string level, string tag, string message) =>
        $"{time:HH:mm:ss.fff} {level} [{tag}] {message}";

    private static void Append(string level, string tag, string message, bool truncate = false)
    {
        string line = Format(DateTime.Now, level, tag, message) + Environment.NewLine;
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                if (truncate)
                {
                    File.WriteAllText(_path, line);
                }
                else
                {
                    File.AppendAllText(_path, line);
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
