using System.Xml.Linq;
using Torpedia;

namespace TorpediaML;

/// <summary>
/// This mod's own values for things, such as a device or an item, kept in the player's save. Use it on the game's main
/// thread, once the thing has its id: from DeserializeSave on for a thing that is loading, and after ThingCreator returns
/// a new one. A key holds one value, a scalar or an element.
/// </summary>
public sealed class ModSaveData
{
    private readonly string _modId;

    internal ModSaveData(string modId) => _modId = modId;

    /// <summary>
    /// The value stored under <paramref name="key"/> for <paramref name="thing"/>, or <paramref name="defaultValue"/> when
    /// there is none or it is of another kind.
    /// </summary>
    public int Get(Thing thing, string key, int defaultValue) => SaveDataHooks.Store.Get(_modId, thing.ReferenceId, key, defaultValue);

    /// <inheritdoc cref="Get(Thing, string, int)"/>
    public float Get(Thing thing, string key, float defaultValue) => SaveDataHooks.Store.Get(_modId, thing.ReferenceId, key, defaultValue);

    /// <inheritdoc cref="Get(Thing, string, int)"/>
    public bool Get(Thing thing, string key, bool defaultValue) => SaveDataHooks.Store.Get(_modId, thing.ReferenceId, key, defaultValue);

    /// <inheritdoc cref="Get(Thing, string, int)"/>
    public string Get(Thing thing, string key, string defaultValue) => SaveDataHooks.Store.Get(_modId, thing.ReferenceId, key, defaultValue);

    /// <summary>
    /// A copy of the element stored under <paramref name="key"/> for <paramref name="thing"/>, or null when there is none.
    /// </summary>
    public XElement? Get(Thing thing, string key) => SaveDataHooks.Store.Get(_modId, thing.ReferenceId, key);

    /// <summary>
    /// Stores <paramref name="value"/> under <paramref name="key"/> for <paramref name="thing"/>. It reaches the save file
    /// the next time the game saves.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The key is not an XML name or is Id or xmlns, or the value cannot be written as XML.
    /// </exception>
    public void Set(Thing thing, string key, int value) => SaveDataHooks.Store.Set(_modId, thing.ReferenceId, key, value);

    /// <inheritdoc cref="Set(Thing, string, int)"/>
    public void Set(Thing thing, string key, float value) => SaveDataHooks.Store.Set(_modId, thing.ReferenceId, key, value);

    /// <inheritdoc cref="Set(Thing, string, int)"/>
    public void Set(Thing thing, string key, bool value) => SaveDataHooks.Store.Set(_modId, thing.ReferenceId, key, value);

    /// <inheritdoc cref="Set(Thing, string, int)"/>
    public void Set(Thing thing, string key, string value) => SaveDataHooks.Store.Set(_modId, thing.ReferenceId, key, value);

    /// <summary>
    /// Stores a copy of <paramref name="value"/>, an element named <paramref name="key"/>, for <paramref name="thing"/>. It
    /// reaches the save file the next time the game saves. Text that is only spaces inside it is not kept.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The key is not an XML name or is Id or xmlns, the element is not named by it, or the element cannot be written as XML.
    /// </exception>
    public void Set(Thing thing, string key, XElement value) => SaveDataHooks.Store.Set(_modId, thing.ReferenceId, key, value);
}
