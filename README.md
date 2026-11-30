# Threads of Fate

## Build

Needs the .NET SDK and Mount & Blade II: Bannerlord (built against v1.5.7).

```
dotnet build -c Release
```

The build writes the mod straight into the game: `Modules\ThreadsOfFate\SubModule.xml` and `Modules\ThreadsOfFate\bin\Win64_Shipping_Client\ThreadsOfFate.dll`. The game folder defaults to `D:\SteamLibrary\steamapps\common\Mount & Blade II Bannerlord`; for another install, run `dotnet build -c Release -p:GameFolder="<path>"`.

## Run

Enable Threads of Fate in the launcher. It needs only the game's own campaign modules for now. When the code starts patching the game, it will depend on the **Bannerlord.Harmony** module, pinned to a version.

## Layout

| Path | What |
|---|---|
| `src/ThreadsOfFate/` | The C# project. `SubModule.cs` is the entry point. |
| `module/SubModule.xml` | The module manifest, copied to the game on build. |
| `module/ModuleData/fates/` | Fate cards (XML), copied to the game on build and read at campaign start. |
| `src/ThreadsOfFate/Fates/` | Fate cards, the loader, fate state and its save format, and the lifecycle rules (no game calls). |
| `src/ThreadsOfFate/Engine/` | The game side: references, conditions, and casting roles. `FateCampaignBehavior.cs` runs it all. |
| `module/ModuleData/module_strings.xml` | Text for the campaign option. |
| `docs/` | The design spec and notes on the game's code. |
