using System.Collections.Concurrent;

namespace TorpediaML.Tests;

public sealed class RequiredModsTests
{
    private readonly ConcurrentQueue<string> _log = new();

    private readonly ConcurrentQueue<string> _lookedUp = new();

    [Test]
    [Arguments("0.2.0", null, false, "0.10.0")]
    [Arguments("0.2.0", null, true, "0.11.0-preview.1")]
    [Arguments("0.2.0", "0.10.0", true, "0.9.0")]
    [Arguments("0.11.0", null, true, "0.11.0-preview.1")]
    [Arguments("0.11.0", null, false, "")]
    [Arguments("1.0.0", null, true, "")]
    public async Task A_mod_that_is_not_installed_is_offered_at_the_highest_version_in_the_required_range(string min, string? below, bool preview, string offered)
    {
        Dictionary<string, string> index = new()
        {
            ["botany"] = ModIndexTests.Entry(
                "botany", Version("0.9.0"), Version("0.10.0"), Version("0.2.0"), Version("0.11.0-preview.1"), Version("0.12.0", yanked: true), Version("latest")),
        };

        List<ModUpdate> rows = await Find([Facts("garden", "1.0.0", Range("botany", min, below))], index, preview: preview);

        await Assert.That(rows.Select(row => (row.Id, row.Latest, row.Added))).IsEquivalentTo([("botany", offered, true)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_mod_is_offered_once_at_a_version_every_mod_requiring_it_accepts()
    {
        ModFacts[] installed =
        [
            Facts("garden", "1.0.0", Range("botany", "0.2.0"), Range("core", "1.0.0"), Range("tools", "0.1.0")),
            Facts("orchard", "1.0.0", Range("botany", "0.1.0", "0.10.0")),
            Facts("tools", "0.1.0"),
        ];
        Dictionary<string, string> index = new() { ["botany"] = ModIndexTests.Entry("botany", Version("0.9.0"), Version("0.10.0")) };

        ModUpdate row = (await Find(installed, index)).Single();

        await Assert.That((row.Id, row.Latest, row.File)).IsEqualTo(("botany", "0.9.0", new ListedFile("ab12", 42)));
        await Assert.That(row.RequiredBy!).IsEquivalentTo(["garden", "orchard"], CollectionOrdering.Matching);
        await Assert.That(row.Roots!).IsEquivalentTo(["garden", "orchard"]);
        await Assert.That(_lookedUp.Distinct()).IsEquivalentTo(["botany"]);
    }

    [Test]
    public async Task A_mod_that_cannot_be_had_says_why_and_one_whose_lookup_failed_is_left_out()
    {
        ModFacts[] installed =
        [
            Facts("garden", "1.0.0", Range("listed", "0.1.0"), Range("absent", "0.1.0"), Range("toonew", "9.0.0"), Range("offline", "0.1.0"),
                new ModRequirement("../evil", "../evil", _ => true), Range("foreign", "0.1.0"), Range("broken", "0.1.0")),
        ];
        Dictionary<string, string> index = new()
        {
            ["listed"] = ModIndexTests.Entry("listed", Version("0.2.0")),
            ["toonew"] = ModIndexTests.Entry("toonew", Version("0.2.0")),
            ["foreign"] = ModIndexTests.Entry("foreign", Version("0.2.0", url: "https://github.com/owner/other/releases/download/0.2.0/mod.zip")),
            ["broken"] = """{ "spec_version": 1, "id": "broken", "versions": 5 }""",
        };

        List<ModUpdate> rows = await Find(installed, index);

        await Assert.That(rows.Select(row => (row.Id, row.Latest, row.Unavailable?[..Math.Min(52, row.Unavailable.Length)]))).IsEquivalentTo(
            [
                ("listed", "0.2.0", null),
                ("absent", "", "It is not listed in the mod index."),
                ("toonew", "", "The mod index lists no version that fits toonew >= 9"),
                ("../evil", "", "It is not listed in the mod index."),
                ("foreign", "", "It cannot be downloaded: the index lists 0.2.0 at ht"),
                ("broken", "", "It cannot be downloaded: its index entry cannot be r"),
            ],
            CollectionOrdering.Matching);
        await Assert.That(rows.All(row => row.RequiredBy!.SequenceEqual(["garden"]))).IsTrue();
        await Assert.That(_log.Single()).StartsWith("offline: it is required by garden and could not be looked up");
    }

    [Test]
    public async Task A_chain_is_found_in_one_run_with_the_enabled_mod_at_its_root()
    {
        Dictionary<string, string> index = new()
        {
            ["botany"] = ModIndexTests.Entry("botany", Version("0.2.0", requires: ["soil >= 0.1.0", "tools"])),
            ["soil"] = ModIndexTests.Entry("soil", Version("0.1.0", requires: ["water < 1.0.0"])),
            ["water"] = ModIndexTests.Entry("water", Version("0.5.0"), Version("1.0.0")),
        };

        List<ModUpdate> rows = await Find([Facts("garden", "1.0.0", Range("botany", "0.1.0")), Facts("tools", "0.1.0")], index);

        await Assert.That(rows.Select(row => (row.Id, row.Latest, string.Join(",", row.RequiredBy!), string.Join(",", row.Roots!)))).IsEquivalentTo(
            [("botany", "0.2.0", "garden", "garden"), ("soil", "0.1.0", "botany", "garden"), ("water", "0.5.0", "soil", "garden")],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_mod_that_two_mods_in_a_chain_require_is_listed_once_with_both()
    {
        Dictionary<string, string> index = new()
        {
            ["botany"] = ModIndexTests.Entry("botany", Version("0.2.0", requires: ["soil >= 0.1.0"])),
            ["tools"] = ModIndexTests.Entry("tools", Version("0.1.0", requires: ["soil < 0.3.0"])),
            ["soil"] = ModIndexTests.Entry("soil", Version("0.2.0"), Version("0.3.0")),
        };
        ModFacts[] installed = [Facts("garden", "1.0.0", Range("botany", "0.1.0")), Facts("orchard", "1.0.0", Range("tools", "0.1.0"))];

        ModUpdate soil = (await Find(installed, index)).Single(row => row.Id == "soil");

        await Assert.That(soil.Latest).IsEqualTo("0.2.0");
        await Assert.That(soil.RequiredBy!).IsEquivalentTo(["botany", "tools"]);
        await Assert.That(soil.Roots!).IsEquivalentTo(["garden", "orchard"]);
    }

    [Test]
    public async Task Mods_that_require_each_other_end_the_run()
    {
        Dictionary<string, string> index = new()
        {
            ["botany"] = ModIndexTests.Entry("botany", Version("0.2.0", requires: ["soil"])),
            ["soil"] = ModIndexTests.Entry("soil", Version("0.1.0", requires: ["botany >= 0.2.0"])),
        };

        List<ModUpdate> rows = await Find([Facts("garden", "1.0.0", Range("botany", "0.1.0"))], index);

        await Assert.That(rows.Select(row => (row.Id, row.Latest, string.Join(",", row.RequiredBy!), string.Join(",", row.Roots!)))).IsEquivalentTo(
            [("botany", "0.2.0", "garden,soil", "garden"), ("soil", "0.1.0", "botany", "garden")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_chain_longer_than_the_limit_is_ended()
    {
        Dictionary<string, string> index = Enumerable.Range(0, 50).ToDictionary(
            i => $"mod{i}", i => ModIndexTests.Entry($"mod{i}", Version("0.1.0", requires: [$"mod{i + 1}"])));

        List<ModUpdate> rows = await Find([Facts("garden", "1.0.0", Range("mod0", "0.1.0"))], index);

        await Assert.That(rows.Count).IsEqualTo(33);
        await Assert.That(rows.Take(32).All(row => row.Unavailable is null)).IsTrue();
        await Assert.That(rows[32].Unavailable!).StartsWith("More than 32 mods are required");
        await Assert.That(_lookedUp).DoesNotContain("mod33");
    }

    [Test]
    public async Task A_version_is_passed_over_when_what_it_requires_cannot_be_met()
    {
        Dictionary<string, string> index = new()
        {
            ["botany"] = ModIndexTests.Entry(
                "botany",
                Version("0.6.0", requires: ["soil>=0.1.0"]),
                Version("0.5.0", requires: ["unlisted"]),
                Version("0.4.0", requires: ["soil >= 9.0.0"]),
                Version("0.3.0", requires: ["tools >= 2.0.0"]),
                Version("0.2.0", requires: ["soil >= 0.1.0", "tools >= 1.0.0"])),
            ["soil"] = ModIndexTests.Entry("soil", Version("0.1.0")),
            // Listed at a version that would fit, but the installed mod is not replaced for a mod that is being downloaded.
            ["tools"] = ModIndexTests.Entry("tools", Version("2.0.0")),
        };

        List<ModUpdate> rows = await Find([Facts("garden", "1.0.0", Range("botany", "0.1.0")), Facts("tools", "1.0.0")], index, indexed: ["tools"]);

        await Assert.That(rows.Select(row => (row.Id, row.Latest))).IsEquivalentTo([("botany", "0.2.0"), ("soil", "0.1.0")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_mod_with_no_version_whose_requirements_can_be_met_names_what_is_missing()
    {
        Dictionary<string, string> index = new() { ["botany"] = ModIndexTests.Entry("botany", Version("0.2.0", requires: ["unlisted >= 1.0.0"])) };

        ModUpdate row = (await Find([Facts("garden", "1.0.0", Range("botany", "0.1.0"))], index)).Single();

        await Assert.That(row.Unavailable).IsEqualTo(
            "The mod index lists no version that fits botany >= 0.1.0. 0.2.0 requires unlisted >= 1.0.0, which cannot be met.");
    }

    [Test]
    public async Task A_required_mod_that_is_disabled_is_offered_to_be_enabled_and_what_it_requires_is_found()
    {
        ModFacts[] installed = [Facts("garden", "1.0.0", Range("soil", "0.1.0")), Facts("soil", "0.3.0", Range("water", "0.1.0"))];
        Dictionary<string, string> index = new() { ["water"] = ModIndexTests.Entry("water", Version("0.5.0")) };

        List<ModUpdate> rows = await Find(installed, index, enabled: ["garden"]);

        await Assert.That(rows[0]).IsEqualTo(new ModUpdate("soil", "0.3.0", "", "", "", null) { Enable = true, RequiredBy = rows[0].RequiredBy, Roots = rows[0].Roots });
        await Assert.That(rows.Select(row => (row.Id, row.Latest, string.Join(",", row.RequiredBy!), string.Join(",", row.Roots!)))).IsEquivalentTo(
            [("soil", "", "garden", "garden"), ("water", "0.5.0", "soil", "garden")], CollectionOrdering.Matching);
        await Assert.That(_lookedUp.Distinct()).IsEquivalentTo(["water"]);
    }

    [Test]
    public async Task A_required_mod_at_a_version_outside_the_range_is_offered_at_one_that_fits()
    {
        ModFacts[] installed =
        [
            Facts("garden", "1.0.0", Range("soil", "0.1.0", "2.0.0")),
            Facts("orchard", "1.0.0", Range("soil", "1.0.0")),
            Facts("soil", "2.0.0"),
            Facts("pond", "1.0.0", Range("water", "1.0.0")),
            Facts("water", "0.5.0"),
        ];
        Dictionary<string, string> index = new()
        {
            ["soil"] = ModIndexTests.Entry("soil", Version("0.9.0"), Version("1.5.0"), Version("2.0.0")),
            ["water"] = ModIndexTests.Entry("water", Version("1.0.0")),
        };

        List<ModUpdate> rows = await Find(installed, index, indexed: ["soil"]);

        ModUpdate soil = rows.Single(row => row.Id == "soil");
        await Assert.That((soil.Installed, soil.Latest, soil.GoBack, soil.Added, soil.Enable)).IsEqualTo(("2.0.0", "1.5.0", true, false, false));
        // orchard is met by the installed version, so declining the change does not stop it.
        await Assert.That(soil.Roots!).IsEquivalentTo(["garden"]);
        ModUpdate water = rows.Single(row => row.Id == "water");
        await Assert.That((water.Installed, water.Latest, water.Unavailable)).IsEqualTo(
            ("0.5.0", "", "0.5.0 is installed, which does not fit water >= 1.0.0, and it does not take its updates from the mod index."));
    }

    [Test]
    public async Task A_required_mod_that_is_disabled_and_outside_the_range_is_updated_and_enabled()
    {
        ModFacts[] installed = [Facts("garden", "1.0.0", Range("soil", "1.0.0")), Facts("soil", "0.5.0")];
        Dictionary<string, string> index = new() { ["soil"] = ModIndexTests.Entry("soil", Version("1.0.0")) };

        ModUpdate soil = (await Find(installed, index, enabled: ["garden"], indexed: ["soil"])).Single();

        await Assert.That((soil.Installed, soil.Latest, soil.Enable)).IsEqualTo(("0.5.0", "1.0.0", true));
    }

    [Test]
    public async Task Nothing_is_looked_up_when_every_required_mod_is_met()
    {
        ModFacts[] installed = [Facts("garden", "1.0.0", Range("soil", "0.1.0"), Range("core", "1.0.0")), Facts("soil", "0.1.0"), Facts("off", "1.0.0", Range("absent", "1.0.0"))];

        await Assert.That(await Find(installed, new(), enabled: ["garden", "soil"])).IsEmpty();
        await Assert.That(_lookedUp).IsEmpty();
    }

    private static string Version(string version, bool yanked = false, string? url = null, string[]? requires = null) =>
        ModIndexTests.Version(version, url: url, yanked: yanked, requires: requires);

    private static ModFacts Facts(string id, string version, params ModRequirement[] requires) => ModInstallTests.Facts(id, version, requires: requires);

    private static ModRequirement Range(string id, string min, string? below = null) => ModInstallTests.Range(id, min, below);

    // Every mod of installed is enabled unless enabled names those that are. indexed names the installed mods that take
    // their updates from the index.
    private Task<List<ModUpdate>> Find(ModFacts[] installed, Dictionary<string, string> index, string[]? enabled = null, string[]? indexed = null, bool preview = false) =>
        new RequiredMods(
            installed.ToDictionary(mod => mod.Id),
            new HashSet<string>(enabled ?? installed.Select(mod => mod.Id)),
            id => indexed?.Contains(id) == true ? new UpdatableMod(id, installed.Single(mod => mod.Id == id).Version, null) : null,
            id =>
            {
                _lookedUp.Enqueue(id);
                return id == "offline" ? throw new HttpRequestException("no route") : Task.FromResult(index.GetValueOrDefault(id));
            },
            System.Version.Parse,
            _log.Enqueue,
            preview).Find();
}
