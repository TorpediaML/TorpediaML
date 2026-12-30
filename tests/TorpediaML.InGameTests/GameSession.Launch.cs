using System.Diagnostics;
using System.Text;

namespace TorpediaML.InGameTests;

// Installing the loader and the mod, and starting the game.
public sealed partial class GameSession
{
    private static readonly string _run = Path.Combine(AppContext.BaseDirectory, "run");

    private static readonly string _log = Path.Combine(_run, "ingame.log");

    private Process? _game;

    private bool _deployed;

    private static string GameDir => Environment.GetEnvironmentVariable("TORPEDIA_DIR")!;

    private static string Loader => Path.Combine(GameDir, "TorpediaML", "TorpediaML.Loader.dll");

    private static string Manifest => Path.Combine(GameDir, "UserData", "ModManifest.toml");

    private static string Mod => Path.Combine(GameDir, "UserData", "Mods", "SaveTest");

    private static string Settings => Path.Combine(GameDir, "UserData", "Config", "TorpediaML", "TorpediaML.json");

    /// <summary>
    /// Puts the loader and the mod the build laid out beside the tests in the game folder. Turns every other mod off, and the
    /// update checks, as an update would replace that loader. The files replaced are kept beside themselves until <see cref="Restore"/>.
    /// </summary>
    private void Deploy()
    {
        // Only a test copy keeps its mods and saves in its own folder.
        if (!File.Exists(Manifest) || !File.Exists(Settings) || !File.Exists(Path.Combine(GameDir, "saves.path.local")))
        {
            throw new InvalidOperationException($"{GameDir} is not a test copy with its own UserData folder.");
        }
        foreach (string file in new[] { Loader, Manifest, Settings })
        {
            // One left by a run that was killed is the real original.
            if (!File.Exists(file + ".original"))
            {
                File.Copy(file, file + ".original");
            }
        }
        _deployed = true;
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Loader", "TorpediaML.Loader.dll"), Loader, overwrite: true);
        File.WriteAllText(Manifest, _manifest = File.ReadAllText(Manifest).Replace("enabled = true, id = \"", "enabled = false, id = \"").Replace("enabled = false, id = \"core\"", "enabled = true, id = \"core\"").Replace("\n]", "\n\t{ enabled = true, id = \"savetest\" },\n]"));
        Directory.CreateDirectory(Path.Combine(Mod, "Code"));
        foreach (string file in new[] { "mod.toml", Path.Combine("Code", "SaveTest.dll") })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "SaveTest", file), Path.Combine(Mod, file), overwrite: true);
        }
        Directory.CreateDirectory(_run);
        File.Delete(_log);
        File.WriteAllText(Settings, """{ "check-updates": false, "check-mod-updates": false }""");
        DeleteWorld();
    }

    private static async Task Restore()
    {
        RemoveTestMods();
        foreach (string file in new[] { Loader, Manifest, Settings })
        {
            for (int tries = 1; ; tries++)
            {
                try
                {
                    if (Directory.Exists(Mod))
                    {
                        Directory.Delete(Mod, recursive: true);
                    }
                    File.Move(file + ".original", file, overwrite: true);
                    break;
                }
                // Windows can hold the DLLs for a moment after the game has closed.
                catch (UnauthorizedAccessException) when (tries < 50)
                {
                    await Task.Delay(100);
                }
            }
        }
        DeleteWorld();
    }

    private static void DeleteWorld()
    {
        if (Directory.Exists(WorldFolder))
        {
            Directory.Delete(WorldFolder, recursive: true);
        }
    }

    /// <summary>
    /// Gives the game its own user profile, so the player's settings and logs stay untouched.
    /// </summary>
    private async Task Start(IReadOnlyDictionary<string, string>? environment = null)
    {
        int from = Mark();
        string home = Path.Combine(_run, "home");
        Directory.CreateDirectory(home);
        ProcessStartInfo start = new(Path.Combine(GameDir, "TorpediaML.exe"), "--debug --windowed --mute --nofocus")
        {
            WorkingDirectory = GameDir,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // The game stops reading its console at a byte order mark.
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.Environment["TORPEDIA_STDIN_COMMANDS"] = "1";
        start.Environment["USERPROFILE"] = home;
        start.Environment["LOCALAPPDATA"] = Path.Combine(home, "AppData", "Local");
        start.Environment["APPDATA"] = Path.Combine(home, "AppData", "Roaming");
        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }
        _game = Process.Start(start)!;
        StreamWriter log = new(new FileStream(_log, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
        // The launcher hands the game its output, so the game has closed when the output ends, not when the launcher exits.
        _output = Task.WhenAll(Keep(_game.StandardOutput, log), Keep(_game.StandardError, log)).ContinueWith(_ => log.Dispose(), TaskScheduler.Default);
        await WaitFor("menu on screen", from, 60);
        await Send("autosave off");
    }
}
