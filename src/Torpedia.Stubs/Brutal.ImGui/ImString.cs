using System;

namespace Brutal.ImGuiApi;

/// <summary>
/// The game's UTF-8 text argument for UI calls.
/// </summary>
public ref struct ImString
{
    public static implicit operator ImString(string value) => throw null!;

    public readonly ReadOnlySpan<byte> AsSpan() => throw null!;
}
