using System.Collections.Concurrent;

namespace TorpediaML.Tests;

public sealed class ModUpdatesTests : IDisposable
{
    private readonly string _modsRoot = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_modsRoot, true);

    [Theory]
    [InlineData("version = \"0.1.0\"\n\n[torpediaml]\nupdate = \"https://github.com/o/r\"\n", "0.1.0", "https://github.com/o/r")]
    [InlineData("version = '0.1.0' # note\r\n[torpediaml] # ours\r\nupdate = 'https://github.com/o/r'\r\n", "0.1.0", "https://github.com/o/r")]
    [InlineData("id = \"m\"\nversion = \"0.1.0\"\n", "0.1.0", null)]
    [InlineData("version = \"0.1.0\"\nupdate = \"https://github.com/o/r\"\n", "0.1.0", null)]
    [InlineData("version = \"0.1.0\"\n[other]\nupdate = \"https://github.com/o/r\"\n", "0.1.0", null)]
    [InlineData("version = \"0.1.0\"\n[[torpediaml]]\nupdate = \"https://github.com/o/r\"\n", "0.1.0", null)]
    [InlineData("[torpediaml]\nversion = \"0.1.0\"\nupdate = \"https://github.com/o/r\"\n", null, "https://github.com/o/r")]
    [InlineData("version = \"0.1.0\"\n[torpediaml]\nupdate = \"https://github.com/o/\\u0072\"\n", "0.1.0", null)]
    public void ReadToml_reads_the_version_and_the_update_key_of_the_torpediaml_table(string toml, string? version, string? update)
    {
        Assert.Equal((version, update), ModUpdates.ReadToml(toml));
    }

    [Fact]
    public void Find_returns_enabled_mods_with_an_update_address_in_manifest_order()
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

        Assert.Equal(
            [new UpdatableMod("beta", "0.1.0", "https://github.com/owner/beta"), new UpdatableMod("alpha", "0.1.0", "https://github.com/owner/alpha")],
            mods);
    }

    [Fact]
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

        List<ModUpdate> updates = await ModUpdates.Check(mods, [source], log.Enqueue);

        Assert.Equal(
            [new ModUpdate("newer", "0.1.0", "0.2.0", "release:test:newer@0.2.0", "download:test:newer@0.2.0/newer", "test:newer")],
            updates);
        Assert.Equal(3, log.Count);
        Assert.Contains("text: latest release tag latest is not MAJOR.MINOR.PATCH, so it is ignored", log);
        Assert.Contains("prefixed: latest release tag v0.2.0 is not MAJOR.MINOR.PATCH, so it is ignored", log);
        Assert.Contains(log, line => line.StartsWith("none: no release found", StringComparison.Ordinal));
    }

    [Fact]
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

        List<ModUpdate> updates = await ModUpdates.Check(mods, [source], log.Enqueue);

        Assert.Equal(["good"], updates.Select(update => update.Id));
        Assert.Equal(["test:broken", "test:good"], source.Requested.Order());
        Assert.Equal(3, log.Count);
        Assert.Contains(log, line => line.StartsWith("broken: update check failed", StringComparison.Ordinal));
        Assert.Contains(log, line => line.StartsWith("elsewhere:", StringComparison.Ordinal));
        Assert.Contains(log, line => line.StartsWith("badversion:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("https://github.com/TorpediaML/TorpediaML", true)]
    [InlineData("https://github.com/owner-1/repo_name.x", true)]
    [InlineData("http://github.com/owner/repo", false)]
    [InlineData("https://gitlab.com/owner/repo", false)]
    [InlineData("https://github.com.evil.example/owner/repo", false)]
    [InlineData("https://github.com/owner", false)]
    [InlineData("https://github.com/owner/repo/", false)]
    [InlineData("https://github.com/owner/repo/releases", false)]
    [InlineData("https://github.com/owner/repo?tab=releases", false)]
    [InlineData("https://github.com/owner/repo#readme", false)]
    [InlineData("https://github.com/owner/..", false)]
    [InlineData("https://github.com/owner/repo\n", false)]
    [InlineData("", false)]
    public void GitHubSource_accepts_only_an_exact_repository_address(string address, bool accepted)
    {
        Assert.Equal(accepted, new GitHubSource().Accepts(address));
    }

    [Fact]
    public void GitHubSource_builds_the_release_page_from_the_repository_and_tag()
    {
        Assert.Equal("https://github.com/owner/repo/releases/tag/0.2.0", new GitHubSource().ReleaseUrl("https://github.com/owner/repo", "0.2.0"));
    }

    [Fact]
    public void GitHubSource_builds_the_download_from_the_repository_mod_id_and_tag()
    {
        Assert.Equal(
            "https://github.com/owner/repo/releases/download/0.2.0/botany-0.2.0.zip",
            new GitHubSource().DownloadUrl("https://github.com/owner/repo", "botany", "0.2.0"));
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
            toml += $"\n[torpediaml]\nupdate = \"{update}\"\n";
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

        public async Task<string?> LatestTag(string address)
        {
            Requested.Enqueue(address);
            await Task.Yield();
            return Tags.TryGetValue(address, out string? tag) ? tag : throw new HttpRequestException("host is down");
        }

        public string ReleaseUrl(string address, string tag) => $"release:{address}@{tag}";

        public string DownloadUrl(string address, string id, string tag) => $"download:{address}@{tag}/{id}";
    }
}
