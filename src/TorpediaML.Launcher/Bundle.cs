namespace TorpediaML.Launcher;

/// <summary>
/// Copies the game's managed assemblies out of Torpedia.exe, which holds them as a .NET single-file bundle, so that
/// mods can compile against them.
/// </summary>
public static class Bundle
{
    private const byte _assemblyType = 1;

    /// <summary>
    /// The 32 bytes that mark the bundle in Torpedia.exe. The 8 bytes before them hold the position of the bundle header.
    /// </summary>
    internal static ReadOnlySpan<byte> Signature =>
    [
        0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38, 0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32,
        0x13, 0xf5, 0xb9, 0xe6, 0xef, 0xae, 0x33, 0x18, 0xee, 0x3b, 0x2d, 0xce, 0x24, 0xb3, 0x6a, 0xae,
    ];

    /// <summary>
    /// Copies every managed assembly in Torpedia.exe at <paramref name="exePath"/> into <paramref name="folder"/>, keeping
    /// each one's path inside the bundle.
    /// </summary>
    /// <returns>The number of assemblies copied.</returns>
    /// <exception cref="InvalidDataException">The file is not a bundle, has an unknown layout or holds a compressed assembly.</exception>
    public static int ExtractAssemblies(string exePath, string folder)
    {
        byte[] exe = File.ReadAllBytes(exePath);
        int signatureAt = exe.AsSpan().IndexOf(Signature);
        if (signatureAt < sizeof(long))
        {
            throw new InvalidDataException($"{exePath} is not a .NET single-file bundle.");
        }

        using BinaryReader reader = new(new MemoryStream(exe));
        reader.BaseStream.Position = BitConverter.ToInt64(exe, signatureAt - sizeof(long));
        uint major = reader.ReadUInt32();
        uint minor = reader.ReadUInt32();
        if (major is not (1 or 2 or 6))
        {
            throw new InvalidDataException($"{exePath} has bundle layout {major}.{minor}, which TorpediaML cannot read.");
        }
        int fileCount = reader.ReadInt32();
        reader.ReadString();
        if (major >= 2)
        {
            // Skips five header fields that are not needed to list the files: the offset and size of deps.json, the
            // offset and size of runtimeconfig.json, and the flags.
            reader.BaseStream.Position += 5 * sizeof(long);
        }

        List<(long Offset, long Size, string Path)> assemblies = [];
        for (int i = 0; i < fileCount; i++)
        {
            long offset = reader.ReadInt64();
            long size = reader.ReadInt64();
            long compressedSize = major >= 6 ? reader.ReadInt64() : 0;
            byte type = reader.ReadByte();
            string path = reader.ReadString();
            if (type != _assemblyType)
            {
                continue;
            }
            if (compressedSize != 0)
            {
                throw new InvalidDataException($"{path} is compressed in {exePath}, which TorpediaML cannot read.");
            }
            assemblies.Add((offset, size, path));
        }

        foreach ((long offset, long size, string path) in assemblies)
        {
            string target = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target) ?? folder);
            File.WriteAllBytes(target, exe.AsSpan(checked((int)offset), checked((int)size)));
        }
        return assemblies.Count;
    }
}
