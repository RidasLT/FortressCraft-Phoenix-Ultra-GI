# 0.3.9 · TESTING · eksperimentinė versija · neįdiegta, gyvai nepatikrinta

**Aplinka:** Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2, D3D12. Tikslas: RTX 4090, 4K, 60 FPS (gyvai nepatikrinta).

**Išbandyta bazinė versija:** v0.3.8.
- Įdiegti failai sutampa su `releases/testing/v0.3.8` maišos sumomis.
- Žaidimo žurnale `contract=0.3.8-gi` ir „Control Center 0.3.8 experimental registered“.

| Kas | Kur |
| --- | --- |
| Šaltiniai | `AstraF11/Cave039` (0.3.8 šaltiniai `AstraF11/Cave038` nepakeisti) |
| Shader rinkinys | `build/Cave039Builder/Build/StandaloneWindows64/out` |
| Rinkinio SHA-256 | `C0FAAF0BB7A722AC4270F325F5ECF7E4CDC9A1E6498943F19DFB9EE50174F81D` (kontraktas 0.3.9-gi, antras build identiškas) |
| Patikros | `logs/2026-12-23-gi039` (`baseline/` prieš pakeitimus, `final/` po jų, `unity/`, `dxbc-0.3.8/` palyginimui) |
| Visa ataskaita | `docs/GI_0_3_9_QUALITY_STABILITY.md` |

## Patikros (offline, prieš ir po pakeitimų)

| Patikra | Prieš (0.3.8 kopija) | Po (0.3.9) |
| --- | --- | --- |
| `Shaders.ps1` (FXC ir DXC, asm taisyklės, bandymų programa) | 24/24 | 25/25 (+ kompozicijos viršūnių shader) |
| Skaitinis etalonas `GiReference` (CPU + RTX 4090) | 114/114 | 134/134 |
| Priėmimo scenos `Acceptance` (GPU) | 21/21 | 48/48 |
| `Diagnose` | 23/23 | 23/23 |
| `CheckWorld.ps1` | 73 | 73 |
| `Regression.ps1` (Valdymo centras) | 10 rinkinių, 0 įspėjimų | identiški rezultatai |
| `ModuleTests` | 30 (19 senų įspėjimų) | 30 (tie patys 19) |
| DLL `dotnet build -c Release` | 0 įspėjimų, 0 klaidų | 0 įspėjimų, 0 klaidų |
| Unity rinkinio build | 0 klaidų, 88 Vulkan įspėjimai | 0 klaidų, 88 (tie patys) |

## Pagrindiniai skaičiai

Roboto raudonos šviesos scena, 0.3.8 → 0.3.9:
- sienos paviršius šalia šviesos 1144 → 121 lx (tiksli vertė 122,9 lx);
- raudonas atspindžio perteklius sumažėjo 4,9× (didžiausias paviršius 11,5 → 1,27 lx);
- raudona dėmė ekrane (Indirect 8×) sumažėjo 5,5×;
- mirgėjimas (Indirect 8×, santykinis RMS per 37 kadrus) 30,4 % → 7,1 %.

## Žinomi apribojimai ir neištirta

- Gyvai nepatikrinta. FPS ir GPU kadro laikas žaidime neišmatuoti. GI išjungus kadro laikas niekada nematuotas.
- Žaidimas pats perjungia savo šviesas pagal žvilgsnio kryptį ir kambarį (`PointLightPool`). GI tai seka su ~0,12 s glodinimu (τ nekeista).
- Likęs triukšmas ryškiose mažose šviesose: ~7 % Indirect 8× vaizde (sintetinė scena).
- Saulė prie durų patikrinta offline. Gyvai turi būti išbandyta paviršiuje, ne urve.
- HDRP auto-ekspozicija lauke gali sumažinti matomą GI Intensity efektą. Tai ne grandinės klaida.

Sustota prieš savininko patikrą.
