using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace TorpediaML;

/// <summary>
/// The data mods keep for things in one world, and its XML form in a save. It is held as XML, so that of a mod that is
/// not loaded is written back as it was read.
/// </summary>
/// <param name="kept">False when saves cannot carry the data, so none is held and every read gives null.</param>
internal sealed class ModSaveStore(bool kept = true)
{
    // The layout ToXml writes, and the highest Read takes apart.
    private const int _format = 1;

    // One serializer per type, as making one generates code.
    private static readonly ConcurrentDictionary<Type, XmlSerializer> _serializers = [];

    // An empty name stops the serializer declaring xsi and xsd.
    private static readonly XmlSerializerNamespaces _noNamespaces = new([XmlQualifiedName.Empty]);

    // Entitize keeps a carriage return in a value, which a reader otherwise turns into a line feed.
    private static readonly XmlWriterSettings _writing = new() { Indent = true, Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.Entitize };

    // One <ThingData> per mod and thing, holding one child per class. The thing's id is added when the entry is written.
    private readonly Dictionary<(string ModId, long ThingId), XElement> _things = [];

    // One line per mod and class: a mod may read its data every frame.
    private readonly HashSet<(string ModId, string Name)> _warned = [];

    // An entry that cannot be taken apart, as it was read. It is written back unchanged, so its data is never dropped.
    private byte[]? _unread;

    public void Set<T>(string modId, long thingId, T data) where T : class
    {
        ArgumentNullException.ThrowIfNull(data);
        XElement element = Serialize(data);
        if (!kept)
        {
            Warn(modId, typeof(T).Name, _unread is null
                ? "is not kept: TorpediaML cannot keep mod data in saves on this version of the game"
                : "is not kept: this save's mod data could not be read and is left unchanged");
            return;
        }
        if (thingId <= 0)
        {
            Warn(modId, typeof(T).Name, "was set on a thing that has no id yet and is not kept");
            return;
        }
        if (!_things.TryGetValue((modId, thingId), out XElement? thing))
        {
            _things[(modId, thingId)] = thing = new XElement("ThingData");
        }
        thing.Elements(element.Name).Remove();
        thing.Add(element);
    }

    public T? Get<T>(string modId, long thingId) where T : class
    {
        if (_unread is not null)
        {
            Warn(modId, typeof(T).Name, "is not read: this save's mod data could not be read and is left unchanged");
            return null;
        }
        if (thingId <= 0)
        {
            Warn(modId, typeof(T).Name, "was read from a thing that has no id yet");
            return null;
        }
        if (!_things.TryGetValue((modId, thingId), out XElement? thing))
        {
            return null;
        }
        try
        {
            XmlSerializer serializer = Serializer(typeof(T));
            foreach (XElement element in thing.Elements())
            {
                using XmlReader reader = element.CreateReader();
                // True for the element named by the class's XML root name.
                if (serializer.CanDeserialize(reader))
                {
                    return (T?)serializer.Deserialize(reader);
                }
            }
        }
        catch (InvalidOperationException e)
        {
            Warn(modId, typeof(T).Name, "could not be read: " + e.GetBaseException().Message);
        }
        return null;
    }

    /// <summary>
    /// The save entry's content, or null when there is no data to save.
    /// </summary>
    public byte[]? ToXml()
    {
        if (_unread is not null)
        {
            return _unread;
        }
        if (_things.Count == 0)
        {
            return null;
        }
        XElement root = new("TorpediaML", new XAttribute("Format", _format),
            new XElement("Mods",
                from thing in _things
                group thing by thing.Key.ModId into mod
                select new XElement("Mod", new XAttribute("Id", mod.Key),
                    from thing in mod
                    select new XElement("ThingData", new XAttribute("Id", thing.Key.ThingId), thing.Value.Elements()))));
        using MemoryStream stream = new();
        using (XmlWriter writer = XmlWriter.Create(stream, _writing))
        {
            root.Save(writer);
        }
        return stream.ToArray();
    }

    /// <summary>
    /// The store of a save entry. An entry that is damaged or in a newer format gives a store that holds no data for mods
    /// and writes the entry back as it was read.
    /// </summary>
    public static ModSaveStore Read(Stream xml)
    {
        using MemoryStream entry = new();
        xml.CopyTo(entry);
        entry.Position = 0;
        try
        {
            // Whitespace is not preserved, as the file's indentation would become part of each mod's data.
            XElement root = XElement.Load(entry);
            // Checked before the things are read, as a newer layout need not parse as this one.
            if ((int?)root.Attribute("Format") is int format && format > _format)
            {
                throw new FormatException($"It is in format {format} and this TorpediaML reads up to {_format}, so update TorpediaML.");
            }
            ModSaveStore store = new();
            foreach (XElement thing in root.Elements("Mods").Elements("Mod").Elements("ThingData"))
            {
                (string, long) id = (Attribute(thing.Parent!, "Id"), long.Parse(Attribute(thing, "Id"), CultureInfo.InvariantCulture));
                if (thing.HasElements)
                {
                    store._things[id] = new XElement("ThingData", thing.Elements());
                }
            }
            return store;
        }
        catch (Exception e) when (e is XmlException or FormatException or OverflowException)
        {
            LogFile.Error($"this save's mod data could not be read, so it is left unchanged and mods cannot use it: {e.Message}");
            return new ModSaveStore(kept: false) { _unread = entry.ToArray() };
        }
    }

    private static XmlSerializer Serializer(Type type) => _serializers.GetOrAdd(type, static type => new XmlSerializer(type));

    // Written out and read back, so that what a save cannot hold is refused here and not at save time, where it would fail
    // the whole entry with every mod's data in it. The element is then the one a load gives.
    private static XElement Serialize<T>(T data) where T : class
    {
        try
        {
            using MemoryStream stream = new();
            using (XmlWriter writer = XmlWriter.Create(stream, _writing))
            {
                Serializer(typeof(T)).Serialize(writer, data, _noNamespaces);
            }
            stream.Position = 0;
            return XElement.Load(stream);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or XmlException)
        {
            // The serializer's own message only says that it failed. The cause is inside it.
            throw new ArgumentException($"A save cannot hold this {typeof(T).Name}: {e.GetBaseException().Message}", nameof(data), e);
        }
    }

    private static string Attribute(XElement element, string name) =>
        element.Attribute(name)?.Value ?? throw new FormatException($"<{element.Name}> has no {name}.");

    private void Warn(string modId, string name, string problem)
    {
        if (_warned.Add((modId, name)))
        {
            LogFile.Warn($"save data '{name}' {problem}", modId);
        }
    }
}
