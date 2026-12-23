# 0.3.7 · TESTING · neįdiegta, gyvai nepatikrinta

**Aplinka:** Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2. Žaidimo žurnale nurodytas D3D12.

| Kas | Kur |
| --- | --- |
| Šaltiniai | `AstraF11/Cave037` |
| Shader rinkinys | `build/Cave037Builder/Build/StandaloneWindows64/out` |
| Patikros | `logs/2026-12-23-gi037` |
| Visa ataskaita | `docs/GI_0_3_7_REMEDIATION.md` |

0.3.6 šaltiniai (`AstraF11/Cave036`) ir stabili 0.3.3 versija nepakeisti.

## Kodėl 0.3.6 neveikė

1. **Mėlyna spalva.** Paletė atlaso eilutes skaičiavo nuo apačios, o žaidimas jas skaičiuoja nuo viršaus.
   - 0–13 plytelės yra vienoda mėlyna juosta (0,13 / 0,09 / 0,86).
   - Savininko žurnale ROI albedo buvo (0,1404 / 0,0938 / 0,8625). Skirtumas nuo juostos ≤ 0,013.
   - Todėl balta roboto šviesa po atspindžio virto mėlyna.
2. **Beveik juoda GI.** Šviesa buvo imama tik iš ekrane matomų paviršių.
   - Šviesos šaltiniai į tūrį nepateko.
   - Paviršiai už ekrano ar už kampo šviesos neturėjo.
   - Spinduliai, pataikę į nestebėtą paviršių, grąžino 0.
   - Žurnale buvo 31 apšviesta ląstelė iš 2 mln. ląstelių lango.

Ekspozicija ir kompozicija buvo teisingos: prognozuota ir išmatuota reikšmė sutapo santykiu 1,000. Intensyvumo didinimas šių priežasčių neišsprendžia.

## Patikros (tik neprisijungus prie žaidimo)

- **Skaitinis etalonas `GiReference`: 71/71.**
  - 43 CPU patikros:
    - balta ir spalvota šviesa ant neutralaus paviršiaus;
    - šviesa už kampo;
    - vieno bloko ir įstrižinė siena;
    - uždara ertmė;
    - ekrane nematomas apšviestas paviršius;
    - energijos balansas uždaroje patalpoje (ρ = 0,5 ir 0,8, paklaida < 0,1 %);
    - saulė ir stogelis;
    - RGB9E5;
    - atlaso orientacija;
    - HDRP šviesos formulės.
  - 28 GPU patikros. Tie patys FXC sukompiliuoti branduoliai paleisti RTX 4090 per D3D11. E_d sutampa su CPU visiems paviršiams (didžiausia santykinė paklaida 0). E_i sumos sutampa 0,1 % tikslumu. Tamsios sritys ir GPU lygiai 0.
- **Shaders.ps1: 20/20.** FXC ir DXC kompiliuoja visus 6 GI branduolius. Tiesioginės ir netiesioginės šviesos branduoliai neskaito jokios tekstūros, o kameros spalvos neskaito joks branduolys.
- **Sintetinis tankus urvo langas:** 298 575 paviršiai, 13 šviesų. Tiesioginė šviesa 0,23 ms, netiesioginė 0,59 / 1,11 / 1,57 ms su 4 / 8 / 12 spindulių. Tai ne žaidimo matavimas.
- **Valdymo centro regresija** sutampa su 0.3.6:
  - 10 grafikos testų rinkinių;
  - 30 adapterio patikrų;
  - 73 pasaulio ir paletės patikros (dabar tikrinama ir atlaso v ašis).
- **DLL:** 0 įspėjimų ir 0 klaidų.
- **Unity rinkinys:** paleistas Unity paketiniu režimu, kaip ir 0.3.4–0.3.6. Du generavimai identiški. SHA-256 `3736F41347FFF799253F423062A31D031DD896CF0F8CEF1D333D6202FA434DE4`. Yra 74 tik Vulkan įspėjimai apie galimai neinicializuotas reikšmes (0.3.6 turėjo 34). D3D įspėjimų ir shader klaidų nėra.

## Ribojimai ir likę blokuotojai

- **Gyvai nepatikrinta:** vaizdas, spalvos, stabilumas, našumas 4K raiška ir žaidimo šviesų reikšmės.
- **Tamsi uola.** Uolos albedas tik apie 0,05, todėl nuo jos atsispindi apie 5 % šviesos. Tamsiame uolos urve fiziškai teisinga GI esant 1× bus subtili. Ji stipresnė prie smėlio, sniego ir kitų šviesių paviršių. Tai ne klaida, ir dirbtinai ji nestiprinama.
- **Šviesos šaltiniai:**
  - Švytintys blokai (magma, kristalai) ir dangaus šviesa nėra šaltiniai.
  - Ploto, dėžės ir piramidės šviesos praleidžiamos.
  - Naudojamos daugiausia 32 šviesos.
- **Geometrija ir medžiagos:**
  - Blokai laikomi kubais. SmartCubes glotninimas ir dažyti blokai neatsižvelgiami.
  - Kiekvienas paviršius turi vieną reikšmę, kuri ekrane tolygiai interpoliuojama tarp gretimų paviršių.
- **Ribos ir laikas:**
  - Netiesioginės šviesos spindulio ilgis 32 blokai, langas 128 blokai.
  - Judanti šviesa tiesiogiai atnaujinama kas kadrą. Atspindys vėluoja apie 0,12 s.
  - Visas langas skaičiuojamas kas kadrą. Žaidime našumas nematuotas.

## Savininko patikra (tik gavus leidimą įdiegti)

1. Įdiegti vieną eksperimentinę kopiją vietiniame pasaulyje. Neperrašyti Workshop ir stabilios kopijos.
2. Nustatyti Normal, 1×, 32 blokus, 8 spindulius. Esamas profilis gali prisiminti 8×, todėl grąžinti 1×.
3. Prie roboto šviesos palyginti OFF → ON → OFF iš to paties taško.
   - Užsirašyti GPU eilutės Lit ir bounce reikšmes.
   - Iš žurnalo užsirašyti eilutę `lights used=…`.
   - Šviesa turi likti balta arba savo spalvos, ne mėlyna.
4. Patikrinti kampą, kurio šviesa tiesiogiai nepasiekia, vieno bloko sieną ir visiškai uždarą ertmę. Ertmė turi likti juoda.
5. Pasukti kamerą nuo apšviestos sienos ir atgal. Apšvieta turi išlikti.
6. Indirect ir Delta režimai skirti tik diagnostikai.
7. Išjungti GI ir patikrinti originalų vaizdą bei visus grafikos valdiklius.
8. Išmatuoti tą patį 60 s maršrutą 3840×2160 raiška su OFF ir ON. 60 FPS tikslas yra 16,67 ms visam kadrui.
9. Pateikti tik atrinktas PhoenixUltraGI eilutes. Player.log neviešinti.
