# 0.3.8 · TESTING · diagnostinė versija · neįdiegta, gyvai nepatikrinta

**Aplinka:** Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2. Žaidimo žurnale nurodytas D3D12.

| Kas | Kur |
| --- | --- |
| Šaltiniai | `AstraF11/Cave038` (0.3.7 šaltiniai `AstraF11/Cave037` nepakeisti) |
| Shader rinkinys | `build/Cave038Builder/Build/StandaloneWindows64/out` |
| Patikros | `logs/2026-12-23-gi038` (pradinė būsena `baseline/`, priėmimo scenos `acceptance/`, Unity `unity/`) |
| Visa ataskaita | `docs/GI_0_3_8_ALBEDO_LIGHTING.md` |

Stabili 0.3.3 ir testinės 0.3.6, 0.3.7 nepakeistos.

## Kas pakeista

- **Patikrinti pataisymai (offline):**
  - GI saulė nepriklauso nuo žaidėjo kambario ir gylio daugiklio. Ją užstoja vokseliai, o gylio taisyklė taikoma ten, kur spindulys palieka langą.
  - Saugojimo diapazonas 8,37·10⁶ lx.
  - Imtuvo albedas imamas iš HDRP GBuffer0.
  - Atspindžių albedas kalibruojamas pagal išmatuotą GBuffer0.
  - Stačiakampės šviesos įtrauktos.
- **Diagnostika:**
  - GI View režimai Direct ir Albedo.
  - Žurnalo eilutės `albedo source`, `albedo probe`, `transport albedo`, `gi sun`, `native transition`, `material`.
  - GPU eilutėje `sunFaces=` ir `saturated=`.
  - Palyginimo eilutėje `gbuffer0RGB=`, `paletteRGB=` ir `sunAdd=`.

Smulkiau: `CHANGELOG.md`.

## Patikros (offline, prieš ir po pakeitimų)

| Patikra | Prieš (0.3.7 kopija) | Po (0.3.8) |
| --- | --- | --- |
| `Shaders.ps1` (FXC ir DXC, asm taisyklės) | 20/20 | 22/22 (+ PhxGiAlbedoProbe, + kompozicijos pikselių shader) |
| Skaitinis etalonas `GiReference` (CPU + RTX 4090) | 71/71 | 114/114 |
| `Diagnose` (0.3.7 priežasties patikros) | 23/23 (0.3.7 analizė) | 23/23 |
| Priėmimo scenos `Acceptance` (naujos) | – | 21/21 |
| `CheckWorld.ps1` | 73 | 73 |
| `Regression.ps1` (Valdymo centras) | 10 rinkinių | 10 rinkinių, tie patys skaičiai |
| `ModuleTests` | 30 | 30 |
| DLL `dotnet build -c Release` | 0 įspėjimų, 0 klaidų | 0 įspėjimų, 0 klaidų |

- **Etalonas:**
  - E_d sutampa GPU ir CPU visuose paviršiuose (didžiausia santykinė paklaida 0), o E_i sumos sutampa 4 % ribose, faktiškai ≤ 0,07 %.
  - Naujos scenos: saulė 1,28·10⁶ lx be prisotinimo; 1,28·10⁸ lx prisotinimas užfiksuojamas `saturated` lauke; gylio taisyklė (1 / 0,5 / 0); durys; stačiakampė šviesa (paklaida 0,01 %).
- **Priėmimo scenos (gamybiniai branduoliai GPU, 300 kadrų):**
  - Energijos balansas uždarose patalpose, palyginti su ρ/(1−ρ): šviesios sienos 4,014 / 3,557 / 2,856 (tikslas 4,000 / 3,545 / 2,846); balta patalpa 4,006 (tikslas 4); tamsi uola 0,0418 (tikslas 0,0417).
  - Balta šviesa ant baltų sienų: visų 1110 paviršių R = G = B.
  - Sniegas ir smėlis: siena virš sniego gauna 2,2× daugiau atspindėtos šviesos nei virš smėlio. Virš smėlio atspindys šiltas (R/B 1,52), virš sniego neutralus.
  - Durys: grindys prie angos gauna 6·10⁴ lx tiesioginės saulės, o kambario gilumoje šviesa tik netiesioginė (3126 lx). Uždaras kambarys toje pačioje saulėje lygiai 0.
  - Stogelis: po juo tiesioginės saulės nėra, o netiesioginė šviesa tolygiai mažėja nuo krašto gilyn.
  - Visiškai uždara tamsi patalpa: visi paviršiai ir pikseliai lygiai 0.
  - Vaizdai: `logs/2026-12-23-gi038/acceptance/*.png`. Kiekviename paveikslėlyje keturios dalys: tiesioginė, krintanti, atspindėta GI ir galutinė.
- **Unity rinkinys:**
  - Paleistas Unity paketiniu režimu, kaip ir 0.3.4–0.3.7. Du generavimai identiški.
  - SHA-256 `24A1D496B90AC1A989A4C224D3FCA0653B1025E0811031AE4819F5F25D534844`.
  - 0 shader klaidų. 88 tik Vulkan įspėjimai „potentially uninitialized“ (0.3.7 turėjo 74). D3D įspėjimų nėra.
  - Pirmas generavimas rado Vulkan vertimo klaidą naujame zondo branduolyje. Ji ištaisyta, apie tai skaitykite ataskaitoje (5 skyrius).
  - Pakavimo skriptas dabar atmeta rinkinį, jei Unity žurnale yra „Shader error“.

## Ribojimai ir atviri klausimai

- **Gyvai nepatikrinta:** vaizdas, spalvos, našumas, stabilumas ir visos žaidimo reikšmės.
- **Saulės dydis.** Pagal dekompiliuotus numatytuosius laukus `Light.intensity` vidurdienį = 1,28·10⁸. Jei scenoje tokia reikšmė, saulės apšviesti paviršiai prisotinami ties 8,37·10⁶ lx, o jų atspindys būtų iki 15× per silpnas. Tai parodys GPU eilutės `saturated=` ir `gi sun … scalar= light=`. Patvirtinus, sprendimas yra ekspozicija padauginta saugykla (kaip HDRP), ne intensyvumo didinimas.
- **Albedas.** Ar HDRP albedas (GBuffer0) sutampa su palete, nustatys `albedo probe` eilutės. Jei žaidimas naudoja forward režimą, GBuffer0 nėra ir lieka paletė; tai rodo `albedo source`.
- **Tamsi uola** (ρ ≈ 0,04). Atspindys fiziškai ≈ 4 % tiesioginės šviesos. Tai patvirtina energijos patikra, ir tai nėra klaida.
- **Šaltiniai:**
  - Švytintys blokai nėra šaltiniai: žaidimo duomenyse emisijos nėra.
  - Dangaus šviesa nėra šaltinis.
  - Dėžės ir piramidės šviesos praleidžiamos. Daugiausia 32 šviesos.
- **Langas.** Saulė į langą (128 blokai) patenka tik per orą. Jei spindulys palieka langą giliai po žeme, saulės nėra.
- **GI išjungtas.** Žaidimo tamsėjimas prie durų ir po žeme nekeičiamas.

## Savininko patikra (tik gavus leidimą įdiegti)

1. Įdiegti vieną eksperimentinę kopiją vietiniame pasaulyje. Neperrašyti Workshop ir stabilios 0.3.3.
2. Nustatyti GI: Normal, 1×, 32 blokai, 8 spinduliai.
3. Dieną stovėti lauke 10 s. Tada lėtai įeiti pro atviras bazės duris ir sustoti 5 s už slenksčio. Išeiti ir pakartoti su GI OFF.
4. Po stogeliu arba uolos atbraila pasukti kamerą į apšviestą lauką ir atgal.
5. Perjungti GI View: Direct (ar saulės dėmė matosi pro duris), Albedo (ar spalvos atitinka blokus), Delta.
6. Patikrinti šviesią bazės sieną, smėlį ar sniegą, tamsią uolą, baltą dirbtinę šviesą ir visiškai uždarą patalpą. Uždara patalpa turi likti tamsi.
7. Išjungti GI ir patikrinti originalų vaizdą bei visus grafikos valdiklius.
8. Pateikti tik `PhoenixUltraGI` eilutes, kuriose yra: `gi sun`, `native transition`, `native follow-up`, `albedo source`, `albedo probe`, `transport albedo`, `material`, `lights used`, `gpu confirmed`, `composite measured`. Player.log neviešinti.
