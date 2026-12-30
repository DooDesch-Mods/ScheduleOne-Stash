# Stash - shared source for DooDesch's Schedule I mods

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/stash](https://support.doodesch.de/stash).

📖 **Documentation:** [docs.doodesch.de/mods/stash/](https://docs.doodesch.de/mods/stash/)

The **Stash** is the public, MIT-licensed source that several DooDesch Schedule I mods share. It exists so the
actual mod logic lives in the open - some mods (like [FullHouse](https://github.com/DooDesch-Mods/ScheduleOne-FullHouse))
are basically just this shared engine plus packaging, so without the Stash their repo would look empty.

It also has the shared build files and helpers that nearly all of my mods compile in. With them you can
[build a mod from source](#build-a-mod-from-source).

My build workspace stays private because it holds the game's DLLs. You use the ones from your own game instead.

## What's inside

| Path | What |
|------|------|
| `fullhouse/FullHouse.cs` | The FullHouse engine - raises the co-op lobby cap (Steam lobby member limit + the game's `Lobby`/`LobbyInterface`). Shared by the standalone FullHouse mod and embedded into Side Hustle. |
| `build/FullHouse.props` | One-line linked-source import so a host mod compiles the engine in. |
| `nudge/Nudge.cs` | Update check - tells the player in the console which of their mods have a newer GitHub release. |
| `build/Nudge.props` | One-line linked-source import for Nudge (also switches the check off for Thunderstore builds). |
| `build/*.props` | The other build files: version, license notice, dependency check, and one import per helper below. Each file explains itself at the top. |
| `l10n/`, `loader/`, `requirements/` | Translations, the "MelonLoader is too old" notice, and the check for missing or outdated dependencies. |
| `compat/`, `patching/` | One DLL for several game versions, and removing another mod's conflicting Harmony patch. |
| `ui/`, `avatar/`, `transition/` | In-game UI components, NPC looks, and eyes-closed screen transitions. |
| `lib/*-api/` | The single-file APIs of [Hash](https://github.com/DooDesch-Mods/ScheduleOne-Hash), [Sideload](https://github.com/DooDesch-Mods/ScheduleOne-Sideload) and [Snitch](https://github.com/DooDesch-Mods/ScheduleOne-Snitch). |
| `tools/copy-game-libs.ps1` | Copies the DLLs you need to build out of your own Schedule I install. |

The files listed in `mirrored-files.txt` are copied here from my workspace automatically. Pull requests for them are
welcome. I carry the change over by hand, because the next copy overwrites edits made here.

## Using it in a mod

A host mod adds one line to its `.csproj` (after its `<Compile Remove>` guards) and calls the engine once:

```xml
<Import Project="$(MSBuildThisFileDirectory)../Stash/build/FullHouse.props"
        Condition="Exists('$(MSBuildThisFileDirectory)../Stash/build/FullHouse.props')" />
```
```csharp
DooDesch.FullHouse.Lobbies.Install();   // early, e.g. OnInitializeMelon
```

The engine is `internal`, so several mods can each compile it in without a CS0436 clash, and a runtime
single-flight guard makes sure only one loaded copy patches.

## Nudge - "your mods are out of date"

Same two steps:

```xml
<Import Project="$(MSBuildThisFileDirectory)../Stash/build/Nudge.props"
        Condition="Exists('$(MSBuildThisFileDirectory)../Stash/build/Nudge.props')" />
```
```csharp
DooDesch.Nudge.Nudge.Watch();   // once, in OnInitializeMelon
```

It checks **every loaded mod**, not just yours. MelonLoader already knows each mod's version and download
link, so any mod that names its repo in `MelonInfo` is covered whether or not it has heard of Nudge:

```csharp
[assembly: MelonInfo(typeof(Core), "MyMod", "1.0.0", "Me", "https://github.com/me/MyMod")]
```

The newest version is the repo's latest GitHub release tag. Outdated mods get one yellow block in the
console; when everything is current it says nothing at all.

```
[Nudge] 2 mods are out of date
[Nudge]   Snitch       1.6.0 -> 1.7.0   https://github.com/DooDesch-Mods/ScheduleOne-Snitch/releases
[Nudge]   Side Hustle  2.2.3 -> 2.3.0   https://github.com/DooDesch-Mods/ScheduleOne-SideHustle/releases
```

One consumer covers a whole install - further copies detect each other and stand down. Answers are cached
in `UserData/DooDesch/Nudge.txt` for six hours, so a big mod list stays inside GitHub's anonymous rate
limit. Players switch it off with `UpdateCheck = false` under `[DooDesch]` in `MelonPreferences.cfg`.

Nudge never downloads or installs anything - it only tells you. Building with `-p:StoreBuild=thunderstore`
compiles the endpoint, the HTTP client and the parser out of the DLL entirely and leaves `Watch()` a no-op.

## Build a mod from source

You need Windows, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), and Schedule I (IL2CPP, the
normal Steam version) with MelonLoader and the mods that your mod requires. Start the game once with them.

This example builds Yesla. In an empty folder:

```powershell
git clone https://github.com/DooDesch-Mods/ScheduleOne-Stash Stash
git clone https://github.com/DooDesch-Mods/ScheduleOne-Yesla
powershell -ExecutionPolicy Bypass -File Stash/tools/copy-game-libs.ps1 -GameRoot "C:\Program Files (x86)\Steam\steamapps\common\Schedule I"
dotnet build ScheduleOne-Yesla -c Release
```

The DLL is in `ScheduleOne-Yesla/bin/Release/net6.0/`. Copy it into the game's `Mods` folder.

- The script copies DLLs from your game into `Stash/lib` and creates a folder link `Workspace` that points at `Stash`.
  The mod projects look for the shared files under that name. Your game folder is not changed.
- Run the script again after an update of the game, MelonLoader or S1API.
- Clone the Stash into a folder named `Stash`, as above. FullHouse and Side Hustle look for it there.
- Chassis builds for Mono too. Without the Mono DLLs add `-f net6.0` to the last command.
- Clipwise, PropHunt, RV Repair Van, Rollin and Snitch still compile against game version 0.4.7. They don't build
  against the current game yet.

Built something useful? Send me a pull request in the mod's repo.

## License

MIT - see [LICENSE.md](LICENSE.md). The files in `lib/*-api/` are unchanged copies and keep the license of their mod's repo,
which allows copying them unchanged. Game assets and the game's own DLLs are not included and remain the
property of TVGS.
