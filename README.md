# Phoenix Ultra GI · Advanced Graphics Control Center

A graphics menu and experimental global illumination for **FortressCraft Phoenix**, made as a native mod without extra loaders.

| Version | Status | Get it |
|---|---|---|
| **0.3.3** | **Stable**, tested in the game | [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3861377380) or [ZIP](releases/stable/v0.3.3) |
| **0.3.17** | **Experimental**, automated tests only | [ZIP](releases/testing/v0.3.17) |

> **0.3.17 warning:** its in-game appearance, 4K performance, clipboard use and menu layout have not been verified. Use 0.3.3 if you want a tested version.

## Main features

- Lighting, reflections, highlights, colours, shadows, fog and post-processing in one in-game menu (**NumPad /**)
- Original value marker and reset arrow for every setting
- Experimental: Global Illumination, Eye Adaptation, Natural Vision and Share Settings

## Documentation

- [Installation and rollback](docs/INSTALLATION.md)
- [Features and settings](docs/FEATURES.md)
- [Complete changelog](CHANGELOG.md)
- [Known issues](docs/KNOWN_ISSUES.md)
- [Compatibility with new game versions](docs/MOD_VERSION_COMPATIBILITY.md)
- [Technical reports](docs/technical) (in Lithuanian)

## Repository layout

| Path | Content |
|---|---|
| `releases/stable`, `releases/testing` | Every packaged version with SHA-256 checksums |
| `AstraF11/SpotRepair` | Source and tests of stable 0.3.3 |
| `AstraF11/Cave0317` | Source, shaders and tests of 0.3.17 |
| `AstraF11/src`, `tools/PhoenixShaderBuilder/RuntimeReference` | Shared source files |
| `tools/PhoenixLive` | Local test tool for Live Tuning |

## Build

Needs the .NET 10 SDK and an installed copy of the game. Game files are only referenced and are **not** included here.

```powershell
dotnet build AstraF11/Cave0317/src -c Release "-p:GamePath=<game folder>"
```

The GI shader bundle is inside the 0.3.17 ZIP. Rebuilding it needs Unity 6000.2.7f2 with HDRP 17.2; that builder project is not included.

## License

The project has no license file yet. Until one is added, all rights are reserved by the author.

This is an unofficial fan project. FortressCraft Phoenix belongs to its owners.
