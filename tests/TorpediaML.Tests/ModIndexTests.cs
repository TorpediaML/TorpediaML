namespace TorpediaML.Tests;

public sealed class ModIndexTests
{
    private const string _repo = "https://github.com/owner/repo";

    private static readonly UpdatableMod _mod = new("botany", "0.1.0", null);

    [Test]
    public async Task ReadAll_returns_each_entry_by_its_id_as_its_own_json()
    {
        string botany = Entry("botany", Version("0.2.0"));
        string newer = """{ "spec_version": 2, "id": "fisheries", "versions": {} }""";
        string all = $$"""{ "later": 1, "mods": [{{botany}}, {{newer}}, { "id": "../evil" }, { "id": 5 }, { "name": "none" }, 7, {{Entry("botany", Version("9.0.0"))}}] }""";

        Dictionary<string, string> entries = ModIndex.ReadAll(all);

        await Assert.That(entries.Keys).IsEquivalentTo(["botany", "fisheries"]);
        await Assert.That(Read(entries["botany"])?.Latest).IsEqualTo("0.2.0");
        // An entry in a format this does not read is kept, so that its mod is told to update TorpediaML.
        await Assert.That(() => ModIndex.ReadEntry(entries["fisheries"], "fisheries")).Throws<InvalidDataException>().WithMessageContaining("update TorpediaML");
        await Assert.That(ModIndex.ReadAll("""{ "mods": [] }""")).IsEmpty();
    }

    [Test]
    [Arguments("not json")]
    [Arguments("[]")]
    [Arguments("{}")]
    [Arguments("""{ "mods": {} }""")]
    public async Task ReadAll_refuses_a_file_that_is_not_a_list_of_entries(string json)
    {
        await Assert.That(() => ModIndex.ReadAll(json)).Throws<InvalidDataException>().WithMessageContaining("cannot be read");
    }

    [Test]
    public async Task Lookup_asks_for_the_index_once_and_only_when_it_is_used()
    {
        int fetched = 0;
        Func<string, Task<string?>> lookup = ModIndex.Lookup(() =>
        {
            fetched++;
            return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["botany"] = "entry" });
        });

        await Assert.That(fetched).IsEqualTo(0);
        await Assert.That(await lookup("botany")).IsEqualTo("entry");
        await Assert.That(await lookup("absent")).IsNull();
        await Assert.That(fetched).IsEqualTo(1);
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

    [Test]
    public async Task Read_gives_a_reason_for_an_entry_it_cannot_read()
    {
        await Assert.That(() => Read("""{ "spec_version": 1, "id": "botany", "versions": 5 }"""))
            .Throws<InvalidDataException>().WithMessageContaining("cannot be read");
        await Assert.That(() => Read("""{ "id": "botany" }""")).Throws<InvalidDataException>().WithMessageContaining("cannot be read");
        await Assert.That(() => Read("not json")).Throws<InvalidDataException>().WithMessageContaining("cannot be read");
    }

    [Test]
    public async Task Read_offers_the_highest_version_that_fits()
    {
        string entry = Entry("botany", Version("0.2.0"), Version("0.3.0"), Version("0.4.0"));

        ModUpdate? update = ModIndex.Read(entry, _mod, Updater.ParseTag("0.1.0")!.Value, preview: false, version => version != "0.4.0");

        await Assert.That(update?.Latest).IsEqualTo("0.3.0");
    }

    [Test]
    [Arguments("soil", "soil", null, null)]
    [Arguments("sun-light >= 0.1.0", "sun-light", "0.1.0", null)]
    [Arguments("soil < 1.0.0", "soil", null, "1.0.0")]
    [Arguments("soil >= 0.1.0 < 0.2.0", "soil", "0.1.0", "0.2.0")]
    public async Task ListedRequirement_reads_the_four_forms_the_index_writes(string text, string id, string? lower, string? upper)
    {
        await Assert.That(ListedRequirement.Read(text))
            .IsEqualTo(new ListedRequirement(id, lower is null ? null : new Version(lower), upper is null ? null : new Version(upper)));
        await Assert.That(ListedRequirement.Read(text)!.ToString()).IsEqualTo(text);
    }

    // The cases the index checker refuses, with the spellings it refuses as not written its way.
    [Test]
    [Arguments("soil>=0.1.0<0.2.0")]
    [Arguments(" soil")]
    [Arguments("soil ")]
    [Arguments("soil  >= 0.1.0")]
    [Arguments("soil >= 0.1.0\n")]
    [Arguments("soil\n>= 0.1.0")]
    [Arguments("soil = 0.1.0")]
    [Arguments("soil > 0.1.0")]
    [Arguments("soil <= 0.1.0")]
    [Arguments("soil < 0.2.0 >= 0.1.0")]
    [Arguments("soil >= 0.1")]
    [Arguments("soil >= 0.1.0-preview.1")]
    [Arguments("soil >= 0.01.0")]
    [Arguments("Soil")]
    [Arguments("")]
    [Arguments(null)]
    public async Task ListedRequirement_reads_nothing_else(string? text)
    {
        await Assert.That(ListedRequirement.Read(text)).IsNull();
    }

    [Test]
    [Arguments("soil", "9.9.9", true)]
    [Arguments("soil >= 0.1.0 < 0.2.0", "0.1.0", true)]
    [Arguments("soil >= 0.1.0 < 0.2.0", "0.0.9", false)]
    [Arguments("soil >= 0.1.0 < 0.2.0", "0.2.0", false)]
    [Arguments("soil >= 0.1.0 < 0.2.0", "0.1.10", true)]
    [Arguments("soil < 0.2.0", "0.2.0-preview.1", false)]
    [Arguments("soil >= 0.2.0", "0.2.0-preview.1", true)]
    [Arguments("soil >= 0.2.0", "latest", false)]
    public async Task ListedRequirement_accepts_a_version_in_the_range_and_a_preview_as_its_release(string text, string version, bool accepted)
    {
        await Assert.That(ListedRequirement.Read(text)!.Accepts(version)).IsEqualTo(accepted);
    }

    [Test]
    [Arguments("botany", true)]
    [Arguments("../botany", false)]
    [Arguments("b/otany", false)]
    [Arguments("Botany", false)]
    [Arguments("bo", false)]
    public async Task IsId_accepts_only_the_form_of_a_mod_id(string id, bool accepted)
    {
        await Assert.That(ModIndex.IsId(id)).IsEqualTo(accepted);
    }

    /// <summary>
    /// An index entry with a field TorpediaML does not know, listing <paramref name="versions"/> from <see cref="Version"/>.
    /// </summary>
    internal static string Entry(string id, params string[] versions) =>
        $$"""{ "spec_version": 1, "id": "{{id}}", "repository": "{{_repo}}", "repository_id": 7, "later": [1], "versions": [{{string.Join(", ", versions)}}] }""";

    /// <summary>
    /// A version of an index entry with a field TorpediaML does not know, requiring <paramref name="requires"/> when given.
    /// </summary>
    internal static string Version(string version, string? tag = null, string? url = null, bool yanked = false, string[]? requires = null) =>
        $$"""{ "version": "{{version}}", "download_url": "{{url ?? $"{_repo}/releases/download/{tag ?? version}/mod.zip"}}", "sha256": "ab12", "size": 42, "later": { "x": 1 }{{(yanked ? ", \"yanked\": true" : "")}}{{(requires is null ? "" : $", \"requires\": [{string.Join(", ", requires.Select(text => $"\"{text}\""))}]")}} }""";

    private static ModUpdate? Read(string entry, string installed = "0.1.0", bool preview = false) =>
        ModIndex.Read(entry, _mod with { Version = installed }, Updater.ParseTag(installed, preview: true)!.Value, preview);
}
