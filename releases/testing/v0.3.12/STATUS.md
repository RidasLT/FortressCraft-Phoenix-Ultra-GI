# 0.3.12 · TESTING · eksperimentinė versija · neįdiegta, gyvai nepatikrinta

**Aplinka:** Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2, D3D12. Tikslas: RTX 4090, 4K, 60 FPS (gyvai nepatikrinta).

**Bazinė versija:** Astra v0.3.11. Prieš analizę patikrinta, kad įdiegti failai baitų tikslumu sutampa su `releases/testing/v0.3.11`. Savininko žurnale (Player.log 16:07) dinaminė raiška veikė 0.85 → 1.00 be pauzių, `mismatch=0`. Meniu atidarytas 25 kartus ir uždarytas 25 kartus, be išimčių. Patvirtinto meniu defekto nerasta.

| Kas | Kur |
| --- | --- |
| Šaltiniai | `AstraF11/Cave0312` (kopija iš `AstraF11/Cave0311`, Astra šaltiniai nepakeisti) |
| Shader rinkinys | `build/Cave0312Builder/Build/StandaloneWindows64/out` |
| Rinkinio SHA-256 | `4A5F1AFEA7A3E1C4286F097D0BC77C3ED699646F8D71E8E4B36303D566FE021C` (kontraktas 0.3.12-gi, antras build identiškas) |
| Patikros | `logs/2026-12-23-gi0312`: `baseline/` prieš pakeitimus, `final/` po jų, `unity/`, `perf-filters.txt`, `SUMMARY.txt` |
| Savininko 0.3.11 sesija | `logs/2026-12-23-gi0312/live-0.3.11/gi-lines.txt` (tik GI eilutės, Player.log neviešinamas) |
| Visa ataskaita | `docs/GI_0_3_12_NORMAL_QUALITY.md` |

## Patikros (offline, prieš ir po pakeitimų)

| Patikra | Prieš (0.3.11 kopija) | Po (0.3.12) |
| --- | --- | --- |
| `Shaders.ps1` (FXC ir DXC, asm taisyklės, bandymų programa) | 25/25 | 28/28 (naujas `PhxGiSmooth`) |
| Skaitinis etalonas `GiReference` (CPU ir RTX 4090) | 140/140 | 148/148 |
| Priėmimo scenos `Acceptance` (GPU) | 69/69 | 102/102 (naujas 14 skyrius: 33) |
| `Diagnose` | 23/23 | 23/23 |
| `CheckWorld.ps1` | 73 | 73 |
| `Regression.ps1` (Valdymo centras) | 10 rinkinių, 0 įspėjimų | identiški rezultatai |
| `ModuleTests` | 123 (19 senų įspėjimų) | 161 (tie patys 19) |
| DLL `dotnet build -c Release` | 0 įspėjimų, 0 klaidų | 0 įspėjimų, 0 klaidų |
| Unity rinkinio build | 0 klaidų, 92 Vulkan įspėjimai (0.3.10) | 0 klaidų, 132 įspėjimai |

Unity įspėjimai yra tos pačios senos HLSLcc „potentially uninitialized“ rūšys. Jų padaugėjo, nes naujas `PhxGiSmooth` naudoja tas pačias funkcijas.

Pastaba: `PhoenixShaderContract.cs` po rinkinio build gavo dvi C# konstantas saulei (`GiChangeSunAngleCos`, `GiChangeSunColour`). Shaderiai nuo jų nepriklauso: manifestas fiksuoja tik shader šaltinius, ir jie nepasikeitė. Builder kopija sinchronizuota.

## Ką rodo matavimai (offline, RTX 4090, ne žaidime)

- **Softness 50 %** roboto oloje sumažina paviršių margumą 19,5 → 12,7 % (8 spinduliai) ir laikinį triukšmą 15,6 → 8,4 %. Energija kinta 0,1–0,7 %, raudonas atspindys 0,4–3 %.
- **Stability 50 %** sumažina rodomą mirgėjimą: 8 spinduliai 6,9 → 2,7 %, 64 spinduliai 1,6 → 0,68 %, 128 spinduliai 1,05 → 0,48 %. Esant 64 ir 128 spindulių, raudonas atspindys lieka 5 % ribose.
- **Reakcijos laikas.** Fakelas įjungtas, išjungtas, pritemdytas, pakeista spalva į žalią ar perkeltas 4 m: esant 64 ir 128 spindulių 90 % pokyčio pasiekiama per tiek pat kadrų kaip su 0 % (21 kadras ≈ 0,35 s esant 60 FPS). Esant 8 spinduliams pokytis ≤ 1 kadru lėtesnis. Perkėlimas 8 spindulių režimu neišmatuojamas (pokytis mažesnis už triukšmą).
- **Kaina tankiame sintetiniame olos lange** (298 575 paviršiai, 64 šviesos ir saulė, 5 raundų mediana): gather 64 spinduliai 9,58 → 10,23 ms su Stability 50 %, 128 spinduliai 22,13 → 22,32 ms. Skirtumas neviršija sklaidos tarp raundų. `PhxGiSmooth` užtrunka 0,351 ms. FPS žaidime neišmatuotas.
- **Atmintis:** 238,3 MiB esant 4K ir 100 % (buvo 190,3 MiB; biudžetas 256 MiB).

## Kaip patikrinti (savininkui)

1. Įdiekite ZIP į `%LOCALAPPDATA%\ProjectorGames\FortressCraftPhoenix\Mods\` (atsarginei kopijai pasilikite 0.3.11).
2. Prieš matavimą išjunkite InferSSD ir AI darbus. Patikrinkite GPU apkrovą ir užimtą VRAM.
3. Žurnale turi būti:
   - `contract=0.3.12-gi`;
   - `Control Center 0.3.12 experimental registered`;
   - eilutė `settings … softness=50% stability=50%`.
4. Meniu (NumPad /):
   - GI kategorijoje nėra GI View;
   - GI Softness ir GI Stability yra po GI Resolution, kiekviena su savo atkūrimu;
   - Diagnostics kategorijos viršuje yra GI View ir „Selected view“;
   - pasirinkus Delta, GI būsena rodo „Diagnostic view Delta active (Diagnostics)“;
   - iš naujo paleidus žaidimą, vaizdas vėl Normal.
5. Toje pačioje oloje fiksuota kamera, 128 spinduliai, 100 %. Palyginkite Softness 0 / 50 / 100 % ir Stability 0 / 50 / 100 %. Tekstūros turi likti aštrios, šviesa minkštesnė, mirgėjimas mažesnis.
6. Žalias fakelas ir roboto šviesa:
   - įjunkite ir išjunkite fakelą, nuneškite jį kelis blokus;
   - šviesa turi persijungti taip pat greitai kaip 0.3.11 (≈ 0,3 s), be „vaiduoklių“;
   - žurnalo eilutėje `lights … stability changes=…` skaičiai turi augti.
7. Ryškūs balti atspindžiai:
   - perjunkite Diagnostics → GI View → Smooth (šviesu = aštrūs natyvūs atspindžiai);
   - sumažinkite Spot specular level iki 30–50 %;
   - grąžinkite Exposure comp. nuo +5 EV link +1…+2 EV;
   - jei reikia, padidinkite GI Intensity;
   - palyginkite su GI OFF.
8. GI OFF turi grąžinti natyvų vaizdą.
9. Patikrinkite 50 / 75 / 100 % ir 8 / 64 / 128 spindulių kadro laiką, dinaminę raišką (`GI viewport`, `mismatch`) ir sienų užtamsinimą.

## Žinomos ribos ir nežinomi dalykai

- Niekas nepatikrinta žaidime: Unity `SetComputeVectorArrayParam` keliui į `_PhxGiChange`, vaizdo kokybei ir FPS gyvų įrodymų nėra.
- Pokyčio rutulys aprėpia šviesos diapazoną + Trace Distance. Antras atšokimas toliau gali vėluoti iki ≈ 0,5 s (τ esant 50 %).
- Mirgantis žaidimo šviesos šaltinis savo rutulyje laiko 0.3.11 greitį. Kitur Stability veikia.
- Šviesų ir nustatymų žurnalas ribojamas (0.3.11 sesijoje sustojo ties ≈ 11000 kadru), todėl žalias fakelas nebuvo užfiksuotas. Ribos nekeistos.
- Atspindžių priežastys nustatytos iš HDRP 17.2 šaltinio ir žurnalo, ne iš ekrano matavimo. Kiekvieno šaltinio dalis savininko kadruose nežinoma.
