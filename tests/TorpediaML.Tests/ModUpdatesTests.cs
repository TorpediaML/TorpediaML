using System.Collections.Concurrent;

namespace TorpediaML.Tests;

public sealed class ModUpdatesTests : IDisposable
{
    private static readonly Func<string, Task<string?>> _noIndex = id => throw new InvalidOperationException($"{id} was looked up in the index");

    private readonly string _modsRoot = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_modsRoot, true);

    [Test]
    public async Task Check_does_not_offer_a_version_that_does_not_fit()
    {
        FakeSource source = new(new() { ["test:tagged"] = "0.3.0", ["test:free"] = "0.3.0" });
        UpdatableMod[] mods = [new("tagged", "0.1.0", "test:tagged"), new("free", "0.1.0", "test:free"), new("listed", "0.1.0", null)];
        ConcurrentQueue<string> log = new();

        List<ModUpdate> updates = await ModUpdates.Check(
            mods,
            [source],
            id => Task.FromResult<string?>(ModIndexTests.Entry(id, ModIndexTests.Version("0.2.0"), ModIndexTests.Version("0.3.0"))),
            log.Enqueue,
            preview: false,
            (id, version) => id == "free" || version != "0.3.0");

        await Assert.That(updates.Select(update => (update.Id, update.Latest))).IsEquivalentTo([("free", "0.3.0"), ("listed", "0.2.0")], CollectionOrdering.Matching);
        await Assert.That(log).IsEquivalentTo(["tagged: 0.3.0 is released, but an enabled mod requires another version, so it is not offered"]);
    }

    [Test]
    [Arguments("version = \"0.1.0\"\n\n[torpediaml.github]\nurl = \"https://github.com/o/r\"\n", "0.1.0", "https://github.com/o/r", null, false)]
    [Arguments("version = '0.1.0' # note\r\n[torpediaml.github] # ours\r\nurl = 'https://github.com/o/r'\r\n", "0.1.0", "https://github.com/o/r", null, false)]
    [Arguments("id = \"m\"\nversion = \"0.1.0\"\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\nurl = \"https://github.com/o/r\"\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\n[torpediaml]\nurl = \"https://github.com/o/r\"\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\n[other.github]\nurl = \"https://github.com/o/r\"\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\n[[torpediaml.github]]\nurl = \"https://github.com/o/r\"\n", "0.1.0", null, null, false)]
    [Arguments("[torpediaml.github]\nversion = \"0.1.0\"\nurl = \"https://github.com/o/r\"\n", null, "https://github.com/o/r", null, false)]
    [Arguments("version = \"0.1.0\"\n[torpediaml.github]\nurl = \"https://github.com/o/\\u0072\"\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.3.0\"\n[torpediaml]\nmod_version_preview = 1 # first\nrequired_version = \"0.6.0-preview.1\"\n\n[torpediaml.github]\nurl = \"https://github.com/o/r\"\n", "0.3.0-preview.1", "https://github.com/o/r", "0.6.0-preview.1", false)]
    [Arguments("version = \"0.1.0\"\n[torpediaml]\nmod_version_preview = \"2\"\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\nmod_version_preview = 2\nrequired_version = \"0.6.0\"\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\n[torpediaml.github]\nmod_version_preview = 2\nrequired_version = \"0.6.0\"\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\n[torpediaml]\nrequired_version = 6\n", "0.1.0", null, "6", false)]
    [Arguments("version = 1\n[torpediaml]\nmod_version_preview = 2\n", null, null, null, false)]
    [Arguments("version = \"0.1.0\"\n[torpediaml]\nupdate = \"https://github.com/o/r\"\npreview = 2\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\n[torpediaml]\nindex = true # listed\n", "0.1.0", null, null, true)]
    [Arguments("version = \"0.1.0\"\n[torpediaml]\nindex = false\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\n[torpediaml]\nindex = \"true\"\n", "0.1.0", null, null, false)]
    [Arguments("version = \"0.1.0\"\nindex = true\n[torpediaml.github]\nindex = true\n", "0.1.0", null, null, false)]
    [Arguments("version = true\n[torpediaml]\nrequired_version = true\n", null, null, null, false)]
    public async Task ReadToml_reads_the_version_the_github_url_the_required_version_and_the_index_opt_in(string toml, string? version, string? address, string? required, bool index)
    {
        await Assert.That(ModUpdates.ReadToml(toml)).IsEqualTo((version, address, required, index));
    }

    [Test]
    public async Task ReadToml_reports_update_and_preview_in_the_torpediaml_table_with_their_new_keys()
    {
        List<string> log = [];

        ModUpdates.ReadToml("version = \"0.1.0\"\npreview = 1\n[torpediaml]\nupdate = \"https://github.com/o/r\"\npreview = 2\n", log.Add);

        await Assert.That(log).IsEquivalentTo(
            [
                "update in [torpediaml] is no longer read; name the address as url in [torpediaml.github]",
                "preview in [torpediaml] is no longer read; use mod_version_preview",
            ],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Find_returns_enabled_mods_with_an_update_address_in_manifest_order()
    {
        Dictionary<string, string> folders = new()
        {
            ["core"] = Mod("Core", "https://github.com/owner/core"),
            ["beta"] = Mod("Beta", "https://github.com/owner/beta"),
            ["alpha"] = Mod("Alpha", "https://github.com/owner/alpha"),
            ["off"] = Mod("Off", "https://github.com/owner/off"),
            ["plain"] = Mod("Plain", null),
            ["notoml"] = Directory.CreateDirectory(Path.Combine(_modsRoot, "NoToml")).FullName,
        };
        (string, bool)[] manifest =
        [
            ("core", true), ("beta", true), ("off", false), ("plain", true), ("notoml", true), ("missing", true), ("alpha", true),
        ];

        List<UpdatableMod> mods = ModUpdates.Find(manifest, folders);

        await Assert.That(mods).IsEquivalentTo([new UpdatableMod("beta", "0.1.0", "https://github.com/owner/beta"), new UpdatableMod("alpha", "0.1.0", "https://github.com/owner/alpha")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Find_returns_a_mod_in_the_index_with_the_repository_it_names_and_no_address()
    {
        string folder = Mod("Listed", "https://github.com/owner/listed");
        string toml = Path.Combine(folder, "mod.toml");
        File.WriteAllText(toml, File.ReadAllText(toml).Replace("[torpediaml.github]", "[torpediaml]\nindex = true\n[torpediaml.github]"));

        List<UpdatableMod> mods = ModUpdates.Find([("listed", true)], new Dictionary<string, string> { ["listed"] = folder });

        await Assert.That(mods).IsEquivalentTo([new UpdatableMod("listed", "0.1.0", null, "https://github.com/owner/listed")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Check_reads_a_mod_without_an_address_from_the_index_only()
    {
        FakeSource source = new([]);
        UpdatableMod[] mods = [new("listed", "0.1.0", null), new("absent", "0.1.0", null), new("down", "0.1.0", null)];
        ConcurrentQueue<string> log = new();

        List<ModUpdate> updates = await ModUpdates.Check(mods, [source], Entry, log.Enqueue, preview: false);

        await Assert.That(updates.Select(update => (update.Id, update.Latest))).IsEquivalentTo([("listed", "0.2.0")], CollectionOrdering.Matching);
        await Assert.That(source.Requested).IsEmpty();
        await Assert.That(log.Order()).IsEquivalentTo(
            ["absent: it is not listed in the mod index", "down: update check failed: index is down"], CollectionOrdering.Matching);

        static async Task<string?> Entry(string id)
        {
            await Task.Yield();
            return id switch
            {
                "listed" => ModIndexTests.Entry("listed", ModIndexTests.Version("0.2.0")),
                "absent" => null,
                _ => throw new HttpRequestException("index is down"),
            };
        }
    }

    [Test]
    public async Task Check_lists_only_mods_whose_latest_tag_is_a_newer_version()
    {
        FakeSource source = new(new()
        {
            ["test:newer"] = "0.2.0",
            ["test:equal"] = "0.1.0",
            ["test:older"] = "0.0.9",
            ["test:text"] = "latest",
            ["test:prefixed"] = "v0.2.0",
            ["test:none"] = null,
        });
        UpdatableMod[] mods = [.. source.Tags.Keys.Select(address => new UpdatableMod(address[5..], "0.1.0", address))];

        ConcurrentQueue<string> log = new();

        List<ModUpdate> updates = await ModUpdates.Check(mods, [source], _noIndex, log.Enqueue, preview: false);

        await Assert.That(updates).IsEquivalentTo([new ModUpdate("newer", "0.1.0", "0.2.0", "release:test:newer@0.2.0", "download:test:newer@0.2.0/newer", "test:newer")], CollectionOrdering.Matching);
        await Assert.That(log.Count).IsEqualTo(3);
        await Assert.That(log).Contains("text: latest release tag latest is not MAJOR.MINOR.PATCH, so it is ignored");
        await Assert.That(log).Contains("prefixed: latest release tag v0.2.0 is not MAJOR.MINOR.PATCH, so it is ignored");
        await Assert.That(log).Contains(line => line.StartsWith("none: no release found", StringComparison.Ordinal));
    }

    [Test]
    public async Task Check_offers_a_preview_only_with_previews_on_and_a_go_back_from_a_preview_with_them_off()
    {
        FakeSource source = new(new() { ["test:ahead"] = "0.2.0-preview.1", ["test:back"] = "0.1.0" });
        UpdatableMod[] mods = [new("ahead", "0.1.0", "test:ahead"), new("back", "0.2.0-preview.1", "test:back")];

        List<ModUpdate> off = await ModUpdates.Check(mods, [source], _noIndex, _ => { }, preview: false);
        List<ModUpdate> on = await ModUpdates.Check(mods, [source], _noIndex, _ => { }, preview: true);

        await Assert.That(off.Select(update => (update.Id, update.GoBack))).IsEquivalentTo([("back", true)], CollectionOrdering.Matching);
        await Assert.That(on.Select(update => (update.Id, update.GoBack))).IsEquivalentTo([("ahead", false)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Check_leaves_out_a_failing_host_and_never_requests_an_address_no_source_accepts()
    {
        FakeSource source = new(new() { ["test:good"] = "0.2.0" });
        UpdatableMod[] mods =
        [
            new("good", "0.1.0", "test:good"),
            new("broken", "0.1.0", "test:broken"),
            new("elsewhere", "0.1.0", "https://example.com/owner/repo"),
            new("badversion", "1.0", "test:good"),
        ];
        ConcurrentQueue<string> log = new();

        List<ModUpdate> updates = await ModUpdates.Check(mods, [source], _noIndex, log.Enqueue, preview: false);

        await Assert.That(updates.Select(update => update.Id)).IsEquivalentTo(["good"], CollectionOrdering.Matching);
        await Assert.That(source.Requested.Order()).IsEquivalentTo(["test:broken", "test:good"], CollectionOrdering.Matching);
        await Assert.That(log.Count).IsEqualTo(3);
        await Assert.That(log).Contains(line => line.StartsWith("broken: update check failed", StringComparison.Ordinal));
        await Assert.That(log).Contains(line => line.StartsWith("elsewhere:", StringComparison.Ordinal));
        await Assert.That(log).Contains(line => line.StartsWith("badversion:", StringComparison.Ordinal));
    }

    [Test]
    [Arguments("https://github.com/TorpediaML/TorpediaML", true)]
    [Arguments("https://github.com/owner-1/repo_name.x", true)]
    [Arguments("http://github.com/owner/repo", false)]
    [Arguments("https://gitlab.com/owner/repo", false)]
    [Arguments("https://github.com.evil.example/owner/repo", false)]
    [Arguments("https://github.com/owner", false)]
    [Arguments("https://github.com/owner/repo/", false)]
    [Arguments("https://github.com/owner/repo/releases", false)]
    [Arguments("https://github.com/owner/repo?tab=releases", false)]
    [Arguments("https://github.com/owner/repo#readme", false)]
    [Arguments("https://github.com/owner/..", false)]
    [Arguments("https://github.com/owner/repo\n", false)]
    [Arguments("", false)]
    public async Task GitHubSource_accepts_only_an_exact_repository_address(string address, bool accepted)
    {
        await Assert.That(new GitHubSource(Updater.CheckTimeout).Accepts(address)).IsEqualTo(accepted);
    }

    [Test]
    public async Task GitHubSource_builds_the_release_page_from_the_repository_and_tag()
    {
        await Assert.That(new GitHubSource(Updater.CheckTimeout).ReleaseUrl("https://github.com/owner/repo", "0.2.0")).IsEqualTo("https://github.com/owner/repo/releases/tag/0.2.0");
    }

    [Test]
    public async Task GitHubSource_builds_the_download_from_the_repository_mod_id_and_tag()
    {
        await Assert.That(new GitHubSource(Updater.CheckTimeout).DownloadUrl("https://github.com/owner/repo", "botany", "0.2.0")).IsEqualTo("https://github.com/owner/repo/releases/download/0.2.0/botany-0.2.0.zip");
    }

    /// <summary>
    /// Creates a mod folder with a mod.toml at version 0.1.0, naming <paramref name="update"/> when it is given.
    /// </summary>
    private string Mod(string name, string? update)
    {
        string folder = Directory.CreateDirectory(Path.Combine(_modsRoot, name)).FullName;
        string toml = $"id = \"{name.ToLowerInvariant()}\"\nname = \"{name}\"\nversion = \"0.1.0\"\n";
        if (update is not null)
        {
            toml += $"\n[torpediaml.github]\nurl = \"{update}\"\n";
        }
        File.WriteAllText(Path.Combine(folder, "mod.toml"), toml);
        return folder;
    }

    // Accepts addresses that start with test:, answers with the given tag and throws for an address it has no tag for.
    private sealed class FakeSource(Dictionary<string, string?> tags) : IModUpdateSource
    {
        public Dictionary<string, string?> Tags { get; } = tags;

        public ConcurrentQueue<string> Requested { get; } = new();

        public bool Accepts(string address) => address.StartsWith("test:", StringComparison.Ordinal);

        public async Task<string?> LatestTag(string address, bool preview)
        {
            Requested.Enqueue(address);
            await Task.Yield();
            return Tags.TryGetValue(address, out string? tag) ? tag : throw new HttpRequestException("host is down");
        }

        public string ReleaseUrl(string address, string tag) => $"release:{address}@{tag}";

        public string DownloadUrl(string address, string id, string tag) => $"download:{address}@{tag}/{id}";
    }
}