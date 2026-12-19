namespace TorpediaML.Tests;

public sealed class ModDiscoveryTests : IDisposable
{
    private readonly string _modsRoot = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_modsRoot, true);

    [Test]
    public async Task Find_returns_enabled_mods_with_code_in_manifest_order()
    {
        Dictionary<string, string> folders = new()
        {
            ["core"] = Mod("Core", "Core.dll"),
            ["beta"] = Mod("Beta", "B.dll", "A.dll"),
            ["alpha"] = Mod("Alpha", "Alpha.dll"),
            ["off"] = Mod("Off", "Off.dll"),
            ["data"] = Mod("Data"),
            ["notes"] = Mod("Notes", "readme.txt"),
        };
        (string, bool)[] manifest =
        [
            ("core", true), ("beta", true), ("off", false), ("data", true), ("notes", true), ("missing", true), ("alpha", true),
        ];

        List<CodeMod> mods = ModDiscovery.Find(manifest, folders);

        await Assert.That(mods.Select(mod => mod.Id)).IsEquivalentTo(["beta", "alpha"], CollectionOrdering.Matching);
        await Assert.That(mods[0].Directory).IsEqualTo(folders["beta"]);
        await Assert.That(mods[0].Dlls).IsEquivalentTo([Path.Combine(folders["beta"], "Code", "A.dll"), Path.Combine(folders["beta"], "Code", "B.dll")], CollectionOrdering.Matching);
    }

    /// <summary>
    /// Creates a mod folder, with a Code folder holding <paramref name="codeFiles"/> when any are given.
    /// </summary>
    private string Mod(string name, params string[] codeFiles)
    {
        string folder = Directory.CreateDirectory(Path.Combine(_modsRoot, name)).FullName;
        if (codeFiles.Length > 0)
        {
            Directory.CreateDirectory(Path.Combine(folder, "Code"));
            foreach (string file in codeFiles)
            {
                File.WriteAllText(Path.Combine(folder, "Code", file), "");
            }
        }
        return folder;
    }
}