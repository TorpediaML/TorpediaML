using System.IO.Compression;
using System.Runtime.Versioning;

namespace TorpediaML.Tests;

public sealed class ModInstallTests : IDisposable
{
    private static readonly HashSet<string> _noneUnchecked = [];

    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    private string Mods => Path.Combine(_folder, "Mods");

    private string Updates => Path.Combine(_folder, "Config", "TorpediaML", "Updates");

    public ModInstallTests()
    {
        Directory.CreateDirectory(Mods);
        Directory.CreateDirectory(Updates);
    }

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("https://objects.githubusercontent.com/github-production-release-asset/1/2", true)]
    [InlineData("https://release-assets.githubusercontent.com/x", true)]
    [InlineData("http://objects.githubusercontent.com/x", false)]
    [InlineData("https://githubusercontent.com/x", false)]
    [InlineData("https://githubusercontent.com.evil.example/x", false)]
    [InlineData("https://example.com/x", false)]
    public void IsDownloadHost_accepts_only_GitHub_download_hosts_over_https(string location, bool accepted)
    {
        Assert.Equal(accepted, ModInstall.IsDownloadHost(new Uri(location)));
    }

    [Fact]
    public void IsDownloadHost_refuses_a_relative_location()
    {
        Assert.False(ModInstall.IsDownloadHost(new Uri("/owner/repo", UriKind.Relative)));
    }

    [Fact]
    public void Extract_unpacks_a_mod_with_mod_toml_at_the_top()
    {
        string stage = Path.Combine(Updates, "botany");

        ModInstall.Extract(Zip("mod.toml", "Code/Botany.dll", "Data\\plants.xml"), stage);

        Assert.Equal(
            [Path.Combine("Code", "Botany.dll"), Path.Combine("Data", "plants.xml"), "mod.toml"],
            Directory.GetFiles(stage, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(stage, file)).Order());
    }

    [Fact]
    public void Extract_refuses_an_entry_outside_the_stage()
    {
        string stage = Path.Combine(Updates, "botany");

        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip("mod.toml", "../escaped.txt"), stage));
        Assert.False(File.Exists(Path.Combine(Updates, "escaped.txt")));
    }

    [Fact]
    public void Extract_refuses_too_many_entries()
    {
        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip("mod.toml", "a", "b"), Path.Combine(Updates, "botany"), maxEntries: 2));
    }

    [Fact]
    public void Extract_refuses_too_many_bytes()
    {
        // Each entry holds its own name, so these two hold 16 bytes.
        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip("mod.toml", "Data/a.x"), Path.Combine(Updates, "botany"), maxBytes: 15));
    }

    [Fact]
    public void Extract_unpacks_a_mod_in_one_folder_without_that_folder()
    {
        string stage = Path.Combine(Updates, "botany");

        ModInstall.Extract(Zip("Botany/", "Botany/mod.toml", "Botany/Code/Botany.dll", "Botany\\Data\\plants.xml"), stage);

        Assert.Equal(
            [Path.Combine("Code", "Botany.dll"), Path.Combine("Data", "plants.xml"), "mod.toml"],
            Directory.GetFiles(stage, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(stage, file)).Order());
    }

    [Fact]
    public void Extract_refuses_an_entry_in_the_one_folder_that_points_outside_the_stage()
    {
        string stage = Path.Combine(Updates, "botany");

        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip("Botany/mod.toml", "Botany/../escaped.txt"), stage));
        Assert.False(File.Exists(Path.Combine(Updates, "escaped.txt")));
    }

    [Theory]
    [InlineData("Code/Botany.dll")]
    [InlineData("Botany/mod.toml", "Fisheries/mod.toml")]
    [InlineData("Botany/Code/mod.toml")]
    [InlineData("Botany/mod.toml", "readme.txt")]
    public void Extract_refuses_a_zip_without_mod_toml_at_the_top_or_in_one_folder(params string[] names)
    {
        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip(names), Path.Combine(Updates, "botany")));
    }

    [Fact]
    public void Refusal_accepts_a_newer_version_that_fits()
    {
        Dictionary<string, ModFacts> enabled = Enabled(Facts("botany", "0.1.0"), Facts("core-lib", "1.0.0"));

        Assert.Null(ModInstall.Refusal(Facts("botany", "0.2.0", requires: [Range("core-lib", "1.0.0")]), "botany", "0.2.0", enabled, "1.0.0", _noneUnchecked));
    }

    [Fact]
    public void Refusal_refuses_another_mod()
    {
        Assert.Equal(
            "The download is the mod fisheries, not botany.",
            ModInstall.Refusal(Facts("fisheries", "0.2.0"), "botany", "0.2.0", Enabled(), "1.0.0", _noneUnchecked));
    }

    [Fact]
    public void Refusal_refuses_a_version_other_than_the_tag()
    {
        Assert.Equal(
            "The download is version 0.1.9, not 0.2.0.",
            ModInstall.Refusal(Facts("botany", "0.1.9"), "botany", "0.2.0", Enabled(), "1.0.0", _noneUnchecked));
    }

    [Fact]
    public void Refusal_refuses_a_mod_for_another_game_version()
    {
        Assert.Equal(
            "It needs game version >= 2.0.0; this is 1.0.0.",
            ModInstall.Refusal(Facts("botany", "0.2.0", fitsGame: false), "botany", "0.2.0", Enabled(), "1.0.0", _noneUnchecked));
    }

    [Fact]
    public void Refusal_refuses_a_required_mod_that_is_not_enabled()
    {
        Assert.Equal(
            "It requires core-lib >= 1.0.0, which is not installed and enabled.",
            ModInstall.Refusal(Facts("botany", "0.2.0", requires: [Range("core-lib", "1.0.0")]), "botany", "0.2.0", Enabled(), "1.0.0", _noneUnchecked));
    }

    [Fact]
    public void Refusal_refuses_a_required_mod_at_a_version_it_does_not_accept_and_names_its_unchecked_update()
    {
        Dictionary<string, ModFacts> enabled = Enabled(Facts("core-lib", "1.0.0"));
        ModFacts update = Facts("botany", "0.2.0", requires: [Range("core-lib", "2.0.0")]);

        Assert.Equal(
            "It requires core-lib >= 2.0.0; 1.0.0 is installed.",
            ModInstall.Refusal(update, "botany", "0.2.0", enabled, "1.0.0", _noneUnchecked));
        Assert.Equal(
            "It requires core-lib >= 2.0.0; 1.0.0 is installed. Check the update of core-lib too.",
            ModInstall.Refusal(update, "botany", "0.2.0", enabled, "1.0.0", new HashSet<string> { "core-lib" }));
    }

    [Fact]
    public void Refusal_refuses_a_mod_incompatible_with_an_enabled_mod()
    {
        Assert.Equal(
            "It is incompatible with rival, which is enabled.",
            ModInstall.Refusal(Facts("botany", "0.2.0", incompatible: [Range("rival", "0.0.0")]), "botany", "0.2.0", Enabled(Facts("rival", "1.0.0")), "1.0.0", _noneUnchecked));
    }

    [Fact]
    public void Refusal_refuses_a_version_an_enabled_mod_does_not_accept()
    {
        Dictionary<string, ModFacts> enabled = Enabled(Facts("botany", "0.1.0"), Facts("garden", "1.0.0", requires: [Range("botany", "0.1.0", "0.2.0")]));

        Assert.Equal(
            "garden requires botany >= 0.1.0 < 0.2.0.",
            ModInstall.Refusal(Facts("botany", "0.2.0"), "botany", "0.2.0", enabled, "1.0.0", _noneUnchecked));
    }

    [Fact]
    public void Refusal_refuses_a_version_an_enabled_mod_is_incompatible_with()
    {
        Dictionary<string, ModFacts> enabled = Enabled(Facts("rival", "1.0.0", incompatible: [Range("botany", "0.2.0")]));

        Assert.Equal(
            "rival is enabled and incompatible with this version.",
            ModInstall.Refusal(Facts("botany", "0.2.0"), "botany", "0.2.0", enabled, "1.0.0", _noneUnchecked));
    }

    [Theory]
    [InlineData(false, false, "https://github.com/o/r", null)]
    [InlineData(true, true, "https://github.com/o/r", null)]
    [InlineData(false, false, null, null)]
    [InlineData(false, true, "https://github.com/o/r", "The update of botany adds code that runs on your computer, which the installed version does not have.")]
    [InlineData(false, false, "https://github.com/x/r", "The update of botany takes its future updates from https://github.com/x/r and no longer from https://github.com/o/r.")]
    [InlineData(false, true, "https://github.com/x/r", "The update of botany adds code that runs on your computer, which the installed version does not have, and takes its future updates from https://github.com/x/r and no longer from https://github.com/o/r.")]
    public void Warning_names_added_code_and_a_changed_update_address(bool hadCode, bool hasCode, string? newAddress, string? warning)
    {
        Assert.Equal(warning, ModInstall.Warning("botany", hadCode, hasCode, "https://github.com/o/r", newAddress));
    }

    [Theory]
    [InlineData("0.1.6068.0", "Its code was built for game version 0.1.6068; this is 0.1.6061.")]
    [InlineData("0.1.6061.0", null)]
    [InlineData("0.1.6000.0", null)]
    [InlineData(null, null)]
    public void CodeRefusal_refuses_code_built_for_a_newer_game(string? builtFor, string? refusal)
    {
        Assert.Equal(refusal, ModInstall.CodeRefusal(builtFor is null ? null : new Version(builtFor), new Version(0, 1, 6061, 0)));
    }

    [Fact]
    public void ReferencedVersion_reads_the_version_a_dll_references()
    {
        string dll = typeof(ModInstallTests).Assembly.Location;
        Version expected = typeof(ModInstallTests).Assembly.GetReferencedAssemblies().Single(reference => reference.Name == "System.Runtime").Version!;

        Assert.Equal(expected, ModInstall.ReferencedVersion(dll, "System.Runtime"));
    }

    [Fact]
    public void ReferencedVersion_is_null_for_a_dll_without_the_reference()
    {
        Assert.Null(ModInstall.ReferencedVersion(typeof(ModInstallTests).Assembly.Location, "NoSuchAssembly"));
    }

    [Fact]
    public void ReferencedVersion_is_null_for_a_file_that_is_not_a_managed_assembly()
    {
        string file = Path.Combine(_folder, "native.dll");
        File.WriteAllText(file, "not an assembly");

        Assert.Null(ModInstall.ReferencedVersion(file));
    }

    [Fact]
    public void Ordered_puts_a_required_mod_before_the_mod_that_requires_it()
    {
        Dictionary<string, ModFacts> enabled = Enabled(
            Facts("garden", "1.0.0", requires: [Range("botany", "0.1.0"), Range("tools", "0.1.0")]),
            Facts("botany", "0.1.0", requires: [Range("soil", "0.1.0")]),
            Facts("soil", "0.1.0"),
            Facts("tools", "0.1.0"));

        Assert.Equal(["soil", "botany", "garden", "fish"], ModInstall.Ordered(["garden", "botany", "fish", "soil"], enabled));
    }

    [Fact]
    public void Apply_swaps_a_ready_mod_into_its_folder()
    {
        string target = InstalledMod("Botany", "0.1.0");
        Stage("botany", "0.2.0", target);

        ModInstall.Apply(Updates, Mods, _ => { }, message => Assert.Fail(message));

        Assert.Contains("0.2.0", File.ReadAllText(Path.Combine(target, "mod.toml")));
        Assert.False(File.Exists(Path.Combine(target, "old.txt")));
        Assert.False(Directory.Exists(Updates));
        Assert.Equal([target], Directory.GetDirectories(Mods));
    }

    [Fact]
    public void Apply_leaves_the_mod_settings_and_data_folder_alone()
    {
        string target = InstalledMod("Botany", "0.1.0");
        string root = Path.GetDirectoryName(Updates)!;
        string settings = Path.Combine(root, "Mods", "botany.json");
        string data = Path.Combine(root, "Data", "botany", "layout.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        Directory.CreateDirectory(Path.GetDirectoryName(data)!);
        File.WriteAllText(settings, "{\"on\":false}");
        File.WriteAllText(data, "saved");
        Stage("botany", "0.2.0", target);

        ModInstall.Apply(Updates, Mods, _ => { }, message => Assert.Fail(message));

        Assert.Equal("{\"on\":false}", File.ReadAllText(settings));
        Assert.Equal("saved", File.ReadAllText(data));
    }

    [Fact]
    public void Apply_puts_the_installed_mod_back_when_the_staged_folder_cannot_be_moved()
    {
        string target = InstalledMod("Botany", "0.1.0");
        string stage = Stage("botany", "0.2.0", target);
        List<string> warnings = [];

        using (Lock(stage))
        {
            ModInstall.Apply(Updates, Mods, _ => { }, warnings.Add);
        }

        // A second warning says the still locked staging folder could not be cleared.
        Assert.StartsWith("botany was not updated and stays as installed", warnings[0]);
        Assert.Contains("0.1.0", File.ReadAllText(Path.Combine(target, "mod.toml")));
        Assert.True(File.Exists(Path.Combine(target, "old.txt")));
    }

    [Fact]
    public void Apply_refuses_a_target_outside_the_Mods_folder()
    {
        string outside = Directory.CreateDirectory(Path.Combine(_folder, "Elsewhere")).FullName;
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "kept");
        Stage("botany", "0.2.0", outside);
        List<string> warnings = [];

        ModInstall.Apply(Updates, Mods, _ => { }, warnings.Add);

        Assert.Single(warnings);
        Assert.Equal(["keep.txt"], Directory.GetFiles(outside).Select(Path.GetFileName));
        Assert.False(Directory.Exists(Updates));
    }

    [Fact]
    public void Apply_clears_what_is_staged_but_not_ready()
    {
        string target = InstalledMod("Botany", "0.1.0");
        Directory.CreateDirectory(Path.Combine(Updates, "botany"));
        File.WriteAllText(Path.Combine(Updates, "botany.zip"), "partial");

        ModInstall.Apply(Updates, Mods, _ => { }, message => Assert.Fail(message));

        Assert.False(Directory.Exists(Updates));
        Assert.Contains("0.1.0", File.ReadAllText(Path.Combine(target, "mod.toml")));
    }

    private static ModFacts Facts(string id, string version, bool fitsGame = true, ModRequirement[]? requires = null, ModRequirement[]? incompatible = null) =>
        new(id, version, Version.Parse(version), fitsGame, ">= 2.0.0", requires ?? [], incompatible ?? []);

    // A requirement of at least min and, when it is given, below below, as the game writes it.
    private static ModRequirement Range(string id, string min, string? below = null) => new(
        id,
        below is null ? $"{id} >= {min}" : $"{id} >= {min} < {below}",
        version => (Version)version >= Version.Parse(min) && (below is null || (Version)version < Version.Parse(below)));

    private static Dictionary<string, ModFacts> Enabled(params ModFacts[] mods) => mods.ToDictionary(mod => mod.Id);

    // Holds the folder so that it cannot be moved: an open file on Windows, no write permission elsewhere.
    private static IDisposable Lock(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            return new FileStream(Path.Combine(folder, "mod.toml"), FileMode.Open, FileAccess.Read, FileShare.None);
        }
        UnixFileMode mode = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new Restore(folder, mode);
    }

    private string InstalledMod(string name, string version)
    {
        string folder = Directory.CreateDirectory(Path.Combine(Mods, name)).FullName;
        File.WriteAllText(Path.Combine(folder, "mod.toml"), $"id = \"{name.ToLowerInvariant()}\"\nversion = \"{version}\"\n");
        File.WriteAllText(Path.Combine(folder, "old.txt"), "written by the installed version");
        return folder;
    }

    private string Stage(string id, string version, string target)
    {
        string stage = Directory.CreateDirectory(Path.Combine(Updates, id)).FullName;
        File.WriteAllText(Path.Combine(stage, "mod.toml"), $"id = \"{id}\"\nversion = \"{version}\"\n");
        ModInstall.MarkReady(Updates, id, target);
        return stage;
    }

    /// <summary>
    /// A zip file whose entries hold their own names.
    /// </summary>
    private string Zip(params string[] names)
    {
        string file = Path.Combine(_folder, Guid.NewGuid() + ".zip");
        using ZipArchive archive = ZipFile.Open(file, ZipArchiveMode.Create);
        foreach (string name in names)
        {
            using StreamWriter writer = new(archive.CreateEntry(name).Open());
            writer.Write(name);
        }
        return file;
    }

    [UnsupportedOSPlatform("windows")]
    private sealed class Restore(string folder, UnixFileMode mode) : IDisposable
    {
        public void Dispose() => File.SetUnixFileMode(folder, mode);
    }
}
