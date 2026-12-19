using System.Formats.Tar;
using System.IO.Compression;

namespace TorpediaML.Tests;

public sealed class UpdaterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Test]
    [Arguments("0.2.0", true)]
    [Arguments("10.20.30", true)]
    [Arguments("v0.2.0", false)]
    [Arguments("0.2", false)]
    [Arguments("0.2.0.1", false)]
    [Arguments(" 0.2.0", false)]
    [Arguments("0.2.0\n", false)]
    [Arguments("0.2.0-beta", false)]
    [Arguments("0.2.0-preview.1", false)]
    [Arguments("\u0660.\u0662.\u0660", false)]
    [Arguments("0.2.99999999999", false)]
    public async Task ParseTag_accepts_only_major_minor_patch(string tag, bool valid)
    {
        await Assert.That(Updater.ParseTag(tag) is not null).IsEqualTo(valid);
    }

    [Test]
    [Arguments("0.2.0", "0.2.0")]
    [Arguments("0.2.0-preview.1", "0.2.0-preview.1")]
    [Arguments("0.2.0-preview.12", "0.2.0-preview.12")]
    [Arguments("0.2.0-preview", null)]
    [Arguments("0.2.0-preview.", null)]
    [Arguments("0.2.0-preview.1.2", null)]
    [Arguments("0.2.0-Preview.1", null)]
    [Arguments("0.2.0-beta.1", null)]
    [Arguments("0.2.0-preview.99999999999", null)]
    public async Task ParseTag_with_previews_accepts_a_preview_tag(string tag, string? parsed)
    {
        await Assert.That(Updater.ParseTag(tag, preview: true)?.ToString()).IsEqualTo(parsed);
    }

    [Test]
    public async Task A_preview_comes_after_the_previous_release_and_before_its_own()
    {
        string[] tags = ["0.6.1-preview.1", "0.6.0", "0.5.0", "0.6.0-preview.10", "0.6.0-preview.2"];

        await Assert.That(tags.OrderBy(tag => Updater.ParseTag(tag, preview: true)))
            .IsEquivalentTo(["0.5.0", "0.6.0-preview.2", "0.6.0-preview.10", "0.6.0", "0.6.1-preview.1"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("0.2.0", null, true)]
    [Arguments("0.1.1", null, true)]
    [Arguments("0.1.0", null, false)]
    [Arguments("0.0.9", null, false)]
    [Arguments("0.2.0", "0.2.0", false)]
    [Arguments("0.2.1", "0.2.0", true)]
    [Arguments("v0.2.0", null, false)]
    [Arguments("0.2.0-preview.1", null, false)]
    public async Task Offers_with_previews_off_and_a_release_installed_a_newer_release_not_skipped(string tag, string? skipped, bool offered)
    {
        await Assert.That(Updater.Offers(tag, new ReleaseVersion(0, 1, 0, null), preview: false, skipped)).IsEqualTo(offered);
    }

    [Test]
    [Arguments("0.5.0", "0.6.0-preview.1", false, null, true)]
    [Arguments("0.5.0", "0.6.0-preview.1", false, "0.5.0", true)]
    [Arguments("0.6.0", "0.6.0-preview.1", false, null, true)]
    [Arguments("0.5.0", "0.6.0-preview.1", true, null, false)]
    [Arguments("0.6.0-preview.2", "0.6.0-preview.1", true, null, true)]
    [Arguments("0.6.0-preview.1", "0.6.0-preview.1", true, null, false)]
    [Arguments("0.6.0-preview.1", "0.5.0", true, null, true)]
    [Arguments("0.6.0-preview.1", "0.5.0", true, "0.6.0-preview.1", false)]
    [Arguments("0.6.0", "0.6.0-preview.2", true, null, true)]
    public async Task Offers_a_preview_only_with_previews_on_and_a_go_back_from_a_preview_with_them_off(
        string tag, string current, bool preview, string? skipped, bool offered)
    {
        await Assert.That(Updater.Offers(tag, Updater.ParseTag(current, preview: true)!.Value, preview, skipped)).IsEqualTo(offered);
    }

    [Test]
    public async Task HighestTag_reads_the_highest_version_from_a_releases_feed()
    {
        const string atom = """
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom" xml:lang="en-US">
              <id>tag:github.com,2008:https://github.com/TorpediaML/TorpediaML/releases</id>
              <link type="text/html" rel="alternate" href="https://github.com/TorpediaML/TorpediaML/releases"/>
              <title>Release notes from TorpediaML</title>
              <entry>
                <id>tag:github.com,2008:Repository/1/nightly</id>
                <link rel="alternate" type="text/html" href="https://github.com/TorpediaML/TorpediaML/releases/tag/nightly"/>
              </entry>
              <entry>
                <id>tag:github.com,2008:Repository/1/0.6.0-preview.1</id>
                <link rel="alternate" type="text/html" href="https://github.com/TorpediaML/TorpediaML/releases/tag/0.6.0-preview.1"/>
              </entry>
              <entry>
                <id>tag:github.com,2008:Repository/1/0.6.0-preview.2</id>
                <link rel="alternate" type="text/html" href="https://github.com/TorpediaML/TorpediaML/releases/tag/0.6.0-preview.2"/>
              </entry>
              <entry>
                <id>tag:github.com,2008:Repository/1/0.5.0</id>
                <link rel="alternate" type="text/html" href="https://github.com/TorpediaML/TorpediaML/releases/tag/0.5.0"/>
              </entry>
              <entry>
                <id>tag:github.com,2008:Repository/1/broken</id>
              </entry>
            </feed>
            """;

        await Assert.That(Updater.HighestTag(atom)).IsEqualTo("0.6.0-preview.2");
    }

    [Test]
    public async Task HighestTag_returns_null_for_a_feed_without_releases()
    {
        await Assert.That(Updater.HighestTag("""<feed xmlns="http://www.w3.org/2005/Atom"><title>Release notes</title></feed>""")).IsNull();
    }

    [Test]
    public async Task ReadApiReply_reads_tag_and_notes()
    {
        const string json = """
            {"url":"https://api.github.com/repos/TorpediaML/TorpediaML/releases/1","tag_name":"0.2.0","name":"TorpediaML 0.2.0",
             "body":"## What's Changed\r\n* Add the update popup\r\n","assets":[]}
            """;

        Release? release = Updater.ReadApiReply(json);

        await Assert.That(release).IsEqualTo(new Release("0.2.0", "What's Changed\n• Add the update popup"));
    }

    [Test]
    [Arguments("""{"tag_name":"0.2.0","body":null}""")]
    [Arguments("""{"tag_name":"0.2.0","body":"  "}""")]
    [Arguments("""{"tag_name":"0.2.0","body":"<!-- generated -->\r\n"}""")]
    [Arguments("""{"tag_name":"0.2.0"}""")]
    public async Task ReadApiReply_gives_no_notes_when_the_body_is_empty(string json)
    {
        await Assert.That(Updater.ReadApiReply(json)).IsEqualTo(new Release("0.2.0", null));
    }

    [Test]
    public async Task TidyNotes_shows_generated_notes_as_a_plain_list()
    {
        const string body = """
            <!-- Release notes generated using configuration in .github/release.yml at main -->

            ## What's Changed
            * Change the Releases link to the TorpediaML organisation by @NitroEvil in https://github.com/TorpediaML/TorpediaML/pull/1

            ## New Contributors
            * @someone made their first contribution in https://github.com/TorpediaML/TorpediaML/pull/2

            **Full Changelog**: https://github.com/TorpediaML/TorpediaML/compare/0.1.0...0.2.0
            """;
        const string expected = """
            What's Changed
            • Change the Releases link to the TorpediaML organisation

            New Contributors
            • @someone made their first contribution

            Full changelog: github.com/TorpediaML/TorpediaML/releases
            """;

        await Assert.That(Updater.TidyNotes(body)).IsEqualTo(expected.ReplaceLineEndings("\n"));
    }

    [Test]
    [Arguments("**Full Changelog**: https://github.com/NitroEvil/TorpediaML/commits/0.1.0", "Full changelog: github.com/TorpediaML/TorpediaML/releases")]
    [Arguments("Mods using snake_case_names load.\nThe limit is 2 * 3, or 2*3*4.", "Mods using snake_case_names load.\nThe limit is 2 * 3, or 2*3*4.")]
    [Arguments("Fixed in https://github.com/TorpediaML/TorpediaML/pull/3", "Fixed in https://github.com/TorpediaML/TorpediaML/pull/3")]
    [Arguments("- One\n  * Two", "• One\n  • Two")]
    [Arguments("**Bold**, *italic*, _italic_ and `__code__`", "Bold, italic, italic and __code__")]
    [Arguments("**Run `TorpediaML.exe`** first", "Run TorpediaML.exe first")]
    [Arguments("See [the guide](https://example.com/guide).", "See the guide.")]
    [Arguments("One\n\n \n\nTwo\n", "One\n\nTwo")]
    public async Task TidyNotes_drops_markdown_and_keeps_ordinary_text(string body, string expected)
    {
        await Assert.That(Updater.TidyNotes(body)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("""{"message":"API rate limit exceeded"}""")]
    [Arguments("""[]""")]
    public async Task ReadApiReply_returns_null_without_a_tag(string json)
    {
        await Assert.That(Updater.ReadApiReply(json)).IsNull();
    }

    [Test]
    [Arguments("https://github.com/TorpediaML/TorpediaML/releases/tag/0.2.0", "0.2.0")]
    [Arguments("https://github.com/TorpediaML/TorpediaML/releases", null)]
    [Arguments(null, null)]
    public async Task TagFromLocation_reads_the_tag_from_the_redirect(string? location, string? tag)
    {
        await Assert.That(Updater.TagFromLocation(location is null ? null : new Uri(location))).IsEqualTo(tag);
    }

    [Test]
    public async Task WaitForLaunchChecks_keeps_checks_that_end_in_time_and_gives_up_on_one_that_outlasts_the_cap()
    {
        await Assert.That(await Updater.WaitForLaunchChecks(TimeSpan.FromSeconds(5), Task.Delay(10), null)).IsFalse();
        await Assert.That(await Updater.WaitForLaunchChecks(TimeSpan.FromMilliseconds(50), Task.CompletedTask, Task.Delay(Timeout.Infinite))).IsTrue();
    }

    [Test]
    public async Task ExtractRelease_extracts_only_the_launcher_and_the_TorpediaML_folder()
    {
        string stage = Path.Combine(_folder, "update");
        using ZipArchive zip = Zip(
            "TorpediaML/", "TorpediaML/TorpediaML.exe", "TorpediaML/TorpediaML/TorpediaML.Loader.dll", "TorpediaML\\TorpediaML\\0Harmony.dll",
            "TorpediaML/TorpediaML/", "TorpediaML/README.md", "TorpediaML.exe", "README.md", "Torpedia.exe");

        Updater.ExtractRelease(zip, stage);

        await Assert.That(Directory.GetFiles(stage, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(stage, file)).Order()).IsEquivalentTo(["TorpediaML.exe", Path.Combine("TorpediaML", "0Harmony.dll"), Path.Combine("TorpediaML", "TorpediaML.Loader.dll")], CollectionOrdering.Matching);
        await Assert.That(File.ReadAllText(Path.Combine(stage, "TorpediaML.exe"))).IsEqualTo("TorpediaML/TorpediaML.exe");
    }

    [Test]
    public async Task ExtractRelease_rejects_an_entry_outside_the_stage()
    {
        using ZipArchive zip = Zip("TorpediaML/TorpediaML.exe", "TorpediaML/TorpediaML/TorpediaML.Loader.dll", "TorpediaML/TorpediaML/../../evil.dll");

        Assert.Throws<InvalidDataException>(() => Updater.ExtractRelease(zip, Path.Combine(_folder, "update")));
        await Assert.That(File.Exists(Path.Combine(_folder, "evil.dll"))).IsFalse();
    }

    [Test]
    public void ExtractRelease_rejects_a_zip_without_the_loader()
    {
        using ZipArchive zip = Zip("TorpediaML/TorpediaML.exe", "TorpediaML/TorpediaML/0Harmony.dll");

        Assert.Throws<InvalidDataException>(() => Updater.ExtractRelease(zip, Path.Combine(_folder, "update")));
    }

    [Test]
    public void ExtractRelease_rejects_a_zip_without_the_top_level_folder()
    {
        using ZipArchive zip = Zip("TorpediaML.exe", "TorpediaML/TorpediaML.Loader.dll");

        Assert.Throws<InvalidDataException>(() => Updater.ExtractRelease(zip, Path.Combine(_folder, "update")));
    }

    [Test]
    public async Task ExtractLinuxRelease_extracts_the_script_and_the_TorpediaML_folder_with_permissions()
    {
        string stage = Path.Combine(_folder, "update");
        MemoryStream gzip = new();
        using (GZipStream compress = new(gzip, CompressionMode.Compress, leaveOpen: true))
        using (TarWriter writer = new(compress))
        {
            writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "./TorpediaML/"));
            writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "./TorpediaML/TorpediaML/"));
            foreach (string name in new[] { "./TorpediaML/TorpediaML.sh", "./TorpediaML/TorpediaML/TorpediaML.Loader.dll", "./torpedia" })
            {
                writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name)
                {
                    DataStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(name)),
                    Mode = (UnixFileMode)0b111_101_101,
                });
            }
        }
        gzip.Position = 0;

        Updater.ExtractLinuxRelease(gzip, stage);

        await Assert.That(Directory.GetFiles(stage, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(stage, file)).Order()).IsEquivalentTo(["TorpediaML.sh", Path.Combine("TorpediaML", "TorpediaML.Loader.dll")], CollectionOrdering.Matching);
        if (!OperatingSystem.IsWindows())
        {
            await Assert.That(File.GetUnixFileMode(Path.Combine(stage, "TorpediaML.sh")).HasFlag(UnixFileMode.UserExecute)).IsTrue();
        }
    }

    /// <summary>
    /// A zip whose entries hold their own names. A name ending in a slash is a folder entry.
    /// </summary>
    private static ZipArchive Zip(params string[] names)
    {
        MemoryStream stream = new();
        using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string name in names)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name);
                if (!name.EndsWith('/'))
                {
                    using StreamWriter writer = new(entry.Open());
                    writer.Write(name);
                }
            }
        }
        stream.Position = 0;
        return new ZipArchive(stream, ZipArchiveMode.Read);
    }
}