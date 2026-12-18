using System.Text.Json;
using System.Text.Json.Nodes;

namespace TorpediaML;

/// <summary>
/// A mod's settings, reached through <see cref="ModContext.Settings"/>. Declare each setting once, in
/// <see cref="ITorpediaMod.OnLoad"/>. TorpediaML keeps the values between game starts and players change them in the
/// game's Settings window, under Mod settings. A stored value that is missing, of the wrong kind or outside the setting's
/// limits gives the default.
/// </summary>
public sealed class ModSettings
{
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true };

    // Players edit the file by hand, so a trailing comma or a comment does not make it unreadable.
    private static readonly JsonDocumentOptions _readOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    private readonly string _filePath;

    private readonly Lock _lock = new();

    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    // The file as read, with every change applied. Keys no setting declares are written back as they were.
    private readonly JsonObject _values;

    private bool _unsaved;

    internal ModSettings(string modId, string name, string filePath)
    {
        ModId = modId;
        Name = name;
        _filePath = filePath;
        _values = Read(filePath, modId);
    }

    internal string ModId { get; }

    internal string Name { get; }

    // The settings the Settings tabs draw, in the order declared. Each is a ModSetting of bool, int, float or string.
    internal List<IHeldSetting> Visible { get; } = [];

    // The labels of Visible, in the same order.
    internal List<string> Labels { get; } = [];

    // True when a setting holds an edit from the Settings tabs that is not applied yet.
    internal bool HasHeld => Visible.Exists(setting => setting.Held);

    /// <summary>
    /// Declares an on or off setting, drawn as a checkbox.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="key"/> or <paramref name="label"/> is empty.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="key"/> is already declared.</exception>
    public ModSetting<bool> Toggle(string key, string label, bool defaultValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return Declare(key, label, defaultValue, false, false, null, _ => true);
    }

    /// <summary>
    /// Declares a whole number from <paramref name="min"/> to <paramref name="max"/>, both included, drawn as a slider.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="key"/> or <paramref name="label"/> is empty, or
    /// <paramref name="min"/> is not below <paramref name="max"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="defaultValue"/> is outside the limits.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="key"/> is already declared.</exception>
    public ModSetting<int> Slider(string key, string label, int defaultValue, int min, int max)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        if (min >= max)
        {
            throw new ArgumentException($"min {min} must be below max {max}.", nameof(min));
        }
        return Declare(key, label, defaultValue, min, max, null, value => value >= min && value <= max);
    }

    /// <summary>
    /// Declares a decimal number from <paramref name="min"/> to <paramref name="max"/>, both included, drawn as a slider
    /// with two decimals.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="key"/> or <paramref name="label"/> is empty, or
    /// <paramref name="min"/> is not a finite number below a finite <paramref name="max"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="defaultValue"/> is outside the limits.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="key"/> is already declared.</exception>
    public ModSetting<float> Slider(string key, string label, float defaultValue, float min, float max)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        if (!float.IsFinite(min) || !float.IsFinite(max) || min >= max)
        {
            throw new ArgumentException($"min {min} must be a finite number below a finite max {max}.", nameof(min));
        }
        return Declare(key, label, defaultValue, min, max, null, value => value >= min && value <= max);
    }

    /// <summary>
    /// Declares one of <paramref name="options"/>, drawn as a drop-down list that shows each option as it is written.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="key"/> or <paramref name="label"/> is empty, or
    /// <paramref name="options"/> is empty or holds an empty option.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="defaultValue"/> is not one of the options.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="key"/> is already declared.</exception>
    public ModSetting<string> Choice(string key, string label, string defaultValue, params string[] options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Length == 0 || Array.Exists(options, string.IsNullOrEmpty))
        {
            throw new ArgumentException("A choice needs at least one option, and no option can be empty.", nameof(options));
        }
        string[] copy = [.. options];
        return Declare(key, label, defaultValue, null!, null!, copy, value => Array.IndexOf(copy, value) >= 0);
    }

    // A string the Settings tabs never draw, for values TorpediaML keeps for itself.
    internal ModSetting<string> Hidden(string key, string defaultValue) =>
        Declare(key, null, defaultValue, null!, null!, null, value => value is not null);

    // Applies every held edit, then writes the file once.
    internal void ApplyHeld()
    {
        foreach (IHeldSetting setting in Visible)
        {
            setting.ApplyHeld();
        }
        Save();
    }

    internal void DiscardHeld()
    {
        foreach (IHeldSetting setting in Visible)
        {
            setting.DiscardHeld();
        }
    }

    // Holds each drawn setting's declared default, for the player to apply or discard.
    internal void HoldDefaults()
    {
        foreach (IHeldSetting setting in Visible)
        {
            setting.HoldDefault();
        }
    }

    internal void Store(string key, JsonNode? value, bool save)
    {
        lock (_lock)
        {
            _values[key] = value;
            _unsaved = true;
        }
        if (save)
        {
            Save();
        }
    }

    /// <summary>
    /// Writes the file when a value changed since the last write. A failed write is logged, never thrown. Returns
    /// whether the file now holds every value.
    /// </summary>
    internal bool Save()
    {
        lock (_lock)
        {
            if (!_unsaved)
            {
                return true;
            }
            string temp = _filePath + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
                File.WriteAllText(temp, _values.ToJsonString(_indented));
                File.Move(temp, _filePath, overwrite: true);
                _unsaved = false;
            }
            catch (Exception e)
            {
                LogFile.Warn($"could not save {_filePath}: {e.Message}", ModId);
            }
            return !_unsaved;
        }
    }

    private ModSetting<T> Declare<T>(string key, string? label, T defaultValue, T min, T max, string[]? options, Func<T, bool> accepts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (!accepts(defaultValue))
        {
            throw new ArgumentOutOfRangeException(nameof(defaultValue), defaultValue, $"The default of {key} is outside its limits or options.");
        }
        T value = defaultValue;
        lock (_lock)
        {
            if (!_keys.Add(key))
            {
                throw new InvalidOperationException($"Setting {key} is already declared.");
            }
            if (_values[key] is JsonNode node)
            {
                if (node is JsonValue stored && stored.TryGetValue(out T? read) && accepts(read))
                {
                    value = read;
                }
                else
                {
                    LogFile.Warn($"{key} in {_filePath} is not a valid value, using the default", ModId);
                }
            }
        }
        ModSetting<T> setting = new(this, key, label, defaultValue, value, min, max, options, accepts);
        if (label is not null)
        {
            Visible.Add(setting);
            Labels.Add(label);
        }
        return setting;
    }

    private static JsonObject Read(string filePath, string modId)
    {
        if (!File.Exists(filePath))
        {
            return [];
        }
        try
        {
            JsonObject values = JsonNode.Parse(File.ReadAllText(filePath), documentOptions: _readOptions) as JsonObject
                ?? throw new JsonException("The file is not a JSON object.");
            // Builds the object's key table now, so a repeated key fails here and not when a setting is declared.
            _ = values.Count;
            return values;
        }
        catch (Exception e)
        {
            LogFile.Warn($"{filePath} could not be read, using the defaults: {e.Message}", modId);
            return [];
        }
    }
}

// The edit a setting holds from the Settings tabs until the player presses Apply, Discard or Default. Holds and the
// buttons all run on the game's main thread.
internal interface IHeldSetting
{
    // True when an edit is held and differs from the applied value.
    bool Held { get; }

    void ApplyHeld();

    void DiscardHeld();

    void HoldDefault();
}

/// <summary>
/// A setting declared through <see cref="ModSettings"/>. Players can change it while the game runs: read
/// <see cref="Value"/> each time it is needed, or handle <see cref="Changed"/>.
/// </summary>
public sealed class ModSetting<T> : IHeldSetting
{
    private readonly ModSettings _owner;

    private readonly Func<T, bool> _accepts;

    private T _value;

    private T _held;

    internal ModSetting(ModSettings owner, string key, string? label, T defaultValue, T value, T min, T max, string[]? options, Func<T, bool> accepts)
    {
        _owner = owner;
        _accepts = accepts;
        _value = value;
        _held = value;
        Key = key;
        Label = label;
        Default = defaultValue;
        Min = min;
        Max = max;
        Options = options;
    }

    /// <summary>
    /// Runs with the new value when the value changes, on the thread that changed it. A player's change runs it on the
    /// game's main thread when they press Apply in the Settings window, not while they edit. An exception from a handler
    /// is logged under the mod id.
    /// </summary>
    public event Action<T>? Changed;

    /// <summary>
    /// The current value. Setting a different value stores it at once and raises <see cref="Changed"/>; setting the
    /// same value does nothing.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside the setting's limits or options.</exception>
    public T Value
    {
        get => _value;
        set => Set(value, save: true);
    }

    internal string Key { get; }

    internal string? Label { get; }

    internal T Default { get; }

    internal T Min { get; }

    internal T Max { get; }

    internal string[]? Options { get; }

    internal bool Held { get; private set; }

    // The value the Settings tabs draw: the held edit, or the applied value when none is held.
    internal T Shown => Held ? _held : _value;

    bool IHeldSetting.Held => Held;

    // Holds an edit from the Settings tabs. Holding the applied value drops the hold.
    internal void Hold(T value)
    {
        Check(value);
        _held = value;
        Held = !EqualityComparer<T>.Default.Equals(_value, value);
    }

    // Applies the held edit without writing the file; ModSettings.ApplyHeld writes once for all its settings.
    void IHeldSetting.ApplyHeld()
    {
        if (Held)
        {
            Held = false;
            Set(_held, save: false);
        }
    }

    void IHeldSetting.DiscardHeld() => Held = false;

    void IHeldSetting.HoldDefault() => Hold(Default);

    private void Check(T value)
    {
        if (!_accepts(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"{Key} does not accept this value.");
        }
    }

    private void Set(T value, bool save)
    {
        Check(value);
        if (EqualityComparer<T>.Default.Equals(_value, value))
        {
            return;
        }
        _value = value;
        _owner.Store(Key, JsonValue.Create(value), save);
        try
        {
            Changed?.Invoke(value);
        }
        catch (Exception e)
        {
            LogFile.Error($"a handler of the {Key} setting failed: {e}", _owner.ModId);
        }
    }
}
