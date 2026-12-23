# 0.3.10 · TESTING · eksperimentinė versija · neįdiegta, gyvai nepatikrinta

**Aplinka:** Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2, D3D12. Tikslas: RTX 4090, 4K, 60 FPS (gyvai nepatikrinta).

**Išbandyta bazinė versija:** v0.3.9.

- Įdiegti failai sutampa su `releases/testing/v0.3.9` maišos sumomis.
- Žaidimo žurnale yra `contract=0.3.9-gi`.
- Savininkas patvirtino, kad robotų spalvota šviesa matoma, nustatymai veikia, o Albedo nuo GI nustatymų nepriklauso. Didelės apvalios dėmės liko.

| Kas | Kur |
| --- | --- |
| Šaltiniai | `AstraF11/Cave0310` (0.3.9 šaltiniai `AstraF11/Cave039` nepakeisti) |
| Shader rinkinys | `build/Cave0310Builder/Build/StandaloneWindows64/out` |
| Rinkinio SHA-256 | `96CCBFA0429CD554AD3EF7BD8100B0A5FF2B35051791E41B78D2F62F1CA0A95A` (kontraktas 0.3.10-gi, antras build identiškas) |
| Patikros | `logs/2026-12-23-gi0310`: `baseline/` prieš pakeitimus, `final/` po jų, `unity/`, `SUMMARY.txt` |
| Visa ataskaita | `docs/GI_0_3_10_ULTRA_QUALITY.md` |

## Patikros (offline, prieš ir po pakeitimų)

| Patikra | Prieš (0.3.9 kopija) | Po (0.3.10) |
| --- | --- | --- |
| `Shaders.ps1` (FXC ir DXC, asm taisyklės, bandymų programa) | 25/25 | 25/25 |
| Skaitinis etalonas `GiReference` (CPU ir RTX 4090) | 134/134 | 140/140 |
| Priėmimo scenos `Acceptance` (GPU) | 48/48 | 69/69 |
| `Diagnose` | 23/23 | 23/23 |
| `CheckWorld.ps1` | 73 | 73 |
| `Regression.ps1` (Valdymo centras) | 10 rinkinių, 0 įspėjimų | identiški rezultatai |
| `ModuleTests` | 30 (19 senų įspėjimų) | 49 (tie patys 19) |
| DLL `dotnet build -c Release` | 0 įspėjimų, 0 klaidų | 0 įspėjimų, 0 klaidų |
| Unity rinkinio build | 0 klaidų, 88 Vulkan įspėjimai | 0 klaidų, 92 įspėjimai |

Unity build turi 4 naujus įspėjimus. Tai tas pats senas Vulkan įspėjimas „potentially uninitialized PhxGiFaceAlbedo“. Dabar jis atsiranda ir `PhxGiCompare` branduolyje, nes šis naudoja tą pačią paviršiaus klasifikaciją.

## Kaip patikrinti (savininkui)

1. Įdiekite ZIP į `%LOCALAPPDATA%\ProjectorGames\FortressCraftPhoenix\Mods\` (atsarginei kopijai pasilikite 0.3.9).
2. Prieš matavimą išjunkite InferSSD ir AI darbus. Patikrinkite GPU apkrovą ir užimtą VRAM.
3. Žurnale turi būti:
   - `contract=0.3.10-gi`;
   - `Control Center 0.3.10 experimental registered`;
   - `owned bytes=... res=50% rays=8`.
4. Režime Normal palyginkite GI Quality 8, 24 ir 128. Turėtų mažėti mirgėjimas. Dėmių dydis neturėtų keistis.
5. GI Resolution 50, 75 ir 100 %:
   - žurnale turi atsirasti `gi resolution requested=... active=...`;
   - natūralus vaizdas turi likti nepakitęs;
   - pasižymėkite FPS.
6. Prie roboto palyginkite Direct, Indirect ir Delta. Jei dėmės matomos ir Albedo vaizde, jas piešia efektai po mūsų pass.
7. Išsiųskite naujas žurnalo eilutes: `lights groups`, `native fog`, `gi resolution` ir `compare ... modelToNative=`.

## Žinomi apribojimai ir neištirta

- Gyvai nepatikrinta. FPS ir GPU laikas žaidime neišmatuoti. `timing gpuFrame` ir `giPass` matavimai gyvai nepatikimi (0.3.9 žurnalas).
- 128 spinduliai tankiame lange užima apie 16 ms gather. Su jais 4K / 60 FPS tikėtina nepasiekiama.
- Didelės apvalios dėmės kyla iš 1 m vokselio paviršiaus ir 4 × 4 atkūrimo. Jos nesusijusios su ekranu ar spindulių skaičiumi. Smulkesnis vokselis būtų 8× brangesnis atmintimi. Neįgyvendinta.
- Gather branduolys nedeterministinis: du vienodi paleidimai skiriasi ~30 % E_i paviršių mažomis vertėmis. Taip buvo ir 0.3.9. Žr. ataskaitą.
- Labai lėtas EMA žingsnis (α 0,02, virš ~400 FPS) su 128 spinduliais: silpnas spalvotas atspindys gali įstrigti RGB9E5 istorijoje (+15 % šioje scenoje). 60–240 FPS ribose to nėra.
- GI pridedamas po rūko (`AfterOpaqueAndSky`). Labai tirštame rūke tolimas GI bus per ryškus. Injekcijos taškas nekeistas, gyvai nepatikrinta.
- Motion vectors, depth mip chain ir HDRP triukšmas naudos neparodė. Jie tik registruojami žurnale arba nenaudojami.

Sustota prieš savininko patikrą.
