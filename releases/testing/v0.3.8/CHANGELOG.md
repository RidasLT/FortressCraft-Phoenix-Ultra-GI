# Advanced Graphics Control Center 0.3.8 · eksperimentinė diagnostinė GI versija

Pakeitimai, palyginti su 0.3.7. Visa ataskaita: `docs/GI_0_3_8_ALBEDO_LIGHTING.md`.

## Patikrinti pataisymai (patikrinta offline, gyvai nepatikrinta)

- **Saulė nebeslopinama pagal žaidėjo kambarį.** 0.3.7 naudojo esamą žaidimo saulės intensyvumą (`SunControl.CurrentIntensity`). Žaidimas jį nustato į 0, kai žaidėjas kambaryje (`CurrentRoomID != -1`), ir daugina iš gylio daugiklio `mrLerpedDepth`. Todėl GI saulės neturėjo prie durų, po stogeliais ir pastatų viduje.
  - 0.3.8 GI pernešimui imama ta pati žaidimo saulės formulė be kambario ir gylio daugiklių: `Lerp(Twilight, Midday, SunAngle) × IntensityScalar × lightDimmer`.
  - Saulė pasiekia paviršių tik per orą, tikrinant vokselių spinduliu. Sienos, stogai ir uola jos nepraleidžia.
  - Ten, kur spindulys palieka langą, taikoma žaidimo gylio taisyklė `clamp((DepthAt(y) − 16) / 16 + 2, 0, 1)`. Giliai po žeme saulės nėra.
  - Kompozicija grąžina tik tą saulės dalį, kurią žaidimas nuslopino: `1 − native / unsuppressed`. Ji dauginama iš paviršiaus saulės matomumo, todėl lauke, kur žaidimo saulė veikia, niekas nepridedama.
  - Ambientas, ekspozicija ir saulė patalpose globaliai nekeičiami.
- **Apšvietos saugojimo diapazonas.** Paviršių talpyklos (RGB9E5) saugo apšvietą × 1/128. Riba yra 8,37·10⁶ lx vietoj 65 408 lx. Silpniausia GI apšvieta, išmatuota gyvai 0.3.7 versijoje (≈ 0,003 lx), saugoma 1 % tikslumu.
  - Fizinė dienos saulė (≈ 1,3·10⁵ lx) telpa su didele atsarga.
  - **Atviras klausimas:** pagal dekompiliuotus `SunControl` numatytuosius laukus vidurdienį `Light.intensity` = 128000 × `IntensityScalar` 1000 = 1,28·10⁸. Scenos reikšmė gyvai dar nematyta.
  - Jei saulė tokia stipri, saulės apšviesti paviršiai prisotinami ties 8,37·10⁶ lx. Tada jų atspindys būtų iki 15 kartų per silpnas.
  - Tai matyti GPU eilutės lauke `saturated=` ir `gi sun` eilutėje (`scalar=`, `light=`, `unsuppressed=`).
- **Imtuvo albedas iš HDRP GBuffer0.** Deferred režime kompozicija kiekvienam pikseliui ima tą pačią difuzinę spalvą, kurią naudoja HDRP apšvietimas (`sssBuffer`, R8G8B8A8_SRGB). Paletė naudojama tik tada, kai GBuffer0 nepasiekiamas.
- **Atspindžių albedas.** Albedo zondas kas 120 GI kadrų kaupia GBuffer0 spalvą kiekvienam paletės įrašui. Įrašui surinkus ≥ 2048 pikselių, atspindžių albedas pakeičiamas išmatuota HDRP reikšme.
- **Stačiakampės ploto šviesos** (HDRP Rectangle) dabar yra šaltiniai: I = L × plotis × aukštis, šviečia tik į priekį. Anksčiau jos buvo praleidžiamos.

## Diagnostikos priedai

- GI View nustatymas turi 5 režimus: Normal, Indirect, Delta, **Direct** (rodo tiesioginę apšvietą E_d vietoje E_i) ir **Albedo** (rodo imtuvo albedą).
- Naujos žurnalo eilutės (atskiras 420 eilučių limitas):
  - `albedo source …`: ar naudojamas GBuffer0 ir kodėl;
  - `albedo probe …` ir `transport albedo …`: HDRP ir paletės albedo palyginimas pagal blokus;
  - `gi sun …`: žaidimo saulės tikslas, esama ir neslopinta reikšmė, nuslopinta dalis ir dangaus parametrai;
  - `native transition …` ir `native follow-up …`: kambarys, oro šliuzas, gylis, uždarumas, saulė ir ekspozicija perėjimo metu bei po 0,5, 1,5 ir 3 s;
  - `material …`: reljefo medžiagų shader, raktažodžiai ir savybės.
- GPU eilutėje yra `sunFaces=` (saulės apšviesti paviršiai) ir `saturated=` (paviršiai virš pusės saugojimo ribos).
- Kompozicijos palyginimo eilutėje yra `gbuffer0RGB=`, `paletteRGB=`, `sunAdd=`, `sunPx=` ir `sunFactor=`: tų pačių pikselių HDRP ir paletės albedas bei grąžintos saulės dalis.

## Nepakeista

- Meniu, NumPad / klavišai, nustatymai, visi grafikos valdikliai, GI kategorija, 8× riba, stabili 0.3.3.
- Pasaulio erdvės vokselių architektūra (128³ langas, E_d / E_i paviršiams).

## Neišspręsta

- Švytintys blokai nėra šaltiniai: žaidimo duomenyse emisijos nėra.
- Dangaus (ambiento) šviesa nėra GI šaltinis.
- Kai GI išjungtas, tamsėjimas prie durų lieka, nes tai žaidimo elgsena.
- Gyvai neišmatuota: tikrasis HDRP albedas, saulės dydis (žr. saugojimo diapazoną), `litShaderMode`.
