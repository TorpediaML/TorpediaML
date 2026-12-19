using System.Formats.Tar;
using System.IO.Compression;

namespace TorpediaML.Tests;

public sealed class UpdaterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("0.2.0", true)]
    [InlineData("10.20.30", true)]
    [InlineData("v0.2.0", false)]
    [InlineData("0.2", false)]
    [InlineData("0.2.0.1", false)]
    [InlineData(" 0.2.0", false)]
    [InlineData("0.2.0\n", false)]
    [InlineData("0.2.0-beta", false)]
    [InlineData("\u0660.\u0662.\u0660", false)]
    [InlineData("0.2.99999999999", false)]
    public void ParseTag_accepts_only_major_minor_patch(string tag, bool valid)
    {
        Assert.Equal(valid, Updater.ParseTag(tag) is not null);
    }

    [Theory]
    [InlineData("0.2.0", null, true)]
    [InlineData("0.1.1", null, true)]
    [InlineData("0.1.0", null, false)]
    [InlineData("0.0.9", null, false)]
    [InlineData("0.2.0", "0.2.0", false)]
    [InlineData("0.2.1", "0.2.0", true)]
    [InlineData("v0.2.0", null, false)]
    public void IsNewer_compares_three_parts_and_honours_the_skipped_version(string tag, string? skipped, bool newer)
    {
        // An assembly version has four parts; the fourth must not make 0.1.0 look older than 0.1.0.0.
        Assert.Equal(newer, Updater.IsNewer(tag, new Version(0, 1, 0, 0), skipped));
    }

    [Fact]
    public void ReadApiReply_reads_tag_and_notes()
    {
        const string json = """
            {"url":"https://api.github.com/repos/TorpediaML/TorpediaML/releases/1","tag_name":"0.2.0","name":"TorpediaML 0.2.0",
             "body":"## What's Changed\r\n* Add the update popup\r\n","assets":[]}
            """;

        Release? release = Updater.ReadApiReply(json);

        Assert.Equal(new Release("0.2.0", "What's Changed\n• Add the update popup"), release);
    }

    [Theory]
    [InlineData("""{"tag_name":"0.2.0","body":null}""")]
    [InlineData("""{"tag_name":"0.2.0","body":"  "}""")]
    [InlineData("""{"tag_name":"0.2.0","body":"<!-- generated -->\r\n"}""")]
    [InlineData("""{"tag_name":"0.2.0"}""")]
    public void ReadApiReply_gives_no_notes_when_the_body_is_empty(string json)
    {
        Assert.Equal(new Release("0.2.0", null), Updater.ReadApiReply(json));
    }

    [Fact]
    public void TidyNotes_shows_generated_notes_as_a_plain_list()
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

        Assert.Equal(expected.ReplaceLineEndings("\n"), Updater.TidyNotes(body));
    }

    [Theory]
    [InlineData("**Full Changelog**: https://github.com/NitroEvil/TorpediaML/commits/0.1.0", "Full changelog: github.com/TorpediaML/TorpediaML/releases")]
    [InlineData("Mods using snake_case_names load.\nThe limit is 2 * 3, or 2*3*4.", "Mods using snake_case_names load.\nThe limit is 2 * 3, or 2*3*4.")]
    [InlineData("Fixed in https://github.com/TorpediaML/TorpediaML/pull/3", "Fixed in https://github.com/TorpediaML/TorpediaML/pull/3")]
    [InlineData("- One\n  * Two", "• One\n  • Two")]
    [InlineData("**Bold**, *italic*, _italic_ and `__code__`", "Bold, italic, italic and __code__")]
    [InlineData("**Run `TorpediaML.exe`** first", "Run TorpediaML.exe first")]
    [InlineData("See [the guide](https://example.com/guide).", "See the guide.")]
    [InlineData("One\n\n \n\nTwo\n", "One\n\nTwo")]
    public void TidyNotes_drops_markdown_and_keeps_ordinary_text(string body, string expected)
    {
        Assert.Equal(expected, Updater.TidyNotes(body));
    }

    [Theory]
    [InlineData("""{"message":"API rate limit exceeded"}""")]
    [InlineData("""[]""")]
    public void ReadApiReply_returns_null_without_a_tag(string json)
    {
        Assert.Null(Updater.ReadApiReply(json));
    }

    [Theory]
    [InlineData("https://github.com/TorpediaML/TorpediaML/releases/tag/0.2.0", "0.2.0")]
    [InlineData("https://github.com/TorpediaML/TorpediaML/releases", null)]
    [InlineData(null, null)]
    public void TagFromLocation_reads_the_tag_from_the_redirect(string? location, string? tag)
    {
        Assert.Equal(tag, Updater.TagFromLocation(location is null ? null : new Uri(location)));
    }

    [Fact]
    public void ExtractRelease_extracts_only_the_launcher_and_the_TorpediaML_folder()
    {
        string stage = Path.Combine(_folder, "update");
        using ZipArchive zip = Zip(
            "TorpediaML/", "TorpediaML/TorpediaML.exe", "TorpediaML/TorpediaML/TorpediaML.Loader.dll", "TorpediaML\\TorpediaML\\0Harmony.dll",
            "TorpediaML/TorpediaML/", "TorpediaML/README.md", "TorpediaML.exe", "README.md", "Torpedia.exe");

        Updater.ExtractRelease(zip, stage);

        Assert.Equal(
            ["TorpediaML.exe", Path.Combine("TorpediaML", "0Harmony.dll"), Path.Combine("TorpediaML", "TorpediaML.Loader.dll")],
            Directory.GetFiles(stage, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(stage, file)).Order());
        Assert.Equal("TorpediaML/TorpediaML.exe", File.ReadAllText(Path.Combine(stage, "TorpediaML.exe")));
    }

    [Fact]
    public void ExtractRelease_rejects_an_entry_outside_the_stage()
    {
        using ZipArchive zip = Zip("TorpediaML/TorpediaML.exe", "TorpediaML/TorpediaML/TorpediaML.Loader.dll", "TorpediaML/TorpediaML/../../evil.dll");

        Assert.Throws<InvalidDataException>(() => Updater.ExtractRelease(zip, Path.Combine(_folder, "update")));
        Assert.False(File.Exists(Path.Combine(_folder, "evil.dll")));
    }

    [Fact]
    public void ExtractRelease_rejects_a_zip_without_the_loader()
    {
        using ZipArchive zip = Zip("TorpediaML/TorpediaML.exe", "TorpediaML/TorpediaML/0Harmony.dll");

        Assert.Throws<InvalidDataException>(() => Updater.ExtractRelease(zip, Path.Combine(_folder, "update")));
    }

    [Fact]
    public void ExtractRelease_rejects_a_zip_without_the_top_level_folder()
    {
        using ZipArchive zip = Zip("TorpediaML.exe", "TorpediaML/TorpediaML.Loader.dll");

        Assert.Throws<InvalidDataException>(() => Updater.ExtractRelease(zip, Path.Combine(_folder, "update")));
    }

    [Fact]
    public void ExtractLinuxRelease_extracts_the_script_and_the_TorpediaML_folder_with_permissions()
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

        Assert.Equal(
            ["TorpediaML.sh", Path.Combine("TorpediaML", "TorpediaML.Loader.dll")],
            Directory.GetFiles(stage, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(stage, file)).Order());
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(File.GetUnixFileMode(Path.Combine(stage, "TorpediaML.sh")).HasFlag(UnixFileMode.UserExecute));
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
