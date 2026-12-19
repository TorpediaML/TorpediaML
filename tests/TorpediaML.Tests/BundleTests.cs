using TorpediaML.Launcher;

namespace TorpediaML.Tests;

public sealed class BundleTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Test]
    public async Task ExtractAssemblies_copies_only_assemblies()
    {
        string exe = WriteBundle(compressedSize: 0);

        int copied = Bundle.ExtractAssemblies(exe, Path.Combine(_folder, "refs"));

        await Assert.That(copied).IsEqualTo(1);
        await Assert.That(File.ReadAllBytes(Path.Combine(_folder, "refs", "sub", "Game.dll"))).IsEquivalentTo("hello"u8.ToArray(), CollectionOrdering.Matching);
        await Assert.That(File.Exists(Path.Combine(_folder, "refs", "Game.deps.json"))).IsFalse();
    }

    [Test]
    public void ExtractAssemblies_rejects_a_compressed_assembly()
    {
        string exe = WriteBundle(compressedSize: 3);

        Assert.Throws<InvalidDataException>(() => Bundle.ExtractAssemblies(exe, Path.Combine(_folder, "refs")));
    }

    [Test]
    public void ExtractAssemblies_rejects_a_file_without_a_bundle()
    {
        string exe = Path.Combine(_folder, "plain.exe");
        File.WriteAllBytes(exe, new byte[64]);

        Assert.Throws<InvalidDataException>(() => Bundle.ExtractAssemblies(exe, Path.Combine(_folder, "refs")));
    }

    [Test]
    public async Task AssemblyNames_lists_each_assembly_once()
    {
        string exe = WriteBundle(compressedSize: 0, withSatellites: true);

        await Assert.That(Bundle.AssemblyNames(exe)).IsEquivalentTo(["Game", "Game.resources"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AssemblyNames_lists_a_compressed_assembly()
    {
        string exe = WriteBundle(compressedSize: 3);

        await Assert.That(Bundle.AssemblyNames(exe)).IsEquivalentTo(["Game"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// Writes a file laid out like Torpedia.exe: a layout 6 bundle. It holds one assembly, whose content is "hello",
    /// and one deps.json, whose content is "{}". With <paramref name="withSatellites"/> it also holds two satellite
    /// assemblies that share one simple name.
    /// </summary>
    private string WriteBundle(long compressedSize, bool withSatellites = false)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        writer.Write(0L);
        writer.Write(Bundle.Signature);
        long assemblyAt = stream.Position;
        writer.Write("hello"u8);
        long depsAt = stream.Position;
        writer.Write("{}"u8);

        long headerAt = stream.Position;
        writer.Write(6u);
        writer.Write(0u);
        writer.Write(withSatellites ? 4 : 2);
        writer.Write("bundle-id");
        writer.Write(depsAt);
        writer.Write(2L);
        writer.Write(0L);
        writer.Write(0L);
        writer.Write(0UL);
        WriteEntry(writer, assemblyAt, 5, compressedSize, 1, "sub/Game.dll");
        WriteEntry(writer, depsAt, 2, 0, 3, "Game.deps.json");
        if (withSatellites)
        {
            WriteEntry(writer, assemblyAt, 5, 0, 1, "de/Game.resources.dll");
            WriteEntry(writer, assemblyAt, 5, 0, 1, "fr/Game.resources.dll");
        }

        stream.Position = 0;
        writer.Write(headerAt);
        string exe = Path.Combine(_folder, "Game.exe");
        File.WriteAllBytes(exe, stream.ToArray());
        return exe;
    }

    private static void WriteEntry(BinaryWriter writer, long offset, long size, long compressedSize, byte type, string path)
    {
        writer.Write(offset);
        writer.Write(size);
        writer.Write(compressedSize);
        writer.Write(type);
        writer.Write(path);
    }
}