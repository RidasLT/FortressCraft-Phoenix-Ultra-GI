# 0.3.13 · TESTING · eksperimentinė versija · neįdiegta, gyvai nepatikrinta

**Aplinka:** Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2, D3D12. Tikslas: RTX 4090, 4K, 60 FPS (gyvai nepatikrinta).

**Bazinė versija:** 0.3.12. Prieš analizę patikrinta, kad savininko įdiegti failai baitų tikslumu sutampa su `releases/testing/v0.3.12`. Savininko 0.3.12 sesijoje GI Intensity buvo 5,6–8,0 (diagnostinis stiprinimas). Ši reikšmė perkelta iš 0.3.11 nustatymų (UI 80).

| Kas | Kur |
| --- | --- |
| Šaltiniai | `AstraF11/Cave0313` (kopija iš `AstraF11/Cave0312`, ji nepakeista) |
| Shader rinkinys | `build/Cave0313Builder/Build/StandaloneWindows64/out` |
| Rinkinio SHA-256 | `CBA7B912E6B96BFF7F063EAF2141A61E3CA87529589E27A66E3D1C08474999A1` (kontraktas 0.3.13-gi, antras build identiškas) |
| Patikros | `logs/2026-12-23-gi0313`: `final/` (galutinis paleidimas), `final-attempt1/` (pirmas paleidimas, žr. žemiau), `intermediate/` (tarpiniai priėmimo paleidimai), `unity/`, `perf-filters.txt`, `SUMMARY.txt` |
| Bazinis paleidimas | `logs/2026-12-23-gi0312/final` (0.3.12 šaltiniai, nukopijuoti nepakeisti) |
| Savininko 0.3.12 sesija | `logs/2026-12-23-gi0313/live-0.3.12/gi-lines.txt` (tik GI eilutės, Player.log neviešinamas) |
| Visa ataskaita | `docs/GI_0_3_13_NATURAL_FALLOFF.md` |

## Patikros (offline, prieš ir po pakeitimų)

| Patikra | Prieš (0.3.12) | Po (0.3.13) |
| --- | --- | --- |
| `Shaders.ps1` (FXC ir DXC, asm taisyklės, bandymų programa) | 28/28 | 28/28 |
| Skaitinis etalonas `GiReference` (CPU ir RTX 4090) | 148/148 | 153/153 |
| Priėmimo scenos `Acceptance` (GPU) | 102/102 | 130/130 (nauji skyriai 15, 16, 17) |
| `Diagnose` | 23/23 | 23/23 |
| `CheckWorld.ps1` | 73 | 73 |
| `Regression.ps1` (Valdymo centras) | 10 rinkinių, 0 įspėjimų | identiški rezultatai |
| `ModuleTests` | 161 (19 senų įspėjimų) | 161 (tie patys 19) |
| DLL `dotnet build -c Release` | 0 įspėjimų, 0 klaidų | 0 įspėjimų, 0 klaidų |
| Unity rinkinio build | 0 klaidų, 132 įspėjimai | 0 klaidų, 124 įspėjimai |

- Unity įspėjimai yra tos pačios senos HLSLcc „potentially uninitialized“ rūšys. Jų sumažėjo, nes gather vėl paprastesnis.
- `final-attempt1`: `ModuleTests` rado per ilgą naują GI Softness patarimą (50 > 48 simbolių). Patarimas sutrumpintas į „Less GI noise; keeps falloff and textures“, tada visas paleidimas pakartotas (`final`).
- `SUMMARY.txt` eilutė „CheckWorld pass=1 fail=1“ yra suvestinės skripto skaičiavimo artefaktas (viena išvesties eilutė „PASS 73 synthetic world checks“). Tas pats matyti ir 0.3.12 suvestinėje. FAIL eilučių nėra.

## Ką rodo matavimai (offline, RTX 4090, ne žaidime)

- **Šviesos slopimas su atstumu** (saulės šachta su tuneliu, fakelo tunelis, 8 kadrų vidurkis). Didžiausias nuokrypis nuo 0.3.11:
  - Softness 50 %: 2,7 % / 3,3 %;
  - Stability 50 %: 0,76 % / 2,7 %;
  - Stability 100 %: 1,0 % / 2,9 %;
  - abu 50 % (numatyta): 2,2 % / 3,2 %;
  - abu 100 %: 9,6 % / 12,4 % (Softness 100 % glotninimo kreivumo poslinkis šalia šviesos).
  - 0.3.12 tipo Stability toje pačioje scenoje: gilioji šachta −14 %, tolimi galai −61…−100 %.
- **Ekrano vaizdas Normal** (natyvi + GI, 4 kadrų vidurkis): numatyta ≤ 2,2 %, abu 100 % ≤ 8,7 %.
- **Šviesa per siaurą sieną** (kampo ir tolimo krašto log santykis, palyginti su 0.3.11):
  - 0.3.12 Softness 50 %: 78,8–88,2 %;
  - 0.3.13 Softness 50 %: 98,6–103,8 %;
  - Softness 100 %: 94,6–116,9 %;
  - Stability 50 %: 97,1–99,8 %.
- **Mirgėjimas su Stability** (Softness 50 %), 0 → 50 → 100 %:
  - 8 spinduliai 7,6 → 3,2 → 1,9 %;
  - 128 spinduliai 1,18 → 0,54 → 0,38 %;
  - energija kinta < 0,08 %.
- **Reakcija į šviesos pokytį** (64 ir 128 spindulių): Stability 50 % ir 100 % tokia pati kaip 0 %, 90 % pokyčio per 21 kadrą (≈ 0,35 s esant 60 FPS).
- **Kaina tankiame lange** (298 575 paviršiai): gather nepriklauso nuo nustatymų (128 spinduliai 16,25 ms). `PhxGiSmooth` 0,22 ms (tik Stability) arba 0,385 ms (ir Softness).
- Abu 0 %: lygiai 0.3.11 (nuokrypis ≤ 0,01 %, tik RGB9E5 ir triukšmo vidurkinimo ribose).

## Kaip patikrinti (savininkui)

1. Įdiekite ZIP į `%LOCALAPPDATA%\ProjectorGames\FortressCraftPhoenix\Mods\`. Atsarginei kopijai pasilikite 0.3.12 ir 0.3.11.
2. Prieš matavimą išjunkite InferSSD ir AI darbus. Patikrinkite GPU apkrovą ir užimtą VRAM.
3. Žurnale turi būti:
   - `contract=0.3.13-gi`;
   - `Control Center 0.3.13 experimental registered`;
   - eilutė `settings … softness=…% stability=…%`.
4. **Svarbu:** GI Intensity grąžinkite į 1,0–2,0 (UI 10–20). Su 5,6–8 atšokusi šviesa uždengia natyvų tiesioginį apšvietimą ir vaizdas atrodo plokščias bet kuria versija. Exposure comp. palikite tą patį kaip lyginant su 0.3.11.
5. Toje pačioje šachtoje ir tunelyje, fiksuota kamera, 128 spinduliai, 100 %:
   - palyginkite Softness 0 / 50 / 100 % ir Stability 0 / 50 / 100 %;
   - šviesa turi būti ryški prie angos ir fakelo ir silpti gilyn, kaip 0.3.11;
   - triukšmas ir mirgėjimas turi būti mažesni, tekstūros aštrios;
   - Softness 0 % ir Stability 0 % turi atrodyti lygiai kaip 0.3.11.
6. Fakelas ir roboto šviesa:
   - įjunkite ir išjunkite fakelą, nuneškite jį kelis blokus;
   - šviesa turi persijungti taip pat greitai kaip 0.3.11 (≈ 0,3 s), be „vaiduoklių“.
7. Paeikite tuneliu, kad GI langas pasislinktų: naujai įėjusiose vietose neturi būti tamsių ar pavėluotų dėmių.
8. GI OFF turi grąžinti natyvų vaizdą. Diagnostikos vaizdai (Diagnostics → GI View) turi veikti kaip 0.3.12.
9. Patikrinkite 50 / 75 / 100 % ir 8 / 64 / 128 spindulių kadro laiką, dinaminę raišką (`GI viewport`, `mismatch`) ir sienų užtamsinimą.

## Žinomos ribos ir nežinomi dalykai

- Niekas nepatikrinta žaidime: vaizdas, FPS, `EsValid` elgesys ir pokyčio rutuliai gyvai neįrodyti.
- Savininko 0.3.12 kadras padarytas su GI Intensity 5,6–8 ir kitu natyviu rūku (`globalDepth` −16, 0.3.11 sesijoje −39). Dalį plokštumo lėmė šie nustatymai, ne tik filtrai.
- Softness 100 % šalia šviesos palieka ≈ +9–12 % kreivumo poslinkį. Numatyta 50 % duoda ≤ 3,3 %.
- Stability 100 % rodymą vėlina iki ≈ 0,84 s ten, kur nėra pokyčio rutulio (pvz. antras atšokimas už rutulio ribos).
- Labai silpni galai (< 10⁻³ piko) priklauso nuo spindulių triukšmo ir RGB9E5. Jie nevertinami ir nematomi.
