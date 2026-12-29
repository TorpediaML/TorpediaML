namespace TorpediaML.Tests;

public sealed class ModIndexTests
{
    private const string _repo = "https://github.com/owner/repo";

    private static readonly UpdatableMod _mod = new("botany", "0.1.0", null);

    [Test]
    public async Task EntryUrl_is_in_the_folder_of_the_first_letter()
    {
        await Assert.That(ModIndex.EntryUrl("botany")).IsEqualTo("https://torpediaml.github.io/TorpediaML-index/mods/b/botany.json");
    }

    [Test]
    public async Task Read_returns_the_listed_release_with_its_hash_and_size()
    {
        string entry = Entry("botany", Version("0.2.0", tag: "botany/0.2.0"));

        await Assert.That(Read(entry)).IsEqualTo(new ModUpdate(
            "botany", "0.1.0", "0.2.0", _repo + "/releases/tag/botany/0.2.0", _repo + "/releases/download/botany/0.2.0/mod.zip", null, new ListedFile("ab12", 42)));
    }

    [Test]
    [Arguments("0.1.0", false, "0.10.0")]
    [Arguments("0.1.0", true, "0.11.0-preview.1")]
    [Arguments("0.10.0", false, null)]
    [Arguments("0.11.0-preview.1", false, "0.10.0")]
    [Arguments("0.11.0-preview.1", true, null)]
    public async Task Read_offers_the_highest_version_that_is_not_yanked(string installed, bool preview, string? offered)
    {
        string entry = Entry(
            "botany", Version("0.9.0"), Version("0.10.0"), Version("0.2.0"), Version("0.11.0-preview.1"), Version("0.12.0", yanked: true), Version("latest"));

        await Assert.That(Read(entry, installed, preview)?.Latest).IsEqualTo(offered);
    }

    [Test]
    [Arguments("https://github.com/owner/other/releases/download/0.2.0/mod.zip")]
    [Arguments("https://github.com/owner/repo-evil/releases/download/0.2.0/mod.zip")]
    [Arguments("https://github.com/owner/repo/releases/download/../../../other/mod.zip")]
    [Arguments("https://github.com/owner/repo/releases/download/%2e%2e/mod.zip")]
    [Arguments("https://github.com/owner/repo/releases/download/0.2.0/mod.zip?x=1")]
    [Arguments("https://github.com/owner/repo/releases/download/0.2.0/mod.exe")]
    [Arguments("https://github.com/owner/repo/archive/0.2.0.zip")]
    [Arguments("https://example.com/mod.zip")]
    public async Task Read_refuses_a_file_that_is_not_a_release_download_of_the_repository(string url)
    {
        await Assert.That(() => Read(Entry("botany", Version("0.2.0", url: url)))).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Read_refuses_an_entry_whose_repository_is_not_on_GitHub()
    {
        string entry = Entry("botany", Version("0.2.0")).Replace("https://github.com", "https://example.com");

        await Assert.That(() => Read(entry)).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Read_refuses_a_version_without_a_hash()
    {
        await Assert.That(() => Read(Entry("botany", Version("0.2.0").Replace("sha256", "md5")))).Throws<InvalidDataException>();
    }

    [Test]
    [Arguments("https://github.com/someone/else", "https://github.com/someone/else")]
    [Arguments("https://github.com/Owner/Repo", null)]
    [Arguments(null, null)]
    public async Task Read_names_the_repository_of_the_installed_mod_when_the_index_lists_another(string? named, string? reported)
    {
        ModUpdate? update = ModIndex.Read(Entry("botany", Version("0.2.0")), _mod with { Named = named }, Updater.ParseTag("0.1.0", preview: true)!.Value, false);

        await Assert.That(update!.Named).IsEqualTo(reported);
    }

    [Test]
    public async Task Read_refuses_the_entry_of_another_mod()
    {
        await Assert.That(() => Read(Entry("fisheries", Version("0.2.0")))).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Read_asks_for_a_TorpediaML_update_when_the_format_is_newer()
    {
        await Assert.That(() => Read("""{ "spec_version": 2, "id": { "name": "botany" }, "versions": {} }"""))
            .Throws<InvalidDataException>().WithMessageContaining("update TorpediaML");
    }

    /// <summary>
    /// An index entry with a field TorpediaML does not know, listing <paramref name="versions"/> from <see cref="Version"/>.
    /// </summary>
    internal static string Entry(string id, params string[] versions) =>
        $$"""{ "spec_version": 1, "id": "{{id}}", "repository": "{{_repo}}", "repository_id": 7, "later": [1], "versions": [{{string.Join(", ", versions)}}] }""";

    internal static string Version(string version, string? tag = null, string? url = null, bool yanked = false) =>
        $$"""{ "version": "{{version}}", "download_url": "{{url ?? $"{_repo}/releases/download/{tag ?? version}/mod.zip"}}", "sha256": "ab12", "size": 42{{(yanked ? ", \"yanked\": true" : "")}} }""";

    private static ModUpdate? Read(string entry, string installed = "0.1.0", bool preview = false) =>
        ModIndex.Read(entry, _mod with { Version = installed }, Updater.ParseTag(installed, preview: true)!.Value, preview);
}
