using Torpedia;

namespace TorpediaML;

/// <summary>
/// This mod's own data for things, such as a device or an item, kept in the player's save. Use it on the game's main
/// thread, once the thing has its id: from DeserializeSave on for a thing that is loading, and after ThingCreator returns
/// a new one. The data is a class of the mod's own: public, with a parameterless constructor, laid out with the
/// System.Xml.Serialization attributes. A thing holds one object per class name.
/// </summary>
public sealed class ModSaveData
{
    private readonly string _modId;

    internal ModSaveData(string modId) => _modId = modId;

    /// <summary>
    /// A new object holding the <typeparamref name="T"/> stored for <paramref name="thing"/>, or null when there is none
    /// or it cannot be read as one.
    /// </summary>
    public T? Get<T>(Thing thing) where T : class => SaveDataHooks.Store.Get<T>(_modId, thing.ReferenceId);

    /// <summary>
    /// Stores <paramref name="data"/> for <paramref name="thing"/> as it is at this call, replacing the
    /// <typeparamref name="T"/> it holds. It reaches the save file the next time the game saves. A string that is only
    /// spaces is kept in an attribute, not in an element.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The class cannot be serialized, or holds a character XML cannot hold.
    /// </exception>
    public void Set<T>(Thing thing, T data) where T : class => SaveDataHooks.Store.Set(_modId, thing.ReferenceId, data);
}
