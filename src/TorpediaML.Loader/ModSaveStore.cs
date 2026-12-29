using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace TorpediaML;

/// <summary>
/// The values mods keep for things in one world, and their XML form in a save. They are held as XML, so those of a mod
/// that is not loaded are written back as they were read.
/// </summary>
/// <param name="kept">False when saves cannot carry the values, so none are held and every read gives its default.</param>
internal sealed class ModSaveStore(bool kept = true)
{
    // One element per mod and thing, holding a scalar as an attribute and a structured value as a child, each named by its
    // key. The thing's id is added when the entry is written, so no key can read it.
    private readonly Dictionary<(string ModId, long ThingId), XElement> _things = [];

    // One line per mod and key: a mod may read a value every frame.
    private readonly HashSet<(string ModId, string Key)> _warned = [];

    public void Set(string modId, long thingId, string key, IConvertible value)
    {
        VerifyKey(key);
        ArgumentNullException.ThrowIfNull(value);
        // The game writes its booleans in lower case.
        string text = value is bool flag ? XmlConvert.ToString(flag) : value.ToString(CultureInfo.InvariantCulture);
        // One character XML cannot hold would fail the whole entry at save time, with every mod's values in it.
        try
        {
            XmlConvert.VerifyXmlChars(text);
        }
        catch (XmlException e)
        {
            throw Refused(key, e);
        }
        if (Writable(modId, thingId, key) is XElement data)
        {
            data.Elements(key).Remove();
            data.SetAttributeValue(key, text);
        }
    }

    public void Set(string modId, long thingId, string key, XElement value)
    {
        VerifyKey(key);
        ArgumentNullException.ThrowIfNull(value);
        if (value.Name != key)
        {
            throw new ArgumentException($"The element stored under '{key}' must be named '{key}', not '{value.Name}'.", nameof(value));
        }
        XElement copy = new(value);
        // Writing it out finds what would fail the whole entry at save time, anywhere in the element.
        try
        {
            using XmlWriter writer = XmlWriter.Create(Stream.Null);
            copy.WriteTo(writer);
        }
        catch (Exception e) when (e is ArgumentException or XmlException)
        {
            throw Refused(key, e);
        }
        if (Writable(modId, thingId, key) is XElement data)
        {
            data.Attribute(key)?.Remove();
            data.Elements(key).Remove();
            data.Add(copy);
        }
    }

    public T Get<T>(string modId, long thingId, string key, T defaultValue) where T : IParsable<T>
    {
        if (Readable(modId, thingId, key) is not XElement data)
        {
            return defaultValue;
        }
        // Names are compared as text, as a read may ask for a key that is not an XML name.
        if (data.Attributes().FirstOrDefault(attribute => attribute.Name.ToString() == key) is not XAttribute attribute)
        {
            if (Child(data, key) is not null)
            {
                Warn(modId, key, $"holds an element, which is not a {typeof(T).Name}, using the default");
            }
            return defaultValue;
        }
        if (T.TryParse(attribute.Value, CultureInfo.InvariantCulture, out T? value))
        {
            return value;
        }
        Warn(modId, key, $"holds '{attribute.Value}', which is not a {typeof(T).Name}, using the default");
        return defaultValue;
    }

    /// <summary>
    /// A copy of the element stored under the key, or null when there is none.
    /// </summary>
    public XElement? Get(string modId, long thingId, string key) =>
        Readable(modId, thingId, key) is XElement data && Child(data, key) is XElement child ? new XElement(child) : null;

    /// <summary>
    /// The save entry's content, or null when there is no value to save.
    /// </summary>
    public byte[]? ToXml()
    {
        if (_things.Count == 0)
        {
            return null;
        }
        XElement root = new("TorpediaML", new XAttribute("Format", 2),
            new XElement("Mods",
                from thing in _things
                group thing by thing.Key.ModId into mod
                select new XElement("Mod", new XAttribute("Id", mod.Key),
                    from thing in mod
                    select new XElement("ThingData", new XAttribute("Id", thing.Key.ThingId), thing.Value.Attributes(), thing.Value.Elements()))));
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
        // Whitespace is not preserved, as the file's indentation would become part of each structured value.
        XElement root = XElement.Load(xml);
        foreach (XElement thing in root.Elements("Mods").Elements("Mod").Elements("ThingData"))
        {
            (string, long) id = (Attribute(thing.Parent!, "Id"), ThingId(thing));
            XElement data = new("ThingData", thing.Attributes().Where(attribute => attribute.Name != "Id"), thing.Elements());
            if (data.HasAttributes || data.HasElements)
            {
                store._things[id] = data;
            }
        }
        // The form of 0.7.0-preview.1, with a text value per key.
        foreach (XElement value in root.Elements("Mod").Elements("Thing").Elements("Value"))
        {
            string modId = Attribute(value.Parent!.Parent!, "Id");
            long thingId = ThingId(value.Parent!);
            string key = Attribute(value, "Key");
            try
            {
                VerifyKey(key);
            }
            catch (ArgumentException)
            {
                store.Warn(modId, key, "is not a usable key and is dropped");
                continue;
            }
            store.Writable(modId, thingId, key)?.SetAttributeValue(key, value.Value);
        }
        return store;
    }

    // A key names an attribute or an element. Id is the thing's own, and xmlns would declare a namespace.
    private static void VerifyKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        try
        {
            XmlConvert.VerifyNCName(key);
        }
        catch (XmlException e)
        {
            throw Refused(key, e);
        }
        if (key is "Id" or "xmlns")
        {
            throw new ArgumentException($"'{key}' cannot be a key.");
        }
    }

    private static ArgumentException Refused(string key, Exception e) => new($"A save cannot hold '{key}': {e.Message}", e);

    private static XElement? Child(XElement data, string key) => data.Elements().FirstOrDefault(element => element.Name.ToString() == key);

    // The element to store a value in, or null with a WARN line when the value cannot be kept.
    private XElement? Writable(string modId, long thingId, string key)
    {
        if (!kept)
        {
            Warn(modId, key, "is not kept: TorpediaML cannot keep mod values in saves on this version of the game");
            return null;
        }
        if (thingId <= 0)
        {
            Warn(modId, key, "was set on a thing that has no id yet and is not kept");
            return null;
        }
        if (!_things.TryGetValue((modId, thingId), out XElement? data))
        {
            _things[(modId, thingId)] = data = new XElement("ThingData");
        }
        return data;
    }

    private XElement? Readable(string modId, long thingId, string key)
    {
        if (thingId <= 0)
        {
            Warn(modId, key, "was read from a thing that has no id yet, using the default");
            return null;
        }
        return _things.GetValueOrDefault((modId, thingId));
    }

    private static long ThingId(XElement thing) => long.Parse(Attribute(thing, "Id"), CultureInfo.InvariantCulture);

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
