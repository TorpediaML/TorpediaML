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

The log also records TorpediaML's check for a newer release. When there is one, a popup offers it in the game. If
you start the game from a script that must not stop at a popup, create an empty file named `no-update` in the inner
`TorpediaML` folder, next to `TorpediaML.Loader.dll`.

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
    public void Log(string message);                          // INFO line in TorpediaML.log
    public void LogWarning(string message);                   // WARN line
    public void LogError(string message);                     // ERROR line
    public void RegisterDefTag(string tag, Type defType);     // new XML tag
}
```

### Logging

Write your mod's messages with `Log`, `LogWarning` and `LogError` instead of a log file of your own. Each line
goes to `TorpediaML.log` with the time, the level and your mod id, in order with the loader's and other mods'
lines, so a player has one file to send:

```
20:11:32.105  WARN [mymod] no bait in the trap, using the default
20:11:40.870 ERROR [mymod] could not read ...\Mods\MyMod\settings.toml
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
- Mods cannot add new save data types.
- A game update can move or rename what a patch targets. Rebuild against freshly extracted assemblies.

## The sample in this repository

`samples/HelloMod` is the mod above, built against the loader's source instead of an installed copy:

1. `dotnet build`, then extract the game assemblies into `refs` at the repository root.
2. `dotnet build samples/HelloMod`. The build copies `HelloMod.dll` into `samples/HelloMod/mod/Code`.
3. Copy `samples/HelloMod/mod` into the Mods folder as `HelloMod`.

It is not in `TorpediaML.slnx` because it needs the game's assemblies to build.

## Releasing a mod

Zip the `mod` folder, renamed to your mod's name, and tell players it needs TorpediaML.
