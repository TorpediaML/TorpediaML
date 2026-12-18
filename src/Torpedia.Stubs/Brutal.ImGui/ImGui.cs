using System;
using Brutal.Numerics;

namespace Brutal.ImGuiApi;

/// <summary>
/// The game's Dear ImGui bindings.
/// </summary>
public abstract class ImGui
{
    public static float2 GetContentRegionAvail() => throw null!;
}

[Flags]
public enum ImGuiSelectableFlags
{
    None = 0,
}
