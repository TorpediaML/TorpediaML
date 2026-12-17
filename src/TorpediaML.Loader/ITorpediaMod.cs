namespace TorpediaML;

/// <summary>
/// Implemented by a public class in a code mod. TorpediaML creates it with its parameterless constructor and calls
/// <see cref="OnLoad"/> once, after the mod list is read and before any XML def is loaded.
/// </summary>
public interface ITorpediaMod
{
    void OnLoad(ModContext context);
}
