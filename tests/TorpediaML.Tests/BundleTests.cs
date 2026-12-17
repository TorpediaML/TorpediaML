using TorpediaML.Launcher;

namespace TorpediaML.Tests;

public sealed class BundleTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void ExtractAssemblies_copies_only_assemblies()
    {
        string exe = WriteBundle(compressedSize: 0);

        int copied = Bundle.ExtractAssemblies(exe, Path.Combine(_folder, "refs"));

        Assert.Equal(1, copied);
        Assert.Equal("hello"u8.ToArray(), File.ReadAllBytes(Path.Combine(_folder, "refs", "sub", "Game.dll")));
        Assert.False(File.Exists(Path.Combine(_folder, "refs", "Game.deps.json")));
    }

    [Fact]
    public void ExtractAssemblies_rejects_a_compressed_assembly()
    {
        string exe = WriteBundle(compressedSize: 3);

        Assert.Throws<InvalidDataException>(() => Bundle.ExtractAssemblies(exe, Path.Combine(_folder, "refs")));
    }

    [Fact]
    public void ExtractAssemblies_rejects_a_file_without_a_bundle()
    {
        string exe = Path.Combine(_folder, "plain.exe");
        File.WriteAllBytes(exe, new byte[64]);

        Assert.Throws<InvalidDataException>(() => Bundle.ExtractAssemblies(exe, Path.Combine(_folder, "refs")));
    }

    /// <summary>
    /// Writes a file laid out like Torpedia.exe: a layout 6 bundle. It holds one assembly, whose content is "hello",
    /// and one deps.json, whose content is "{}".
    /// </summary>
    private string WriteBundle(long compressedSize)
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
        writer.Write(2);
        writer.Write("bundle-id");
        writer.Write(depsAt);
        writer.Write(2L);
        writer.Write(0L);
        writer.Write(0L);
        writer.Write(0UL);
        WriteEntry(writer, assemblyAt, 5, compressedSize, 1, "sub/Game.dll");
        WriteEntry(writer, depsAt, 2, 0, 3, "Game.deps.json");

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
