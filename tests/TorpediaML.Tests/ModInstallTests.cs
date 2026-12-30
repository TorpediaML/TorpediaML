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

    [Test]
    [Arguments("https://objects.githubusercontent.com/github-production-release-asset/1/2", true)]
    [Arguments("https://release-assets.githubusercontent.com/x", true)]
    [Arguments("http://objects.githubusercontent.com/x", false)]
    [Arguments("https://githubusercontent.com/x", false)]
    [Arguments("https://githubusercontent.com.evil.example/x", false)]
    [Arguments("https://example.com/x", false)]
    public async Task IsDownloadHost_accepts_only_GitHub_download_hosts_over_https(string location, bool accepted)
    {
        await Assert.That(ModInstall.IsDownloadHost(new Uri(location))).IsEqualTo(accepted);
    }

    [Test]
    public async Task IsDownloadHost_refuses_a_relative_location()
    {
        await Assert.That(ModInstall.IsDownloadHost(new Uri("/owner/repo", UriKind.Relative))).IsFalse();
    }

    [Test]
    public async Task Extract_unpacks_a_mod_with_mod_toml_at_the_top()
    {
        string stage = Path.Combine(Updates, "botany");

        ModInstall.Extract(Zip("mod.toml", "Code/Botany.dll", "Data\\plants.xml"), stage);

        await Assert.That(Directory.GetFiles(stage, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(stage, file)).Order()).IsEquivalentTo([Path.Combine("Code", "Botany.dll"), Path.Combine("Data", "plants.xml"), "mod.toml"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Extract_refuses_an_entry_outside_the_stage()
    {
        string stage = Path.Combine(Updates, "botany");

        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip("mod.toml", "../escaped.txt"), stage));
        await Assert.That(File.Exists(Path.Combine(Updates, "escaped.txt"))).IsFalse();
    }

    [Test]
    public void Extract_refuses_too_many_entries()
    {
        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip("mod.toml", "a", "b"), Path.Combine(Updates, "botany"), maxEntries: 2));
    }

    [Test]
    public void Extract_refuses_too_many_bytes()
    {
        // Each entry holds its own name, so these two hold 16 bytes.
        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip("mod.toml", "Data/a.x"), Path.Combine(Updates, "botany"), maxBytes: 15));
    }

    [Test]
    public async Task Extract_unpacks_a_mod_in_one_folder_without_that_folder()
    {
        string stage = Path.Combine(Updates, "botany");

        ModInstall.Extract(Zip("Botany/", "Botany/mod.toml", "Botany/Code/Botany.dll", "Botany\\Data\\plants.xml"), stage);

        await Assert.That(Directory.GetFiles(stage, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(stage, file)).Order()).IsEquivalentTo([Path.Combine("Code", "Botany.dll"), Path.Combine("Data", "plants.xml"), "mod.toml"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Extract_refuses_an_entry_in_the_one_folder_that_points_outside_the_stage()
    {
        string stage = Path.Combine(Updates, "botany");

        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip("Botany/mod.toml", "Botany/../escaped.txt"), stage));
        await Assert.That(File.Exists(Path.Combine(Updates, "escaped.txt"))).IsFalse();
    }

    [Test]
    [Arguments("Code/Botany.dll")]
    [Arguments("Botany/mod.toml", "Fisheries/mod.toml")]
    [Arguments("Botany/Code/mod.toml")]
    [Arguments("Botany/mod.toml", "readme.txt")]
    public void Extract_refuses_a_zip_without_mod_toml_at_the_top_or_in_one_folder(params string[] names)
    {
        Assert.Throws<InvalidDataException>(() => ModInstall.Extract(Zip(names), Path.Combine(Updates, "botany")));
    }

    [Test]
    public async Task Refusal_accepts_a_newer_version_that_fits()
    {
        Dictionary<string, ModFacts> enabled = Enabled(Facts("botany", "0.1.0"), Facts("core-lib", "1.0.0"));

        await Assert.That(ModInstall.Refusal(Facts("botany", "0.2.0", requires: [Range("core-lib", "1.0.0")]), "botany", "0.2.0", enabled, "1.0.0", _noneUnchecked)).IsNull();
    }

    [Test]
    public async Task Refusal_refuses_another_mod()
    {
        await Assert.That(ModInstall.Refusal(Facts("fisheries", "0.2.0"), "botany", "0.2.0", Enabled(), "1.0.0", _noneUnchecked)).IsEqualTo("The download is the mod fisheries, not botany.");
    }

    [Test]
    public async Task Refusal_refuses_a_version_other_than_the_tag()
    {
        await Assert.That(ModInstall.Refusal(Facts("botany", "0.1.9"), "botany", "0.2.0", Enabled(), "1.0.0", _noneUnchecked)).IsEqualTo("The download is version 0.1.9, not 0.2.0.");
    }

    [Test]
    public async Task Refusal_refuses_a_mod_for_another_game_version()
    {
        await Assert.That(ModInstall.Refusal(Facts("botany", "0.2.0", fitsGame: false), "botany", "0.2.0", Enabled(), "1.0.0", _noneUnchecked)).IsEqualTo("It needs game version >= 2.0.0; this is 1.0.0.");
    }

    [Test]
    public async Task Refusal_refuses_a_required_mod_that_is_not_enabled()
    {
        await Assert.That(ModInstall.Refusal(Facts("botany", "0.2.0", requires: [Range("core-lib", "1.0.0")]), "botany", "0.2.0", Enabled(), "1.0.0", _noneUnchecked)).IsEqualTo("It requires core-lib >= 1.0.0, which is not installed and enabled.");
    }

    [Test]
    public async Task Refusal_refuses_a_required_mod_at_a_version_it_does_not_accept_and_names_its_unchecked_update()
    {
        Dictionary<string, ModFacts> enabled = Enabled(Facts("core-lib", "1.0.0"));
        ModFacts update = Facts("botany", "0.2.0", requires: [Range("core-lib", "2.0.0")]);

        await Assert.That(ModInstall.Refusal(update, "botany", "0.2.0", enabled, "1.0.0", _noneUnchecked)).IsEqualTo("It requires core-lib >= 2.0.0; 1.0.0 is installed.");
        await Assert.That(ModInstall.Refusal(update, "botany", "0.2.0", enabled, "1.0.0", new HashSet<string> { "core-lib" })).IsEqualTo("It requires core-lib >= 2.0.0; 1.0.0 is installed. Check the update of core-lib too.");
    }

    [Test]
    public async Task Refusal_refuses_a_mod_incompatible_with_an_enabled_mod()
    {
        await Assert.That(ModInstall.Refusal(Facts("botany", "0.2.0", incompatible: [Range("rival", "0.0.0")]), "botany", "0.2.0", Enabled(Facts("rival", "1.0.0")), "1.0.0", _noneUnchecked)).IsEqualTo("It is incompatible with rival, which is enabled.");
    }

    [Test]
    public async Task Refusal_refuses_a_version_an_enabled_mod_does_not_accept()
    {
        Dictionary<string, ModFacts> enabled = Enabled(Facts("botany", "0.1.0"), Facts("garden", "1.0.0", requires: [Range("botany", "0.1.0", "0.2.0")]));

        await Assert.That(ModInstall.Refusal(Facts("botany", "0.2.0"), "botany", "0.2.0", enabled, "1.0.0", _noneUnchecked)).IsEqualTo("garden requires botany >= 0.1.0 < 0.2.0.");
    }

    [Test]
    public async Task Refusal_refuses_a_version_an_enabled_mod_is_incompatible_with()
    {
        Dictionary<string, ModFacts> enabled = Enabled(Facts("rival", "1.0.0", incompatible: [Range("botany", "0.2.0")]));

        await Assert.That(ModInstall.Refusal(Facts("botany", "0.2.0"), "botany", "0.2.0", enabled, "1.0.0", _noneUnchecked)).IsEqualTo("rival is enabled and incompatible with this version.");
    }

    [Test]
    [Arguments(false, false, "https://github.com/o/r", null)]
    [Arguments(true, true, "https://github.com/o/r", null)]
    [Arguments(false, false, null, null)]
    [Arguments(false, true, "https://github.com/o/r", "The update of botany adds code that runs on your computer, which the installed version does not have.")]
    [Arguments(false, false, "https://github.com/x/r", "The update of botany takes its future updates from https://github.com/x/r and no longer from https://github.com/o/r.")]
    [Arguments(false, true, "https://github.com/x/r", "The update of botany adds code that runs on your computer, which the installed version does not have, and takes its future updates from https://github.com/x/r and no longer from https://github.com/o/r.")]
    public async Task Warning_names_added_code_and_a_changed_update_address(bool hadCode, bool hasCode, string? newAddress, string? warning)
    {
        await Assert.That(ModInstall.Warning("botany", hadCode, hasCode, "https://github.com/o/r", newAddress, leavesIndex: false)).IsEqualTo(warning);
    }

    [Test]
    public async Task Warning_names_leaving_the_mod_index_instead_of_the_new_address()
    {
        await Assert.That(ModInstall.Warning("botany", true, true, null, "https://github.com/o/r", leavesIndex: true)).IsEqualTo("The update of botany leaves the mod index, so its future updates are not checked against it.");
        await Assert.That(ModInstall.Warning("botany", true, true, null, null, leavesIndex: false)).IsNull();
    }

    [Test]
    public async Task Warning_names_an_index_release_from_another_repository_than_the_installed_mod_names()
    {
        await Assert.That(ModInstall.Warning("botany", true, true, null, null, leavesIndex: false, "https://github.com/o/r", "https://github.com/x/r/releases/tag/0.2.0"))
            .IsEqualTo("The update of botany is listed in the mod index from https://github.com/x/r/releases/tag/0.2.0, not from https://github.com/o/r, which the installed version names.");
    }

    [Test]
    [Arguments("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", 3, true)]
    [Arguments("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", 3, true)]
    [Arguments("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", 4, false)]
    [Arguments("ca7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", 3, false)]
    [Arguments("", 3, false)]
    public async Task Verify_accepts_only_the_listed_size_and_hash(string sha256, long size, bool accepted)
    {
        string file = Path.Combine(_folder, "botany.zip");
        File.WriteAllText(file, "abc");

        if (accepted)
        {
            await Assert.That(() => ModInstall.Verify(file, new ListedFile(sha256, size))).ThrowsNothing();
        }
        else
        {
            await Assert.That(() => ModInstall.Verify(file, new ListedFile(sha256, size))).Throws<InvalidDataException>();
        }
    }

    [Test]
    [Arguments("0.1.6068.0", "Its code was built for game version 0.1.6068; this is 0.1.6061.")]
    [Arguments("0.1.6061.0", null)]
    [Arguments("0.1.6000.0", null)]
    [Arguments(null, null)]
    public async Task CodeRefusal_refuses_code_built_for_a_newer_game(string? builtFor, string? refusal)
    {
        await Assert.That(ModInstall.CodeRefusal(builtFor is null ? null : new Version(builtFor), new Version(0, 1, 6061, 0))).IsEqualTo(refusal);
    }

    [Test]
    [Arguments("0.6.0.0", "Its code was built for TorpediaML version 0.6.0; this is 0.5.0.")]
    [Arguments("0.5.0.0", null)]
    public async Task CodeRefusal_names_TorpediaML_for_code_built_for_a_newer_TorpediaML(string builtFor, string? refusal)
    {
        await Assert.That(ModInstall.CodeRefusal(new Version(builtFor), new Version(0, 5, 0, 0), "TorpediaML")).IsEqualTo(refusal);
    }

    [Test]
    [Arguments(null, "0.5.0", null)]
    [Arguments("0.5.0", "0.6.0", null)]
    [Arguments("0.6.0", "0.6.0", null)]
    [Arguments("0.6.0", "0.5.0", "It needs TorpediaML 0.6.0; you have 0.5.0. Update TorpediaML first.")]
    [Arguments("0.6.0-preview.1", "0.6.0-preview.1", null)]
    [Arguments("0.6.0-preview.1", "0.6.0", null)]
    [Arguments("0.6.0-preview.2", "0.6.0-preview.1", "It needs TorpediaML 0.6.0-preview.2; you have 0.6.0-preview.1. Update TorpediaML first.")]
    [Arguments("0.6.0", "0.6.0-preview.3", "It needs TorpediaML 0.6.0; you have 0.6.0-preview.3. Update TorpediaML first.")]
    [Arguments("0.6", "9.0.0", "Its required_version 0.6 is not a TorpediaML version such as 0.6.0 or 0.6.0-preview.1.")]
    [Arguments("v0.6.0", "9.0.0", "Its required_version v0.6.0 is not a TorpediaML version such as 0.6.0 or 0.6.0-preview.1.")]
    public async Task LoaderRefusal_refuses_a_mod_that_needs_a_newer_TorpediaML(string? required, string current, string? refusal)
    {
        await Assert.That(ModInstall.LoaderRefusal(required, Updater.ParseTag(current, preview: true)!.Value)).IsEqualTo(refusal);
    }

    [Test]
    public async Task LoadRefusal_refuses_by_required_version_then_by_the_TorpediaML_the_code_was_built_for()
    {
        // This test assembly references TorpediaML.Loader, so it stands in for a mod's DLL.
        string dll = typeof(ModInstallTests).Assembly.Location;
        Version builtFor = typeof(ModInstall).Assembly.GetName().Version!;
        ReleaseVersion current = new(0, 5, 0, null);
        File.WriteAllText(Path.Combine(_folder, "mod.toml"), "version = \"0.1.0\"\n[torpediaml]\nrequired_version = \"0.6.0\"\n");
        CodeMod needsNewer = new("botany", _folder, [dll]);
        CodeMod noToml = new("botany", Mods, [dll]);

        await Assert.That(ModInstall.LoadRefusal(needsNewer, current, builtFor)).IsEqualTo("It needs TorpediaML 0.6.0; you have 0.5.0. Update TorpediaML first.");
        await Assert.That(ModInstall.LoadRefusal(noToml, current, builtFor)).IsNull();
        await Assert.That(ModInstall.LoadRefusal(noToml, current, new Version(0, 0, 1, 0)))
            .IsEqualTo($"Its code was built for TorpediaML version {builtFor.ToString(3)}; this is 0.0.1.");
    }

    [Test]
    public async Task LoadRefusal_is_null_when_a_file_cannot_be_read()
    {
        string toml = Path.Combine(_folder, "mod.toml");
        File.WriteAllText(toml, "[torpediaml]\nrequired_version = \"9.0.0\"\n");
        using FileStream locked = new(toml, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        await Assert.That(ModInstall.LoadRefusal(new CodeMod("botany", _folder, []), new ReleaseVersion(0, 5, 0, null), new Version(0, 5, 0, 0))).IsNull();
    }

    [Test]
    public async Task ReferencedVersion_reads_the_version_a_dll_references()
    {
        string dll = typeof(ModInstallTests).Assembly.Location;
        Version expected = typeof(ModInstallTests).Assembly.GetReferencedAssemblies().Single(reference => reference.Name == "System.Runtime").Version!;

        await Assert.That(ModInstall.ReferencedVersion(dll, "System.Runtime")).IsEqualTo(expected);
    }

    [Test]
    public async Task ReferencedVersion_is_null_for_a_dll_without_the_reference()
    {
        await Assert.That(ModInstall.ReferencedVersion(typeof(ModInstallTests).Assembly.Location, "NoSuchAssembly")).IsNull();
    }

    [Test]
    public async Task ReferencedVersion_is_null_for_a_file_that_is_not_a_managed_assembly()
    {
        string file = Path.Combine(_folder, "native.dll");
        File.WriteAllText(file, "not an assembly");

        await Assert.That(ModInstall.ReferencedVersion(file)).IsNull();
    }

    [Test]
    public async Task Ordered_puts_a_required_mod_before_the_mod_that_requires_it()
    {
        Dictionary<string, ModFacts> enabled = Enabled(
            Facts("garden", "1.0.0", requires: [Range("botany", "0.1.0"), Range("tools", "0.1.0")]),
            Facts("botany", "0.1.0", requires: [Range("soil", "0.1.0")]),
            Facts("soil", "0.1.0"),
            Facts("tools", "0.1.0"));

        await Assert.That(ModInstall.Ordered(["garden", "botany", "fish", "soil"], id => enabled.TryGetValue(id, out ModFacts? mod) ? mod.Requires.Select(required => required.Id) : []))
            .IsEquivalentTo(["soil", "botany", "garden", "fish"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Apply_swaps_a_ready_mod_into_its_folder()
    {
        string target = InstalledMod("Botany", "0.1.0");
        Stage("botany", "0.2.0", target);

        ModInstall.Apply(Updates, Mods, _ => { }, message => Assert.Fail(message));

        await Assert.That(File.ReadAllText(Path.Combine(target, "mod.toml"))).Contains("0.2.0");
        await Assert.That(File.Exists(Path.Combine(target, "old.txt"))).IsFalse();
        await Assert.That(Directory.Exists(Updates)).IsFalse();
        await Assert.That(Directory.GetDirectories(Mods)).IsEquivalentTo([target], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Apply_leaves_the_mod_settings_and_data_folder_alone()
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

        await Assert.That(File.ReadAllText(settings)).IsEqualTo("{\"on\":false}");
        await Assert.That(File.ReadAllText(data)).IsEqualTo("saved");
    }

    [Test]
    public async Task Apply_puts_the_installed_mod_back_when_the_staged_folder_cannot_be_moved()
    {
        string target = InstalledMod("Botany", "0.1.0");
        string stage = Stage("botany", "0.2.0", target);
        List<string> warnings = [];

        using (Lock(stage))
        {
            ModInstall.Apply(Updates, Mods, _ => { }, warnings.Add);
        }

        // A second warning says the still locked staging folder could not be cleared.
        await Assert.That(warnings[0]).StartsWith("botany was not updated and stays as installed");
        await Assert.That(File.ReadAllText(Path.Combine(target, "mod.toml"))).Contains("0.1.0");
        await Assert.That(File.Exists(Path.Combine(target, "old.txt"))).IsTrue();
    }

    [Test]
    public async Task Apply_refuses_a_target_outside_the_Mods_folder()
    {
        string outside = Directory.CreateDirectory(Path.Combine(_folder, "Elsewhere")).FullName;
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "kept");
        Stage("botany", "0.2.0", outside);
        List<string> warnings = [];

        ModInstall.Apply(Updates, Mods, _ => { }, warnings.Add);

        await Assert.That(warnings).HasSingleItem();
        await Assert.That(Directory.GetFiles(outside).Select(file => Path.GetFileName(file))).IsEquivalentTo(["keep.txt"], CollectionOrdering.Matching);
        await Assert.That(Directory.Exists(Updates)).IsFalse();
    }

    [Test]
    public async Task Apply_installs_a_ready_mod_that_has_no_folder_and_returns_its_id()
    {
        string installed = InstalledMod("Garden", "1.0.0");
        string target = Path.Combine(Mods, "botany");
        Stage("botany", "0.2.0", target);

        List<string> added = ModInstall.Apply(Updates, Mods, _ => { }, message => Assert.Fail(message));

        await Assert.That(added).IsEquivalentTo(["botany"], CollectionOrdering.Matching);
        await Assert.That(File.ReadAllText(Path.Combine(target, "mod.toml"))).Contains("0.2.0");
        await Assert.That(Directory.GetDirectories(Mods)).IsEquivalentTo([installed, target]);
        await Assert.That(Directory.Exists(Updates)).IsFalse();
    }

    [Test]
    public async Task Apply_returns_no_id_for_an_update()
    {
        Stage("botany", "0.2.0", InstalledMod("Botany", "0.1.0"));

        await Assert.That(ModInstall.Apply(Updates, Mods, _ => { }, message => Assert.Fail(message))).IsEmpty();
    }

    [Test]
    [Arguments("Elsewhere", "botany")]
    [Arguments("Mods", "other")]
    public async Task Apply_installs_only_into_a_folder_named_as_the_id_inside_the_Mods_folder(string parent, string name)
    {
        Directory.CreateDirectory(Mods);
        string target = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, parent)).FullName, name);
        Stage("botany", "0.2.0", target);
        List<string> warnings = [];

        List<string> added = ModInstall.Apply(Updates, Mods, _ => { }, warnings.Add);

        await Assert.That(added).IsEmpty();
        await Assert.That(warnings).HasSingleItem();
        await Assert.That(Directory.Exists(target)).IsFalse();
    }

    [Test]
    public async Task Refusal_lets_a_new_install_miss_a_mod_it_requires_but_not_break_a_range()
    {
        Dictionary<string, ModFacts> enabled = Enabled(Facts("garden", "1.0.0", requires: [Range("botany", "0.2.0")]));

        await Assert.That(ModInstall.Refusal(Facts("botany", "0.2.0", requires: [Range("soil", "1.0.0")]), "botany", "0.2.0", enabled, "1.0.0", _noneUnchecked, newInstall: true)).IsNull();
        await Assert.That(ModInstall.Refusal(Facts("botany", "0.1.0"), "botany", "0.1.0", enabled, "1.0.0", _noneUnchecked, newInstall: true)).IsEqualTo("garden requires botany >= 0.2.0.");
    }

    [Test]
    public async Task Closing_disables_the_roots_of_a_mod_that_is_not_ready_and_enables_a_ready_mod_a_root_still_needs()
    {
        (ModUpdate, bool)[] rows =
        [
            (new ModUpdate("update", "0.1.0", "0.2.0", "", "", null), false),
            (new ModUpdate("soil", "", "0.1.0", "", "", null) { RequiredBy = ["botany"], Roots = ["garden"] }, false),
            (new ModUpdate("botany", "0.1.0", "", "", "", null) { RequiredBy = ["garden"], Roots = ["garden"], Enable = true }, true),
            (new ModUpdate("tools", "0.1.0", "", "", "", null) { RequiredBy = ["garden", "orchard"], Roots = ["garden", "orchard"], Enable = true }, true),
            (new ModUpdate("water", "", "0.1.0", "", "", null) { RequiredBy = ["orchard"], Roots = ["orchard"] }, true),
        ];

        (HashSet<string> disable, List<string> enable) = ModInstall.Closing(rows);

        // botany is the mod in between: it is not in the manifest as enabled, so it is not disabled, and nothing left needs it.
        await Assert.That(disable).IsEquivalentTo(["garden"]);
        await Assert.That(enable).IsEquivalentTo(["tools"]);
    }

    [Test]
    public async Task Unmet_holds_a_mod_whose_required_mod_is_not_enabled_and_the_mods_that_require_that_one()
    {
        ModFacts[] mods =
        [
            Facts("soil", "1.0.0"),
            Facts("botany", "0.1.0", requires: [Range("water", "0.1.0")]),
            Facts("garden", "1.0.0", requires: [Range("botany", "0.1.0"), Range("soil", "0.1.0")]),
            Facts("tools", "1.0.0", requires: [Range("soil", "0.1.0")]),
        ];

        HashSet<string> unmet = ModInstall.Unmet(mods, ["core", "soil", "botany", "garden", "tools"]);

        await Assert.That(unmet).IsEquivalentTo(["botany", "garden"]);
    }

    [Test]
    public async Task Placed_moves_an_added_mod_before_the_first_mod_that_requires_it()
    {
        Dictionary<string, string[]> requires = new() { ["garden"] = ["botany"], ["orchard"] = ["botany"], ["botany"] = ["soil"] };

        List<string> placed = ModInstall.Placed(
            ["core", "tools", "garden", "orchard", "soil", "botany"], ["botany", "soil"], id => requires.GetValueOrDefault(id, []));

        await Assert.That(placed).IsEquivalentTo(["core", "tools", "soil", "botany", "garden", "orchard"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Placed_keeps_the_order_when_nothing_requires_the_added_mod_or_it_is_already_first()
    {
        Dictionary<string, string[]> requires = new() { ["garden"] = ["botany"], ["botany"] = ["garden"] };

        await Assert.That(ModInstall.Placed(["core", "botany", "garden", "tools"], ["botany", "tools"], id => requires.GetValueOrDefault(id, [])))
            .IsEquivalentTo(["core", "botany", "garden", "tools"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Apply_clears_what_is_staged_but_not_ready()
    {
        string target = InstalledMod("Botany", "0.1.0");
        Directory.CreateDirectory(Path.Combine(Updates, "botany"));
        File.WriteAllText(Path.Combine(Updates, "botany.zip"), "partial");

        ModInstall.Apply(Updates, Mods, _ => { }, message => Assert.Fail(message));

        await Assert.That(Directory.Exists(Updates)).IsFalse();
        await Assert.That(File.ReadAllText(Path.Combine(target, "mod.toml"))).Contains("0.1.0");
    }

    internal static ModFacts Facts(string id, string version, bool fitsGame = true, ModRequirement[]? requires = null, ModRequirement[]? incompatible = null) =>
        new(id, version, Version.Parse(version), fitsGame, ">= 2.0.0", requires ?? [], incompatible ?? []);

    // A requirement of at least min and, when it is given, below below, as the game writes it.
    internal static ModRequirement Range(string id, string min, string? below = null) => new(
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