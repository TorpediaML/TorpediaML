using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace TorpediaML;

/// <summary>
/// Hands the game's JIT to Harmony on Linux. Harmony follows recompiled methods through the runtime's libclrjit.so, but
/// the Linux game links the JIT statically and exports nothing. The JIT object is found in the mapped executable (JIT-EE
/// version GUID, getVersionIdentifier, vtable, object) and passed to libclrjit.so in the TorpediaML folder, a stand-in
/// that only exports getJit.
/// </summary>
internal static unsafe partial class JitLocator
{
    // The JIT-EE version GUID of each .NET major version, from src/coreclr/inc/jiteeversionguid.h.
    private static readonly Dictionary<int, string> _jitEeGuids = new()
    {
        [10] = "56BC8C7A199E214380B9A0D2C578C945",
    };

    private readonly record struct Region(long Lo, long Hi, string Perms)
    {
        public bool Readable => Perms[0] == 'r';

        public bool Writable => Perms[1] == 'w';

        public bool Executable => Perms[2] == 'x';

        public ReadOnlySpan<byte> Bytes => new((void*)Lo, (int)(Hi - Lo));
    }

    [GeneratedRegex(@"^([0-9a-f]+)-([0-9a-f]+) (\S{4}) \S+ \S+ \S+\s+(.*)$")]
    private static partial Regex MapsLine();

    /// <summary>
    /// Must run before the first Harmony patch.
    /// </summary>
    public static void Install(string shimPath)
    {
        if (!_jitEeGuids.TryGetValue(Environment.Version.Major, out string? guidHex))
        {
            throw new PlatformNotSupportedException($"No JIT-EE GUID is known for .NET {Environment.Version.Major}.");
        }
        byte[] guid = Convert.FromHexString(guidHex);
        long jit = Find(ExeRegions(), guid);
        byte* actual = stackalloc byte[16];
        ((delegate* unmanaged<void*, byte*, void>)(*(void***)jit)[2])((void*)jit, actual);
        if (!new ReadOnlySpan<byte>(actual, 16).SequenceEqual(guid))
        {
            throw new InvalidOperationException("The JIT object candidate reports a different version GUID.");
        }
        nint shim = NativeLibrary.Load(shimPath);
        ((delegate* unmanaged<void*, void>)NativeLibrary.GetExport(shim, "torpediaml_set_jit"))((void*)jit);
    }

    private static List<Region> ExeRegions()
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("The game's path is unknown.");
        List<Region> regions = [];
        foreach (string line in File.ReadAllLines("/proc/self/maps"))
        {
            Match match = MapsLine().Match(line);
            if (match.Success && match.Groups[4].Value == exe)
            {
                regions.Add(new Region(Convert.ToInt64(match.Groups[1].Value, 16), Convert.ToInt64(match.Groups[2].Value, 16), match.Groups[3].Value));
            }
        }
        if (regions.Count == 0)
        {
            throw new InvalidOperationException($"{exe} is not mapped.");
        }
        return regions;
    }

    private static long Find(List<Region> regions, byte[] guid)
    {
        HashSet<long> guids = [];
        foreach (Region region in regions.Where(r => r.Readable))
        {
            foreach (int i in AllIndexes(region.Bytes, guid))
            {
                guids.Add(region.Lo + i);
            }
        }

        // getVersionIdentifier copies the GUID: movups xmm0, [rip+disp32]; movups [rsi], xmm0
        ReadOnlySpan<byte> load = [0x0f, 0x10, 0x05];
        List<long> functions = [];
        foreach (Region region in regions.Where(r => r.Readable && r.Executable))
        {
            ReadOnlySpan<byte> code = region.Bytes;
            foreach (int i in AllIndexes(code, load))
            {
                if (i + 10 > code.Length || code[i + 7] != 0x0f || code[i + 8] != 0x11 || code[i + 9] != 0x06)
                {
                    continue;
                }
                long site = region.Lo + i;
                if (!guids.Contains(site + 7 + *(int*)(site + 3)))
                {
                    continue;
                }
                functions.Add(site);
                // push rbp; mov rbp, rsp
                if (i >= 4 && code.Slice(i - 4, 4).SequenceEqual((ReadOnlySpan<byte>)[0x55, 0x48, 0x89, 0xe5]))
                {
                    functions.Add(site - 4);
                }
            }
        }
        if (functions.Count == 0)
        {
            throw new InvalidOperationException("getVersionIdentifier of the JIT was not found.");
        }

        // getVersionIdentifier is vtable slot 2, and the JIT singleton is the only object pointing to that vtable.
        foreach (long function in functions)
        {
            foreach (Region region in regions.Where(r => r.Readable && !r.Executable))
            {
                foreach (long slot in AlignedQwords(region, function))
                {
                    long vtable = slot - 2 * sizeof(long);
                    if (vtable < region.Lo || !InExecutable(regions, *(long*)vtable) || !InExecutable(regions, *(long*)(vtable + 8)))
                    {
                        continue;
                    }
                    foreach (Region data in regions.Where(r => r.Writable))
                    {
                        foreach (long instance in AlignedQwords(data, vtable))
                        {
                            return instance;
                        }
                    }
                }
            }
        }
        throw new InvalidOperationException("The JIT vtable or object was not found.");
    }

    private static bool InExecutable(List<Region> regions, long address) =>
        regions.Any(r => r.Executable && address >= r.Lo && address < r.Hi);

    private static List<int> AllIndexes(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle)
    {
        List<int> found = [];
        for (int start = 0; ;)
        {
            int i = haystack[start..].IndexOf(needle);
            if (i < 0)
            {
                return found;
            }
            found.Add(start + i);
            start += i + 1;
        }
    }

    private static List<long> AlignedQwords(Region region, long value)
    {
        List<long> found = [];
        ReadOnlySpan<long> words = MemoryMarshal.Cast<byte, long>(region.Bytes);
        for (int start = 0; ;)
        {
            int i = words[start..].IndexOf(value);
            if (i < 0)
            {
                return found;
            }
            found.Add(region.Lo + sizeof(long) * (long)(start + i));
            start += i + 1;
        }
    }
}
