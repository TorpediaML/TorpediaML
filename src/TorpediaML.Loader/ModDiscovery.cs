namespace TorpediaML;

/// <summary>
/// An enabled mod whose folder carries code.
/// </summary>
internal sealed record CodeMod(string Id, string Directory, string[] Dlls);

internal static class ModDiscovery
{
    /// <summary>
    /// Returns, in manifest order, every enabled mod whose folder has DLLs in <c>Code</c>. The mod with id core is the
    /// game's own content and is never loaded as code.
    /// </summary>
    /// <param name="manifest">The reconciled manifest entries.</param>
    /// <param name="folders">Mod folder by mod id.</param>
    public static List<CodeMod> Find(IEnumerable<(string Id, bool Enabled)> manifest, IReadOnlyDictionary<string, string> folders)
    {
        List<CodeMod> mods = [];
        foreach ((string id, bool enabled) in manifest)
        {
            if (!enabled || string.Equals(id, "core", StringComparison.OrdinalIgnoreCase) || !folders.TryGetValue(id, out string? folder))
            {
                continue;
            }
            string code = Path.Combine(folder, "Code");
            if (!Directory.Exists(code))
            {
                continue;
            }
            string[] dlls = Directory.GetFiles(code, "*.dll");
            Array.Sort(dlls, StringComparer.OrdinalIgnoreCase);
            if (dlls.Length > 0)
            {
                mods.Add(new CodeMod(id, folder, dlls));
            }
        }
        return mods;
    }
}
