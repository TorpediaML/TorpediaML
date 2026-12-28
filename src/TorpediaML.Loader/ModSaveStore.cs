using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace TorpediaML;

/// <summary>
/// The values mods keep for things in one world, and their XML form in a save. Values are held as text, so those of a mod
/// that is not loaded are written back as they were read.
/// </summary>
/// <param name="kept">False when saves cannot carry the values, so none are held and every read gives its default.</param>
internal sealed class ModSaveStore(bool kept = true)
{
    private readonly Dictionary<(string ModId, long ThingId, string Key), string> _values = [];

    // One line per mod and key: a mod may read a value every frame.
    private readonly HashSet<(string ModId, string Key)> _warned = [];

    public void Set(string modId, long thingId, string key, IConvertible value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        string text = value.ToString(CultureInfo.InvariantCulture);
        // One character XML cannot hold would fail the whole entry at save time, with every mod's values in it.
        try
        {
            XmlConvert.VerifyXmlChars(key);
            XmlConvert.VerifyXmlChars(text);
        }
        catch (XmlException e)
        {
            throw new ArgumentException($"A save cannot hold '{key}': {e.Message}", e);
        }
        if (!kept)
        {
            Warn(modId, key, "is not kept: TorpediaML cannot keep mod values in saves on this version of the game");
        }
        else if (thingId > 0)
        {
            _values[(modId, thingId, key)] = text;
        }
        else
        {
            Warn(modId, key, "was set on a thing that has no id yet and is not kept");
        }
    }

    public T Get<T>(string modId, long thingId, string key, T defaultValue) where T : IParsable<T>
    {
        if (thingId <= 0)
        {
            Warn(modId, key, "was read from a thing that has no id yet, using the default");
            return defaultValue;
        }
        if (!_values.TryGetValue((modId, thingId, key), out string? text))
        {
            return defaultValue;
        }
        if (T.TryParse(text, CultureInfo.InvariantCulture, out T? value))
        {
            return value;
        }
        Warn(modId, key, $"holds '{text}', which is not a {typeof(T).Name}, using the default");
        return defaultValue;
    }

    /// <summary>
    /// The save entry's content, or null when there is no value to save.
    /// </summary>
    public byte[]? ToXml()
    {
        if (_values.Count == 0)
        {
            return null;
        }
        XElement root = new("TorpediaML", new XAttribute("Version", 1),
            from value in _values
            group value by value.Key.ModId into mod
            select new XElement("Mod", new XAttribute("Id", mod.Key),
                from value in mod
                group value by value.Key.ThingId into thing
                select new XElement("Thing", new XAttribute("Id", thing.Key),
                    from value in thing
                    select new XElement("Value", new XAttribute("Key", value.Key.Key), value.Value))));
        using MemoryStream stream = new();
        // Entitize keeps a carriage return in a value, which a reader otherwise turns into a line feed.
        using (XmlWriter writer = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.Entitize }))
        {
            root.Save(writer);
        }
        return stream.ToArray();
    }

    /// <exception cref="XmlException">The content is not XML.</exception>
    /// <exception cref="FormatException">The content is not a save entry.</exception>
    public static ModSaveStore Read(Stream xml)
    {
        ModSaveStore store = new();
        // Without PreserveWhitespace a value of only spaces is read as empty.
        foreach (XElement value in XElement.Load(xml, LoadOptions.PreserveWhitespace).Elements("Mod").Elements("Thing").Elements("Value"))
        {
            long thingId = long.Parse(Attribute(value.Parent!, "Id"), CultureInfo.InvariantCulture);
            store._values[(Attribute(value.Parent!.Parent!, "Id"), thingId, Attribute(value, "Key"))] = value.Value;
        }
        return store;
    }

    private static string Attribute(XElement element, string name) =>
        element.Attribute(name)?.Value ?? throw new FormatException($"<{element.Name}> has no {name}.");

    private void Warn(string modId, string key, string problem)
    {
        if (_warned.Add((modId, key)))
        {
            LogFile.Warn($"save data '{key}' {problem}", modId);
        }
    }
}
