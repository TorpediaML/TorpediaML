using System.Xml.Serialization;
using Torpedia.Audio;
using TorpediaML;

namespace HelloMod;

public sealed class HelloMod : ITorpediaMod
{
    public void OnLoad(ModContext context)
    {
        context.Log($"Hello from {context.ModDirectory}");
        context.RegisterDefTag("HelloDef", typeof(HelloDef));
    }
}

/// <summary>
/// A def for the new XML tag &lt;HelloDef&gt;. A mod def type must derive from a def type the game stores;
/// SoundPriorityDef is one with no side effects for an extra row.
/// </summary>
public sealed class HelloDef : SoundPriorityDef
{
    [XmlAttribute("Greeting")]
    public string Greeting = "";
}
