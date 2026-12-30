using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace TorpediaML.InGameTests;

// Mods with content only, the mod list, and a stand-in for the mod index, set up for one start of the game.
public sealed partial class GameSession
{
    private static readonly string _index = Path.Combine(_run, "index");

    // The mod list as Deploy wrote it, which each set up starts from.
    private string _manifest = "";

    // The stand-ins the last set up started the game with, which a plain restart keeps.
    private Dictionary<string, string>? _standIns;

    private static string ModsFolder => Path.Combine(GameDir, "UserData", "Mods");

    private static string Updates => Path.Combine(GameDir, "UserData", "Config", "TorpediaML", "Updates");

    /// <summary>
    /// The folder of the installed test mod <paramref name="id"/>.
    /// </summary>
    public static string ModFolder(string id) => Path.Combine(ModsFolder, id);

    /// <summary>
    /// Closes the game, removes the test mods of the start before, runs <paramref name="setUp"/>, and starts the game with
    /// the stand-ins for the index and its downloads, and with <paramref name="popup"/> answering the mod update popup:
    /// "accept", "decline", or null for no answer. A plain <see cref="Restart()"/> after it keeps the mods, the mod list
    /// and the stand-ins, and leaves the popup unanswered.
    /// </summary>
    public async Task Restart(Action setUp, string? popup)
    {
        await Quit();
        RemoveTestMods();
        Directory.CreateDirectory(_index);
        File.WriteAllText(Manifest, _manifest);
        setUp();
        _standIns = new()
        {
            ["TORPEDIAML_TEST_INDEX"] = Path.Combine(_index, "index.json"),
            ["TORPEDIAML_TEST_DOWNLOADS"] = _index,
        };
        await Start(popup is null ? _standIns : new Dictionary<string, string>(_standIns) { ["TORPEDIAML_TEST_POPUP"] = popup });
    }

    /// <summary>
    /// Installs a test mod as the folder <paramref name="id"/> in Mods. Its id must start with "rm-", which is how
    /// the test mods are found again to remove them.
    /// </summary>
    public static void Install(string id, string version, string? requires = null, bool index = false)
    {
        Directory.CreateDirectory(ModFolder(id));
        File.WriteAllText(Path.Combine(ModFolder(id), "mod.toml"), Toml(id, version, requires, index));
    }

    /// <summary>
    /// Adds the mods to the end of the mod list, in the order given.
    /// </summary>
    public void List(params (string Id, bool Enabled)[] mods) =>
        File.WriteAllText(Manifest, _manifest.Replace("\n]", string.Concat(mods.Select(mod => $"\n\t{{ enabled = {(mod.Enabled ? "true" : "false")}, id = \"{mod.Id}\" }},")) + "\n]"));

    /// <summary>
    /// Writes the stand-in index with one entry for each of <paramref name="versions"/>, and the zip each lists.
    /// </summary>
    public static void Index(params (string Id, string Version, string? Requires)[] versions)
    {
        List<string> entries = [];
        foreach ((string id, string version, string? requires) in versions)
        {
            string name = $"{id}-{version}.zip";
            string file = Path.Combine(_index, name);
            using (ZipArchive zip = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                using StreamWriter toml = new(zip.CreateEntry("mod.toml").Open());
                toml.Write(Toml(id, version, requires, index: true));
            }
            byte[] bytes = File.ReadAllBytes(file);
            entries.Add($$"""
                { "spec_version": 1, "id": "{{id}}", "name": "{{id}}", "description": "A test mod.", "repository": "https://github.com/test/test", "repository_id": 1,
                  "versions": [{ "version": "{{version}}", "download_url": "https://github.com/test/test/releases/download/{{version}}/{{name}}",
                    "sha256": "{{Convert.ToHexStringLower(SHA256.HashData(bytes))}}", "size": {{bytes.Length}}{{(requires is null ? "" : $", \"requires\": [\"{requires}\"]")}} }] }
                """);
        }
        File.WriteAllText(Path.Combine(_index, "index.json"), $$"""{ "mods": [{{string.Join(",\n", entries)}}] }""");
    }

    /// <summary>
    /// The mod list as the game has it on disk now: each id with whether it is enabled, in order. The game writes one
    /// table for each mod, and a file written by hand may hold them on one line each.
    /// </summary>
    public static List<(string Id, bool Enabled)> Listed() =>
        [.. Regex.Matches(File.ReadAllText(Manifest), "enabled = (true|false)[,\\s]+id = \"([^\"]+)\"")
            .Select(match => (match.Groups[2].Value, match.Groups[1].Value == "true"))];

    private static string Toml(string id, string version, string? requires, bool index) =>
        $"id = \"{id}\"\nname = \"{id}\"\nversion = \"{version}\"\nauthor = \"TorpediaML\"\ndescription = \"A test mod.\"\nassets = []\n"
        + (requires is null ? "" : $"requires = [\"{requires}\"]\n")
        + (index ? "\n[torpediaml]\nindex = true\n" : "");

    private static void RemoveTestMods()
    {
        foreach (string folder in Directory.Exists(ModsFolder) ? Directory.GetDirectories(ModsFolder, "rm-*") : [])
        {
            Directory.Delete(folder, recursive: true);
        }
        foreach (string folder in new[] { Updates, _index })
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
