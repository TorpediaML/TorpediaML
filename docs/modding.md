# Writing a code mod

A Torpedia mod is a folder with a `mod.toml` and the XML, texture and audio files it lists. With TorpediaML
the folder can also hold a `Code` folder of .NET assemblies that run inside the game.

This guide builds a small code mod from nothing. You need the [.NET 10 SDK](https://dotnet.microsoft.com/download)
and TorpediaML installed (see the [README](../README.md#install)).

## 1. Collect what the mod compiles against

Make a folder for your mod, here `MyMod`, with a `.gitignore` in it:

```
bin/
obj/
refs/
mod/Code/
```

The game's assemblies are inside `Torpedia.exe`, so the compiler cannot see them. Copy them into a `refs` folder,
together with TorpediaML and Harmony. In PowerShell, from the `MyMod` folder:

```
Start-Process "<path to TorpediaML>\TorpediaML.exe" -ArgumentList '--extract-refs','refs' -Wait
Copy-Item "<path to TorpediaML>\TorpediaML\*.dll" refs
```

Replace `<path to TorpediaML>` with the folder that holds `TorpediaML.exe`. The first command finds the game as
described in the [README](../README.md#install). Run both again after each game or TorpediaML
update. A message box appears if the first one fails.

The game's assemblies belong to the game. `.gitignore` keeps `refs` out of your repository; do not publish it.

## 2. Create the project

```
MyMod\
  .gitignore
  MyMod.csproj
  MyMod.cs
  refs\
  mod\
    mod.toml
    Data\My.xml
```

`mod` is the folder players install. The build adds `mod\Code\MyMod.dll` to it.

`MyMod.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <PathMap>$(MSBuildProjectDirectory)=.</PathMap>
  </PropertyGroup>

  <ItemGroup>
    <Reference Include="Torpedia" HintPath="refs\Torpedia.dll" Private="false" />
    <Reference Include="TorpediaML.Loader" HintPath="refs\TorpediaML.Loader.dll" Private="false" />
    <Reference Include="0Harmony" HintPath="refs\0Harmony.dll" Private="false" />
  </ItemGroup>

  <Target Name="CopyToMod" AfterTargets="Build">
    <Copy SourceFiles="$(TargetPath)" DestinationFolder="$(MSBuildThisFileDirectory)mod\Code" />
  </Target>

</Project>
```

`PathMap` keeps the folder you build in, and any user name in its path, out of your DLL.

`Private="false"` keeps the game, TorpediaML and Harmony out of your build output. The game has already
loaded them, so they must never be in a mod's `Code` folder. Only your own DLL, and any library of your own
that it needs, goes there.

`mod\mod.toml`:

```toml
id = "mymod"
name = "My Mod"
version = "0.1.0"
author = "You"
description = "My first code mod."
assets = [
"Data/My.xml",
]
```

## 3. Write the mod

`MyMod.cs`:

```csharp
using System.Xml.Serialization;
using Torpedia.Audio;
using TorpediaML;

namespace MyMod;

public sealed class MyMod : ITorpediaMod
{
    public void OnLoad(ModContext context)
    {
        context.Log($"Hello from {context.ModDirectory}");
        context.RegisterDefTag("MyDef", typeof(MyDef));
    }
}

public sealed class MyDef : SoundPriorityDef
{
    [XmlAttribute("Greeting")]
    public string Greeting = "";
}
```

`mod\Data\My.xml`, which uses the new tag:

```xml
<?xml version="1.0" encoding="utf-8"?>
<Defs>
    <MyDef Id="MyMod.Hello" Greeting="Hello, Torpedia" />
</Defs>
```

TorpediaML creates every public, non-abstract class that implements `ITorpediaMod`, using its parameterless
constructor, and calls `OnLoad` once. That happens after the game has read its mod list and before it loads
any XML def, so a tag registered in `OnLoad` is known by the time your XML is read.

## 4. Build, install and run

1. `dotnet build` in the `MyMod` folder.
2. Copy the `mod` folder into the game's Mods folder, `Documents\My Games\Torpedia\Mods`, and rename it `MyMod`.
3. Start the game with `TorpediaML.exe` and enable My Mod in the mod list.
4. Open `Documents\My Games\Torpedia\Logs\TorpediaML.log`. Each launch starts a new log and keeps the one before it as `TorpediaML.previous.log`:

   ```
   20:10:50.412  INFO [TorpediaML] TorpediaML 0.1.0 on Torpedia 0.1.6061.0+a0c04714d
   20:10:50.914  INFO [TorpediaML] patched the game's mod boot
   20:10:54.596  INFO [TorpediaML] 1 enabled code mod(s) in ...\Mods
   20:10:54.598  INFO [mymod] Hello from ...\Mods\MyMod
   20:10:54.599  INFO [TorpediaML] mymod: MyMod.MyMod.OnLoad ran
   ```

The log also records TorpediaML's checks for a newer release of TorpediaML and of mods. When there is one, a popup
says so in the game. If you start the game from a script that must not stop at a popup, open Settings > TorpediaML in
the game and turn off "Check for TorpediaML updates" and "Check for mod updates", then press Apply. It takes effect at
the next start. An empty `no-update` file in the inner `TorpediaML` folder, which older versions read, turns the
TorpediaML check off at the next start and is then removed.

If `OnLoad` throws, the log has the exception with file names and line numbers, the mod is skipped and the
other mods still load.

A player who starts `Torpedia.exe` directly gets no code mods. A mod whose XML uses a tag that only its code
registers is then disabled by the game for that session.

## The API

```csharp
public interface ITorpediaMod
{
    void OnLoad(ModContext context);
}

public sealed class ModContext
{
    public string ModId { get; }                              // id from mod.toml
    public string ModDirectory { get; }                       // the folder holding mod.toml
    public Harmony Harmony { get; }                           // Harmony instance, id = mod id
    public ModSettings Settings { get; }                      // this mod's settings
    public ModSaveData SaveData { get; }                      // this mod's values in the player's save
    public string DataDirectory { get; }                      // folder for this mod's own files
    public void Log(string message);                          // INFO line in TorpediaML.log
    public void LogWarning(string message);                   // WARN line
    public void LogError(string message);                     // ERROR line
    public void RegisterDefTag(string tag, Type defType);     // new XML tag
}

public sealed class ModSettings
{
    public ModSetting<bool> Toggle(string key, string label, bool defaultValue);
    public ModSetting<int> Slider(string key, string label, int defaultValue, int min, int max);
    public ModSetting<float> Slider(string key, string label, float defaultValue, float min, float max);
    public ModSetting<string> Choice(string key, string label, string defaultValue, params string[] options);
}

public sealed class ModSetting<T>
{
    public T Value { get; set; }                              // stored at once when set
    public event Action<T>? Changed;                          // runs when the value changes or a player applies a change
}
```

Its save data, kept as a class of your own:

```csharp
public sealed class ModSaveData
{
    public T? Get<T>(Thing thing) where T : class;            // a new object, or null when there is none
    public void Set<T>(Thing thing, T data) where T : class;  // as data is at this call
}
```

### Logging

Write your mod's messages with `Log`, `LogWarning` and `LogError` instead of a log file of your own. Each line
goes to `TorpediaML.log` with the time, the level and your mod id, in order with the loader's and other mods'
lines, so a player has one file to send:

```
20:11:32.105  WARN [mymod] no bait in the trap, using the default
```

The context is only handed to `OnLoad`. Keep it in a field to log later, for example from a Harmony patch:

```csharp
public sealed class MyMod : ITorpediaMod
{
    internal static ModContext Context { get; private set; } = null!;

    public void OnLoad(ModContext context)
    {
        Context = context;
    }
}
```

Each call opens the file and appends one line, so log when something changes or fails, not on every tick or
frame.

These lines go to `TorpediaML.log` only, not to the game's own log. The game's log and crash log carry one line
from TorpediaML naming the enabled code mods; see "Reporting a crash" in the README.

### Settings

Declare your settings in `OnLoad` through `context.Settings`. TorpediaML stores their values, and players change
them in the game under Settings > Mod settings, from the main menu or in a running game, where they pick your mod
by its name from the drop-down:

```csharp
public void OnLoad(ModContext context)
{
    ModSetting<int> range = context.Settings.Slider("range", "Ping range", defaultValue: 400, min: 100, max: 1000);
    ModSetting<bool> sound = context.Settings.Toggle("sound", "Play the ping", defaultValue: true);
    ModSetting<string> colour = context.Settings.Choice("colour", "Ping colour", "Green", "Green", "Amber", "White");

    context.Log($"ping range is {range.Value}");
    range.Changed += value => context.Log($"ping range is now {value}");
}
```

- The key names the value in the settings file. Keep it the same across versions of your mod, or players lose
  what they set.
- The label is what players see. The float slider shows two decimals.
- `Value` gives the stored value, or the default when there is none. A value that is of the wrong kind, outside
  the limits or not in the list, for example after a hand edit or when you narrowed the limits, gives the default
  and a WARN line in the log.
- Players can change a setting while the game runs. Read `Value` each time you need it, or handle `Changed`,
  which runs with the new value. A handler that throws is logged, not passed on.
- A player's edits take effect when they press Apply in the Settings window, not while they edit: then `Value`
  changes, `Changed` runs and the file is written. Default sets the shown mod's settings back to the defaults you
  declared, for the player to apply, and Discard puts back what is saved. Closing the window with changes not
  applied asks first, as it does for the game's own settings.
- Setting `Value` from your code stores it at once and runs `Changed` when it differs.
- Declaring a key twice, an empty key or label, `min` not below `max`, or a default outside the limits or the list
  throws, so a mistake shows when you first run the mod.

The values are kept in `Config\TorpediaML\Mods\<mod id>.json`, in the folder that holds the game's `Mods` folder.
They outlive an update, a removal or a reinstall of your mod.

### Data folder

For files that are not settings, such as saved layouts or lists, use `context.DataDirectory`. It is
`Config\TorpediaML\Data\<mod id>`, created when you first read the property, and you can write any files there.

Do not write into your mod's own folder. An update of the mod replaces that folder, so the files are lost, and the
game stores a hash of each mod folder in a save, so a changed file makes it report the mod as changed whenever a
save is loaded.

### Save data

`context.SaveData` keeps your own data for a thing, such as a device or an item, inside the player's save. It follows
the save through autosaves, rollbacks and copies. The data is a class of your own, public and with a parameterless
constructor, laid out with the `System.Xml.Serialization` attributes as the game lays out its own saves: values in
attributes, names in PascalCase, `Id` to tell rows apart, and child elements for nesting.

Which state needs it depends on what already saves it. A field the game's own class saves needs nothing. A new field on
your own `Thing` subclass, or state you patch onto a game thing, needs save data. A preference that is the same in every
save is a mod setting.

```csharp
public sealed class TankData
{
    [XmlAttribute] public int KeepCount { get; set; } = 4;
    [XmlAttribute] public string Mode { get; set; } = "Auto";
    [XmlArray("Rules")] [XmlArrayItem("Rule")] public List<Rule> Rules { get; set; } = [];
}

public sealed class Rule
{
    [XmlAttribute] public string Id { get; set; } = "";
    [XmlAttribute] public bool Enabled { get; set; }
}
```

Load it once, and set it again each time you change it:

```csharp
TankData data = context.SaveData.Get<TankData>(tank) ?? new TankData();

data.KeepCount = 6;
data.Rules.Add(new Rule { Id = "a", Enabled = true });
context.SaveData.Set(tank, data);
```

In the save that is:

```xml
<ThingData Id="524">
  <TankData KeepCount="6" Mode="Auto">
    <Rules>
      <Rule Id="a" Enabled="true" />
    </Rules>
  </TankData>
</ThingData>
```

- Save data needs TorpediaML 0.7.0, so set `required_version = "0.7.0"` or later in your `mod.toml`.
- A thing holds one object of each class for your mod. Another mod's classes do not clash with yours.
- The element is named by the class's XML root name, which is the class name unless `[XmlRoot]` gives another. Data
  saved under one name is not found under another, and two classes with the same name replace each other.
- `Set` takes the object as it is at that call, so changing it afterwards changes nothing until you `Set` it again. It
  throws `ArgumentException` when the class cannot be serialized or holds a character XML cannot hold.
- `Set` serializes the object on every call, so call it when the data changes or at save time, not per tick.
- `Get` returns a new object each call, or null when there is none. A member the save lacks keeps the value your
  constructor gives it, and one the class lacks is ignored. When the save does not read as your class, for example
  after you changed a number to text or the reverse, `Get` returns null with a WARN line. The save keeps that data
  until you `Set` the class again.
- A string that is only spaces is not kept when it is written as an element. Put such a value in an attribute.
- A null is saved only where the save can say so: in an element of a nullable value type such as `int?`, or in one
  marked `[XmlElement(IsNullable = true)]`. Any other null member is left out of the save, so `Get` gives it the value
  your constructor does. Leave such a member null in the constructor, or mark it. A nullable value type cannot be an
  attribute.
- Use both on the game's main thread, once the thing has its id. A loading thing has it from `DeserializeSave` on, and
  a new one when `ThingCreator` returns it. Before that `Set` keeps nothing and `Get` returns null, with a WARN line.
- `Set` reaches the file the next time the game saves.
- The data stays in the save when your mod is turned off or removed, and when the thing is gone.
- Data this TorpediaML cannot read, because a newer one saved it or it is damaged, is left untouched in the save, with
  an ERROR line in `TorpediaML.log`. Until the loader is updated or the data repaired, `Get` returns null and `Set`
  keeps nothing in that save, each with a WARN line.

[Mod save data format](save-format.md) has the layout of the whole entry, for tools that read saves.

A mod built against `0.7.0-preview.1` that uses the calls with a key does not work on a newer TorpediaML: move it to
a data class and build it again. The values it saved are not read, and the next save drops them.

A save written by `0.7.0-preview.2` marks its data as format 2, which reads as newer and is left untouched. To use it,
change `Format="2"` to `Format="1"` in `TorpediaML.GridBase.xml` inside the save.

It is lost when:

- the save is written by the game without TorpediaML, or with a TorpediaML from before this feature
- the save is written again by `0.7.0-preview.1` after a newer TorpediaML has saved it
- a vessel is exported as a blueprint
- the player moves the thing in the ship editor, which makes it a new thing with a new id, so its data starts again
- the game finds a thing's id already taken while loading and gives the thing a new one, which it logs as an error
- a game update breaks this feature, which is an ERROR line in `TorpediaML.log`

### New XML tags

`RegisterDefTag` lets XML use a tag for your own def class. The class must derive from a def type the game
already stores, such as `ThingDef`, so the game knows where to keep it. The call throws if the tag is one of
the game's own or another mod has already registered it.

### Changing game code

`context.Harmony` is a [Harmony](https://harmony.pardeike.net/articles/intro.html) instance for your mod.
To apply every `[HarmonyPatch]` class in your assembly:

```csharp
context.Harmony.PatchAll(typeof(MyMod).Assembly);
```

To find what to patch, open the extracted `Torpedia.dll` in a decompiler such as ILSpy. A patch that supplies
a value through an `out` parameter must be a prefix: Harmony resets `out` parameters in a postfix.

### Limits

- All mods load into one context. Two mods that carry different versions of the same library get whichever
  loaded first.
- Mods cannot add new save data types to the game's own save files. Use [save data](#save-data) for data of your own.
- A game update can move or rename what a patch targets. Rebuild against freshly extracted assemblies.

## The sample in this repository

`samples/HelloMod` is the mod above, built against the loader's source instead of an installed copy:

1. `dotnet build`, then extract the game assemblies into `refs` at the repository root.
2. `dotnet build samples/HelloMod`. The build copies `HelloMod.dll` into `samples/HelloMod/mod/Code`.
3. Copy `samples/HelloMod/mod` into the Mods folder as `HelloMod`.

It is not in `TorpediaML.slnx` because it needs the game's assemblies to build.

Its `mod.toml` also carries the TorpediaML keys described under "Releasing a mod" below, with a comment on each, as a
starting point for your own. The release address is commented out there, as the sample has no releases.

## Releasing a mod

Zip the `mod` folder, renamed to your mod's name, and tell players it needs TorpediaML.

### The TorpediaML keys in mod.toml

Everything TorpediaML reads beyond the game's own keys is in two tables at the end of `mod.toml`. All of it is
optional, and the game ignores both tables:

```toml
version = "0.3.0"

[torpediaml]
required_version = "0.6.0"      # the lowest TorpediaML the mod runs on
mod_version_preview = 1         # only in a preview: this mod is 0.3.0-preview.1
index = true                    # the mod is listed in the mod index

[torpediaml.github]
url = "https://github.com/<owner>/<repo>"   # where the mod is released
```

- `required_version` keeps a player on an older TorpediaML from getting a version of your mod that cannot run there.
  See "Release layout for updates from the popup".
- `mod_version_preview` marks a preview release and is removed for the release itself. See "Preview releases".
- `index` takes the mod's updates from the mod index instead of `[torpediaml.github]`. See "Listing a mod in the index".
- `url` in `[torpediaml.github]` tells players about your new releases and lets them update from the game. See
  "Telling players about a new release".
- Order matters: top-level keys first, then `[torpediaml]`, then `[torpediaml.github]`. In TOML, every key after a
  table's header belongs to that table.

### Telling players about a new release

If you release on GitHub, name the repository as `url` in a `[torpediaml.github]` table at the end of `mod.toml`:

```toml
[torpediaml.github]
url = "https://github.com/<owner>/<repo>"
```

When the game starts through TorpediaML, it reads the latest release of that repository. When the release's tag is a
version above `version` in `mod.toml`, a popup lists your mod with a button that opens the release page. Players can
check your mod there and press Update to download and install the release. Players can turn the check off with "Check
for mod updates" in Settings > TorpediaML. The game ignores the `[torpediaml]` tables, so the mod still loads without
TorpediaML.

- The address must be exactly `https://github.com/<owner>/<repo>`, with nothing after the repository name. Any other
  address is ignored and logged in `TorpediaML.log`.
- Tag each release with its bare version, such as `0.2.0`. A tag like `v0.2.0` or `0.2.0-beta` is ignored. A preview
  is tagged `0.2.0-preview.1`, as below.
- `version` in `mod.toml` must be the version you are releasing, so players who install it are not told about it.
- The table's name says where the mod is released; `github` is the only one read. An `update` key in `[torpediaml]`
  is not read, and `TorpediaML.log` says to use `url` in `[torpediaml.github]`.
- Keep the table last: in TOML, every key after a table's header belongs to that table. When the mod also has a
  `[torpediaml]` table, as below, put `[torpediaml.github]` after it.
- If you make your mod by promoting a grid base in the game, each promotion writes a new `mod.toml` and drops the
  table. Add it again before you zip the mod. Players' copies are not affected.

### Release layout for updates from the popup

For players to update your mod from the popup, the release must hold one file named `<mod id>-<version>.zip`, such as
`botany-0.2.0.zip` for the mod with id `botany` tagged `0.2.0`. Without it the popup says the release has no such file.

- Put the mod's files either at the top of the zip (`mod.toml` beside `Code`, `Data` and the rest) or in one folder
  at the top of the zip with nothing beside it (`Botany/mod.toml`, `Botany/Code` and so on), as when zipping the mod
  folder for manual install. The folder's name does not matter. Any other layout is refused.
- `id` in that `mod.toml` must be the installed mod's id, and `version` must equal the tag (for a preview, `version`
  and `mod_version_preview` together, as below).
- The game must accept the mod as it is: its `required_game_version` must fit the player's game, every `requires`
  entry must be installed and enabled at a version it accepts, no enabled mod may be `incompatible` with it, and no
  enabled mod that requires yours may refuse the new version. Otherwise the popup says why and leaves the installed
  version.
- `required_game_version` is optional, but set it in every release: it lets TorpediaML refuse an update the player's
  game cannot run and say why.
- A code mod whose DLLs were built against a newer game than the player has is refused either way, as its code would
  not load.
- `required_version` in the `[torpediaml]` table is optional: the lowest TorpediaML your mod runs on, written like a
  TorpediaML release tag, `0.6.0` or `0.6.0-preview.1`. A preview comes before its release, so a mod built against a
  preview names that preview.

  ```toml
  [torpediaml]
  required_version = "0.6.0"

  [torpediaml.github]
  url = "https://github.com/<owner>/<repo>"
  ```

  An update that needs a newer TorpediaML than the player has is refused, and the popup says which version it needs. A
  value that is not such a tag is refused too. TorpediaML also checks it when the game starts: a mod installed by hand
  that needs a newer TorpediaML has its code skipped, and `TorpediaML.log` says what it needs and what is running.
  Its XML still loads, so the game may disable a def that needs the code, as it does without TorpediaML.
- A code mod whose DLLs were built against a newer TorpediaML than the player has is refused on update, and has its code
  skipped when the game starts, even without `required_version`. Previews of one version cannot be told apart this
  way, so set `required_version` when you build against a preview.
- If the new version adds a `Code` folder with DLLs to a mod that had none, or names a different `url` in
  `[torpediaml.github]`, the player is told and accepts or skips the update.
- The new version replaces the installed mod folder the next time the game starts. Files written into the mod folder
  are lost; settings and the data folder in `Config\TorpediaML` are kept.

### Listing a mod in the index

The [mod index](https://github.com/TorpediaML/TorpediaML-index) lists mods with the address and the SHA-256 hash of each
release. A mod that takes its updates from it gets two things that `[torpediaml.github]` does not give:

- Several mods can be released from one repository, as each index entry names its own files. The tag and the name of the
  zip are free.
- TorpediaML installs a download only when it is the file the index lists, so a release file that was replaced later is
  refused. The hash does not say that a mod is safe.

To move a mod to the index:

1. Add `index = true` to the `[torpediaml]` table of `mod.toml`:

   ```toml
   [torpediaml]
   index = true
   ```

2. Release that version on GitHub as a zip with the layout described above.
3. List it with a pull request to the index. Its README says what the entry holds and how to add later versions.

- TorpediaML finds the entry by the mod's `id`. A mod that is not listed is not checked, and `TorpediaML.log` says so.
- With `index = true` no update is taken from `[torpediaml.github]`, even when the index cannot be reached.
- A TorpediaML from before the mod index does not read `index` and still uses `[torpediaml.github]`. Keep that table, and
  its tag and zip name, for as long as you want those players to get updates.
- Keep `[torpediaml.github]` for a second reason: when the index lists the mod in another repository than the installed
  version names there, the player is asked before the update is used. Without the table nothing tells the player that
  someone else listed your mod's id.
- Never replace the zip of a listed release. Release a new version instead.
- An update without `index = true` for a mod that had it asks the player to accept that the mod leaves the index.

### Requiring another mod

Name the mods yours needs in the game's own `requires` list at the top of `mod.toml`:

```toml
requires = ["electrical-overhaul >= 0.1.0"]
```

Add the same list to each version of your mod's entry in the mod index. The index's check compares it with `mod.toml`
and prints the text to paste when they differ.

When your mod is enabled and a mod it requires is not installed, is disabled, or is installed at a version outside the
range, TorpediaML puts that right at the start of the game. It lists the mod in the update popup with the mods that
require it, and the player agrees by checking the mod and pressing the button.

- **Not installed:** TorpediaML downloads the highest listed version that fits the range of every mod requiring it,
  checks it against the hash and size in the index, and has the game accept it as it does an update. A mod with code asks
  the player once more before it is used. At the next start the mod is installed, enabled, and listed before the mods
  that require it.
- **Disabled:** the mod is enabled and listed before the mods that require it. Nothing is downloaded.
- **At a version outside the range:** the highest listed version that fits replaces it, also when that is a lower version.
  This needs `index = true` in the installed mod, so that a mod of your own with the same id is never replaced.
- **Chains:** the mods that a downloaded version requires are read from its index entry and offered in the same popup, and
  so on down the chain. A version is passed over when a mod it requires cannot be had, for the highest version that can
  be used.
- **Declined or not possible:** when the player closes the popup without a mod listed there, or the index does not list
  it or lists no version that fits, the enabled mods that cannot load without it are disabled in the game's mod list.
  Enabling one again asks again at the next start.
- When the index cannot be reached your mod stays enabled and the next start asks again. Until the required mod is
  enabled the game does not load your mod's content and TorpediaML does not load its code.
- Only a mod that is listed in the index can be downloaded, so list a mod that others require.
- An update of a mod is offered only at a version that every enabled mod requiring it accepts.

### Notes for players whose save was made with another version

When a player loads a save made with different mods, the game opens "Mods Changed Since This Save" and lists each mod
that changed, with the version the save had and the version installed. It warns that a changed mod can break a save
and asks the player to check the notes. The note for your mod is the `version_message` key in `mod.toml`, a key of the
game itself that works with or without TorpediaML:

```toml
version = "0.2.0"
version_message = "Saves from 0.1.x still load. The small planter is removed; empty it before you update."
```

- It is a top-level key, so keep it above the `[torpediaml]` tables.
- Write it for the version you are releasing, and change it with every release: the player reads the message of the
  version they now have.
- Say what a player with an older save needs to know: whether that save still loads, what was removed or renamed and
  what happens to it in the save, anything to do before or after updating, and a newer game or mod it now needs.
- Without the key your mod is listed with its versions and no note.

### Preview releases

A preview lets players who opt in test a version before you release it, without reaching anyone else.

- Tag it `MAJOR.MINOR.PATCH-preview.N`, such as `0.3.0-preview.1`, and mark the GitHub release as a pre-release.
  `0.3.0-preview.1` comes before `0.3.0-preview.2`, which comes before `0.3.0`.
- The release file is `<mod id>-<tag>.zip`, such as `botany-0.3.0-preview.1.zip`.
- The game accepts only `MAJOR.MINOR.PATCH` as `version`, and does not load a mod whose version has a suffix. So keep
  `version` at the three numbers and add the preview number as `mod_version_preview` in the `[torpediaml]` table:

  ```toml
  version = "0.3.0"

  [torpediaml]
  mod_version_preview = 1
  required_version = "0.6.0-preview.1"

  [torpediaml.github]
  url = "https://github.com/<owner>/<repo>"
  ```

  TorpediaML reads this as `0.3.0-preview.1`, which must equal the tag. `mod_version_preview` is a bare number, not a
  string, that pairs with `version`, and belongs in the `[torpediaml]` table, above `[torpediaml.github]`. Remove it
  for the release `0.3.0`. A `preview` key in `[torpediaml]` is not read, and `TorpediaML.log` says to use
  `mod_version_preview`.
- A preview built against a preview of TorpediaML names that preview as `required_version`, as above, so a player on an
  older TorpediaML is told to update TorpediaML instead of getting a mod that cannot run.
- The game sees the preview as `0.3.0`, so `requires` and `incompatible` ranges of other mods treat it as `0.3.0`.
- Set `version_message`, described above, to say that this is a preview and what it may do to a save.
- Players without "Use preview versions of mods" never see a preview: the check reads the latest release, which GitHub
  never sets to a pre-release. Players with it on get the highest version among your recent releases and previews.

Players turn previews on in Settings > TorpediaML with "Use preview versions of TorpediaML" and "Use preview versions
of mods", after confirming a warning that previews can carry breaking changes and break saves. To go back, they untick
the option and press Apply: the popup offers the latest release even though it is older, marked go back. Going back
replaces the mod folder, so files only the preview had are gone with it, but a save made with the preview may not load
with the release. If a preview of TorpediaML fails before Settings can be reached, unzip the latest TorpediaML release
over the install, as when installing it.
