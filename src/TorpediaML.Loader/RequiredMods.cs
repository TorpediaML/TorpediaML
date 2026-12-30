namespace TorpediaML;

/// <summary>
/// Works out what puts right each mod that an enabled mod requires and that is not installed, is disabled, or is
/// installed at a version outside a range, following what each mod to download requires in turn as the mod index lists
/// it. One instance does one run.
/// </summary>
/// <param name="installed">Every mod in the Mods folder, by id.</param>
/// <param name="enabled">The id of every enabled mod.</param>
/// <param name="indexed">Returns the installed mod with that id when it takes its updates from the mod index, or null.</param>
/// <param name="indexEntry">Returns the index entry of a mod id, or null when the index does not list it.</param>
/// <param name="parse">Returns the game's version value of a MAJOR.MINOR.PATCH, or null.</param>
/// <param name="log">Is told of a mod whose lookup failed.</param>
/// <param name="preview">True when previews may be offered.</param>
internal sealed class RequiredMods(
    IReadOnlyDictionary<string, ModFacts> installed,
    IReadOnlySet<string> enabled,
    Func<string, UpdatableMod?> indexed,
    Func<string, Task<string?>> indexEntry,
    Func<string, object?> parse,
    Action<string> log,
    bool preview)
{
    // A chain that asks for more mods than this is ended, so that an index entry cannot keep a start looking up mods.
    private const int _maxMods = 32;

    // Every range named for a mod id, by the enabled mods and by the versions picked so far.
    private readonly Dictionary<string, List<Want>> _wants = new(StringComparer.Ordinal);

    private readonly Dictionary<string, Node> _nodes = new(StringComparer.Ordinal);

    // In the order first required, which is the order they are picked in.
    private readonly List<Node> _order = [];

    /// <summary>
    /// Returns a row for each mod found, in the order first required: an install, an update to a version that fits, a
    /// mod to enable, or one that says why there is none. A mod is picked when it is first reached, with the ranges
    /// known then. A mod whose lookup fails, such as when the index cannot be reached, is reported and left out, so that
    /// the next start asks again.
    /// </summary>
    public async Task<List<ModUpdate>> Find()
    {
        List<ModFacts> mods = [.. installed.Values.Where(mod => enabled.Contains(mod.Id))];
        foreach (ModFacts mod in mods)
        {
            foreach (ModRequirement required in mod.Requires)
            {
                Wants(required.Id).Add(Game(required));
            }
        }
        foreach (ModFacts mod in mods)
        {
            foreach (ModRequirement required in mod.Requires)
            {
                if (required.Id != "core" && !(Usable(required.Id) && Game(required).Accepts(installed[required.Id].Version)))
                {
                    Require(required.Id, mod.Id).Roots.Add(mod.Id);
                }
            }
        }
        for (int i = 0; i < _order.Count; i++)
        {
            await Pick(_order[i]);
        }
        // A mod is needed by every enabled mod that a mod requiring it is needed by.
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (Node node in _order)
            {
                foreach (string by in node.RequiredBy)
                {
                    if (_nodes.TryGetValue(by, out Node? requiring))
                    {
                        int before = node.Roots.Count;
                        node.Roots.UnionWith(requiring.Roots);
                        grew |= node.Roots.Count > before;
                    }
                }
            }
        }
        return [.. _order.Where(node => node.Row is not null).Select(node => node.Row! with { RequiredBy = [.. node.RequiredBy], Roots = [.. node.Roots] })];
    }

    private async Task Pick(Node node)
    {
        if (node.Row is not null)
        {
            return;
        }
        try
        {
            node.Row = await Choose(node);
        }
        catch (InvalidDataException e)
        {
            node.Row = Unavailable(node, $"It cannot be downloaded: {e.Message}.", installed.GetValueOrDefault(node.Id)?.Version);
        }
        catch (Exception e)
        {
            log($"{node.Id}: it is required by {string.Join(", ", node.RequiredBy)} and could not be looked up: {e.Message}");
        }
        node.Picked = true;
    }

    private async Task<ModUpdate> Choose(Node node)
    {
        string ranges = string.Join(" and ", Wants(node.Id).Select(want => want.Text).Distinct());
        installed.TryGetValue(node.Id, out ModFacts? there);
        if (there is not null && Fits(node.Id, there.Version))
        {
            List<(string Id, Want Want)> needs = [.. there.Requires.Select(required => (required.Id, Game(required)))];
            if (await Lacking(needs) is string lacking)
            {
                return Unavailable(node, $"It is installed and disabled, and it requires {lacking}, which cannot be met.", there.Version);
            }
            Take(node, there.Version, needs);
            return new ModUpdate(node.Id, there.Version, "", "", "", null) { Enable = true };
        }
        UpdatableMod? mod = there is null ? null : indexed(node.Id);
        if (there is not null && mod is null)
        {
            return Unavailable(node, $"{there.Version} is installed, which does not fit {ranges}, and it does not take its updates from the mod index.", there.Version);
        }
        if (await indexEntry(node.Id) is not string json)
        {
            return Unavailable(node, "It is not listed in the mod index.", mod?.Version);
        }
        ModIndex.Entry entry = ModIndex.ReadEntry(json, node.Id);
        string? unmet = null;
        foreach (ModIndex.Listed listed in ModIndex.Candidates(entry, preview))
        {
            if (!Fits(node.Id, listed.Version!) || ModIndex.Requirements(listed) is not List<ListedRequirement> requirements)
            {
                continue;
            }
            List<(string Id, Want Want)> needs = [.. requirements.Select(required => (required.Id, new Want(required.ToString(), required.Accepts)))];
            if (await Lacking(needs) is string lacking)
            {
                unmet ??= $" {listed.Version} requires {lacking}, which cannot be met.";
                continue;
            }
            ModUpdate row = ModIndex.Offer(entry, listed, node.Id, mod?.Version ?? "", mod?.Named) with { Enable = there is not null && !enabled.Contains(node.Id) };
            Take(node, listed.Version!, needs);
            return row;
        }
        return Unavailable(node, $"The mod index lists no version that fits {ranges}.{unmet}", mod?.Version);
    }

    // Returns the first of needs that neither an installed mod nor the index can meet, or null when all can be met.
    private async Task<string?> Lacking(List<(string Id, Want Want)> needs)
    {
        foreach ((string id, Want want) in needs)
        {
            if (!await CanMeet(id, want))
            {
                return want.Text;
            }
        }
        return null;
    }

    private async Task<bool> CanMeet(string id, Want want)
    {
        if (id == "core")
        {
            return true;
        }
        bool Fitting(string version) => want.Accepts(version) && Fits(id, version);
        _nodes.TryGetValue(id, out Node? node);
        if (node is { Picked: true })
        {
            return node.Version is string picked && want.Accepts(picked);
        }
        installed.TryGetValue(id, out ModFacts? there);
        if (there is not null && Fitting(there.Version))
        {
            return true;
        }
        // An installed mod is replaced only when an enabled mod's own range already asks for that.
        if (there is not null && (node is null || indexed(id) is null))
        {
            return false;
        }
        try
        {
            return await indexEntry(id) is string json
                && ModIndex.Candidates(ModIndex.ReadEntry(json, id), preview).Any(listed => Fitting(listed.Version!));
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    // Records that node is met by version, which needs the mods in needs.
    private void Take(Node node, string version, List<(string Id, Want Want)> needs)
    {
        node.Version = version;
        foreach ((string id, Want want) in needs)
        {
            if (id == "core")
            {
                continue;
            }
            Wants(id).Add(want);
            if (_nodes.ContainsKey(id) || !Usable(id))
            {
                Require(id, node.Id);
            }
        }
    }

    private Node Require(string id, string by)
    {
        if (!_nodes.TryGetValue(id, out Node? node))
        {
            node = new Node(id);
            _nodes[id] = node;
            _order.Add(node);
            if (_order.Count > _maxMods)
            {
                node.Row = Unavailable(node, $"More than {_maxMods} mods are required, so it was not looked up.");
                node.Picked = true;
            }
        }
        if (!node.RequiredBy.Contains(by))
        {
            node.RequiredBy.Add(by);
        }
        return node;
    }

    private bool Usable(string id) => installed.ContainsKey(id) && enabled.Contains(id);

    private bool Fits(string id, string version) => Wants(id).All(want => want.Accepts(version));

    private List<Want> Wants(string id)
    {
        if (!_wants.TryGetValue(id, out List<Want>? wants))
        {
            _wants[id] = wants = [];
        }
        return wants;
    }

    // A range of an installed mod, which the game judges. It reads a preview as the version it leads to.
    private Want Game(ModRequirement required) =>
        new(required.Text, version => parse(version.Split('-')[0]) is object parsed && required.Accepts(parsed));

    private static ModUpdate Unavailable(Node node, string reason, string? there = null) =>
        new(node.Id, there ?? "", "", "", "", null) { Unavailable = reason };

    // A range named for a mod, as it is shown, judging a version as text.
    private sealed record Want(string Text, Func<string, bool> Accepts);

    private sealed class Node(string id)
    {
        public string Id { get; } = id;

        public List<string> RequiredBy { get; } = [];

        // The enabled mods that cannot load without this one.
        public HashSet<string> Roots { get; } = new(StringComparer.Ordinal);

        // The version that meets it, null when there is none.
        public string? Version { get; set; }

        // Null when the lookup failed, or before it is picked.
        public ModUpdate? Row { get; set; }

        public bool Picked { get; set; }
    }
}
