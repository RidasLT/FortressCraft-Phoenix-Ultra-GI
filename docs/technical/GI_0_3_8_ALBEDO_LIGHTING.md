# Phoenix Ultra GI 0.3.8 · HDRP albedas ir žaidimo apšvietimas

**Data:** 2026-12-23. **Vykdė:** Claude.

**Būsena:** paruoštas vienas eksperimentinis diagnostinis paketas:

`E:\AI-Projects\FortressCraft-Phoenix-Ultra-GI\releases\testing\v0.3.8\Phoenix-Graphics-GI-0.3.8.zip`

SHA-256 `168E9B91222E0281E45E48F2CA9034A057DF0E2E0311604E371C5266CF8B7573`.

Niekas neįdiegta ir nepaleista: nei žaidimas, nei Steam. Unity naudotas tik paketiniu režimu shader rinkiniui sukurti, kaip ir anksčiau. Darbas sustabdytas prieš savininko patikrą.

**Įrodymai:** `logs/2026-12-23-gi038/`

| Failas | Turinys |
|---|---|
| `baseline/BASELINE.md` | Patikros prieš pakeitimus (nepakeista 0.3.7 kopija) |
| `shaders.txt`, `reference.txt` | Shader patikros 22/22, skaitinis etalonas 114/114 |
| `diagnose/diagnose-0.3.8.txt` | 0.3.7 priežasties patikros naujais branduoliais, 23/23 |
| `acceptance/acceptance.txt`, `acceptance/*.png` | Priėmimo scenos, 21/21, ir jų vaizdai |
| `unity/unity-final.log` | Galutinis Unity generavimas: 0 shader klaidų |
| `unity/unity-attempt*.log`, `unity/bisect-vulkan.log` | Vulkan klaidos paieška (5 skyrius) |

Įrodymų rūšys žymimos taip:
- **[šaltinis]**: dekompiliuotas žaidimo kodas (`Assembly-CSharp`, laikomas tik laikinajame aplanke) arba HDRP 17.2 šaltinis;
- **[GPU]**: gamybiniai branduoliai offline RTX 4090 per `GpuHarness.exe`;
- **[CPU]**: CPU etalonas, tiksli branduolių kopija;
- **[gyva]**: savininko 0.3.7 sesijos žurnalas;
- **[išvada]**: apskaičiuota iš šių duomenų su nurodyta prielaida.

## 1. Išvados

1. **GI pernešimas fiziškai teisingas, kai albedas duotas [GPU].** Uždarose patalpose atspindėtos ir tiesioginės šviesos santykis atitinka energijos balansą ρ/(1−ρ):
   - ρ = 0,8: 4,006 (tikslas 4,000);
   - šviesi bazės siena: 4,014 / 3,557 / 2,856 (tikslas 4,000 / 3,545 / 2,846);
   - tamsi uola, ρ ≈ 0,04: 0,0418 (tikslas 0,0417).

   Tai patvirtina vienetus (lx → ρE/π), difuzinio BRDF normavimą ir imtuvo albedo taikymą.
2. **Ar paletė atitinka tikrąjį HDRP albedą, offline nustatyti negalima [šaltinis].** HDRP apšviečia GBuffer0 spalvą. Phoenix reljefo shader grafas gali dauginti tekstūrą iš savo daugiklių, o dažyti blokai turi viršūnių spalvą. 0.3.7 šių daugiklių nematė.
   - 0.3.8 imtuvo albedą ima tiesiai iš GBuffer0.
   - Zondas palygina GBuffer0 su palete kiekvienam blokui ir pagal išmatuotą reikšmę pataiso atspindžių albedą.

   Neatitikimo dydį parodys savininko žurnalas.
3. **Tamsėjimas prie durų yra žaidimo elgsena, kurią 0.3.7 GI pakartojo [šaltinis].**
   - Kai žaidėjas kambaryje, `SunControl` saulės tikslą nustato į 0. Po žeme jis dar dauginamas iš gylio daugiklio.
   - 0.3.7 GI naudojo tą patį jau nuslopintą intensyvumą, todėl saulės neturėjo.
   - 0.3.8 saulę perneša nepriklausomai nuo kambario. Ją užstoja vokseliai, o ten, kur spindulys palieka langą, taikoma žaidimo gylio taisyklė.
   - Kompozicija grąžina tik nuslopintą dalį ir tik ten, kur saulė iš tiesų pasiekia paviršių.
   - Ambientas ir ekspozicija nekeičiami.
4. **Švytinčių blokų emisijos duomenų žaidime nėra [šaltinis].** Jie neįtraukti, nes dirbtinė šviesa nepridedama. Stačiakampės HDRP šviesos dabar įtrauktos. ARTHER robotų šviesos jau buvo dinaminės.
5. **Atviras klausimas: saulės dydis [šaltinis + išvada].** Dekompiliuoti numatytieji laukai vidurdienį duoda `Light.intensity` = 1,28·10⁸. Scenos reikšmė niekada nebuvo išmatuota.
   - Jei ji tokia, saulės apšviesti paviršiai prisotinami ties 8,37·10⁶ lx, ir jų atspindys būtų iki 15× per silpnas.
   - GPU tai užfiksuoja `saturated=` lauke, ir tai patikrinta [GPU].
   - Sprendimas, jei pasitvirtins, yra ekspozicija padauginta saugykla, ne stiprinimas.

## 2. 1 prioritetas: tikrasis HDRP albedas

### 2.1 Kaip HDRP skaičiuoja difuzinį atspindį [šaltinis]

- **GBuffer0.** HDRP 17.2 `Lit.hlsl` (`EncodeIntoGBuffer`) rašo `outGBuffer0.rgb = diffuseColor`, kur `diffuseColor = ComputeDiffuseColor(baseColor, metallic) = baseColor × (1 − metallic)`. Tai būtent ta spalva, kurią deferred apšvietimas daugina iš apšvietos.
- **Formatas.** Deferred režime GBuffer0 yra `sssBuffer` (`CreateSSSBuffer`): R8G8B8A8_SRGB, Texture2DArray. Skaitant iš sRGB tekstūros gaunama linijinė reikšmė. Todėl ir HDRP, ir GI dirba su linijiniu albedu.
- **BRDF.** Disney difuzinis BRDF HDRP normuotas kaip Lambert (`INV_PI × DisneyDiffuseNoPI`). Lambert ρ/π, naudojamas GI, atitinka tą patį normavimą.
- **Šviesos.** `diffuseDimmer = distanceFade × (affectDiffuse ? lightDimmer : 0)`. Kryptinės šviesos vienetai yra liuksai, taškinės ir prožektorių šviesos – kandelos, stačiakampės – nitai (I = L × plotis × aukštis, šviečia tik į priekį).
- **Ekspozicija.** Ekspozicija taikoma po apšvietimo. GI kompozicija daugina iš to paties `_ExposureTexture` daugiklio. Gyvai 0.3.7 versijoje išmatuotas ir prognozuotas pokytis sutapo santykiu 1,000 [gyva].
- **Prieiga iš mod.** `CustomPassContext.sssBuffer` yra `internal readonly`, todėl 0.3.8 jį skaito per refleksiją tik skaitymui. Buferis priimamas tik tada, kai `litShaderMode == Deferred`, formatas R8G8B8A8_SRGB, vienas sluoksnis, be MSAA ir pakankamo dydžio. Kitaip naudojama paletė, o priežastis įrašoma į žurnalą (`albedo source`).

### 2.2 Phoenix reljefo medžiaga [šaltinis]

- **Medžiagos.** Reljefo blokai piešiami `segmentMaterial` medžiaga su shader „Shader Graphs/Phoenix Terrain Shader“. Kitos medžiagos: lava, coldCreep, softResin, hardResin, obsidian, armouredResin ir twoSidedTerrain.
- **Shader grafas.** Grafas sukompiliuotas žaidimo rinkinyje, todėl jo daugikliai (tint, detail, AO) offline nematomi. 0.3.8 aktyvacijos metu įrašo kiekvienos medžiagos shader, praėjimus, raktažodžius ir visas savybes (`material …`). Neįkeltos medžiagos neįkeliamos.
- **Dažyti blokai.** Dažytų blokų spalva yra viršūnių spalva (`PlayerPainter.FromValue`). Paletė jos nemato, o GBuffer0 mato.
- **Biomų spalva.** `AutoBiomeColourControl` keičia tik savo atvaizdavimo objekto `_TintColor` ir reljefo medžiagos neliečia.

### 2.3 Paletė ir jos patikra

- **Kas yra paletė.** 0.3.7 paletė yra kiekvieno bloko atlaso plytelės vidurkis viršui, šonui ir apačiai. Pavyzdžiai: uola (0,054 / 0,044 / 0,035), smėlis (0,40 / 0,26 / 0,087), sniegas (0,78 / 0,87 / 0,92).
- **Kada ji fizinis atspindys.** Tik jei grafas atlaso tekselį perduoda kaip `baseColor` be daugiklio, o metallic = 0. To offline patvirtinti negalima.
- **Linijinis ar sRGB.** Ar atlasas skaitomas kaip sRGB (linijinė reikšmė) priklauso nuo tekstūros importo vėliavos. Vienoje `transport albedo` eilutėje matysis paletė ir HDRP reikšmė, todėl gama klaida bus akivaizdi. Klaidingai linearizuota uola būtų apie 0,2–0,25 vietoj 0,05.
- **Zondas.** `PhxGiAlbedoProbe` kas 120 GI kadrų kas 8-tą pikselį klasifikuoja paviršių taip pat, kaip kompozicija, ir prideda GBuffer0 spalvą prie bloko įrašo.
  - CPU kaupia sumas.
  - Įrašui surinkus ≥ 2048 pikselių, atspindžių albedas pakeičiamas išmatuotu.
  - Žurnale `albedo probe …` rodo 12 dažniausių blokų (HDRP prieš paletę, viršus / šonas / apačia), o `transport albedo …` – kiekvieną pakeitimą.
- **Ar rasta tikra neatitiktis.** Kode – taip. 0.3.7 imtuvo albedas buvo paletė, o ne spalva, kurią apšviečia HDRP. Nesutampa bent dažyti blokai ir visi grafo daugikliai. 0.3.8 tai ištaiso. Kiek tai keičia vaizdą, nustatys gyvas žurnalas.

### 2.4 Diagnostiniai režimai

- **GI View Albedo:** rodo imtuvo albedą (GBuffer0 arba paletę), be apšvietos.
- **GI View Direct:** rodo E_d vietoje E_i. Matosi, kur GI mato tiesioginę šviesą, taip pat ir grąžintą saulę.
- **Palyginimo eilutė:** tų pačių pikselių `gbuffer0RGB=` ir `paletteRGB=`.

## 3. 2 prioritetas: staigi tamsa prie durų ir po atbrailomis

### 3.1 Žaidimo mechanizmas [šaltinis]

- **`SunControl`:**
  - `SunAngle = 4·fold(tod) − 1`; diena yra tada, kai SunAngle > 0.
  - `Target = Lerp(Twilight 32000, Midday 128000, SunAngle)` (naktį `Lerp(Twilight, Midnight −32000, −SunAngle)`).
  - Tikslas dauginamas iš `SurvivalAtmospherics.mrLerpedDepth`.
  - **Jei `CurrentRoomID != −1`, tikslas 0.**
  - `CurrentIntensity = Lerp(Current, Target × IntensityScalar, dt)`, `mLight.intensity = CurrentIntensity`. Šviesa išjungiama, kai ≤ 1.
- **`SurvivalAtmospherics`:**
  - Gylio daugiklis `clamp((GlobalDepth − 16) / 16 + 2, 0, 1)`.
  - Jis lygus 0 centriniame kambaryje (|x|, |z| < 17), kambaryje ir oro šliuze, atsisukus į vidų. Jį dar keičia `EnclosedFactor`.
  - Daugiklis artėja greičiu 5/s. Nuo jo priklauso dangaus ekspozicija, kompensacija, atspindžių intensyvumas ir biomo ryškumas.
- **Išvada.** Įžengus į kambarį, saulės tikslas iškart tampa 0, o intensyvumas krenta per ~1 s. Ekspozicijos kompensacija keičiasi lėtai (0,1/s), todėl vaizdas staiga patamsėja. Tai žaidimo elgsena, ne GI klaida.

### 3.2 GI vaidmuo

- **0.3.7.** Naudojo `Light.intensity`, todėl kambaryje ir po žeme saulės GI neturėjo. 0.3.7 gyvame žurnale saulė visą laiką buvo 0 (`room=-1`, gylio daugiklis ≈ 0, žaidėjas po žeme) [gyva].
- **Priežastis.** Tamsą sukelia žaidimas, o GI jos negalėjo kompensuoti, nes naudojo jau nuslopintą reikšmę. Vadinasi, prisideda abu.

### 3.3 0.3.8 sprendimas [CPU, GPU]

- **Neslopinta saulė.** Pernešimui naudojama žaidimo formulė be kambario ir gylio daugiklių: `max(0, Target) × IntensityScalar × lightDimmer`, su šviesos spalva ir temperatūra.
- **Matomumas.** Kiekvienam paviršiui (Direct branduolyje) ir kiekvienam trace tekseliui vokselių DDA spindulys eina saulės link.
  - Siena, stogas ar uola duoda 0.
  - Jei spindulys palieka langą per orą, taikoma žaidimo gylio taisyklė to aukščio, kuriame jis išeina: `saturate((exitY + x) / 16 + 2)`. Giliai po žeme saulės nėra.
- **Kompozicija.** Pridedama tik `albedo × sunRgb × (1 − native / unsuppressed) × sunFactor / π × min(intensity, 1) × ekspozicija`.
  - Lauke, kur žaidimo saulė veikia, `native = unsuppressed`, ir niekas nepridedama.
  - Kambaryje pridedama tik tai, ką saulė pro angą tikrai apšviečia.
- **Ko nedaroma.** Ambientas, ekspozicija ir saulė patalpose globaliai nekeičiami. GI OFF režime žaidimas nepakeistas.
- **Patikra.** Etalone ir priėmimo scenose: grindys prie durų gauna E·cosθ (6·10⁴ lx); kambario gilumoje tiesioginės saulės nėra, bet yra atspindys; lubos šešėlyje; uždaras kambarys toje pačioje saulėje lygiai 0; gylio taisyklė duoda 1 / 0,5 / 0 [CPU, GPU].

### 3.4 Ką parodys žurnalas

- `native transition #… room=… airlock=… lerpedDepth=… enclosed=… skyExposure=… compensation=… | sun … target= current= light= unsuppressed= missing= | gi exposure= roiBefore= roiSun=` įrašoma perėjimo metu ir po 0,5, 1,5 ir 3 s.
- Iš šių eilučių bus matyti, kiek tamsėjimo sukelia saulės tikslas, gylio daugiklis ir ekspozicijos kompensacija, ir kiek grąžina GI (`roiSun`).

## 4. 3 prioritetas: trūkstami šaltiniai

- **Švytintys blokai [šaltinis].** `TerrainDataEntry` turi tik Key ir Name, emisijos laukų nėra. Ar reljefo grafas turi emisiją, parodys `material …` savybių sąrašas. Kol nėra žaidimo duomenų, šviesa nepridedama.
- **Ploto šviesos [šaltinis, CPU, GPU].** HDRP stačiakampė šviesa įtraukta kaip vienpusis Lambert spinduolis, I = L × plotis × aukštis. Ant ašies E = L·w·h/d² (paklaida 0,01 %), už spinduolio 0. Vamzdžio, disko, dėžės ir piramidės šviesos praleidžiamos ir išvardijamos žurnale (`lights skipped [...]`).
- **Dinaminės šviesos.** ARTHER robotų ir kitos `Light` šviesos perskaitomos kas 0,5 s, o jų padėtis ir intensyvumas kas kadrą. Žaidimo saulė dabar tvarkoma atskirai ir pirmoji (`gi sun`).

## 5. Vulkan vertimo klaida, rasta generuojant rinkinį

- **Simptomas.** Pirmas Unity generavimas baigėsi sėkmingai, bet žurnale buvo 8 klaidos „glslang: 'value' : unknown swizzle selection“ naujame `PhxGiAlbedoProbe` branduolyje (Vulkan). D3D variantai buvo be klaidų. Rinkinio kūrėjas tikrina tik D3D, todėl klaidos nesustabdė.
- **Atmestos hipotezės.** Dvi nepasitvirtino ir buvo atšauktos:
  - 3 elementų bendroji atmintis;
  - konstantos naudojimas atominei operacijai.
- **Bisekcija.** Vienu Unity paleidimu sukurti 7 branduolio variantai be vienos dalies. Klaida dingo tik pašalinus keturias atomines operacijas su `RWByteAddressBuffer`.
- **Pataisymas.** Zondo buferis pakeistas į `RWStructuredBuffer<uint>`, kaip esamas veikiantis `_PhxStats`. Galutiniame generavime 0 klaidų.
- **Apsaugos.** `Shaders.ps1` tikrina, kad zondas rašo struktūrinį buferį, o `Package.py` atmeta rinkinį, jei Unity žurnale yra „Shader error“.
- **Generavimo komanda.** Paketinis režimas `-nographics` nekompiliuoja compute branduolių. Naudojama ta pati komanda kaip 0.3.7: `-batchmode -force-d3d11`.

## 6. 4 prioritetas: priėmimo scenos [GPU]

Gamybiniai branduoliai, 8 spinduliai, 32 blokai, 300 kadrų, gamybinis kaupimas. Kiekviename paveikslėlyje (`logs/2026-12-23-gi038/acceptance/`) yra keturios dalys su ta pačia ekspozicija:
- kairėje viršuje tiesioginė ρE_d/π;
- dešinėje viršuje krintanti E_i/π;
- kairėje apačioje atspindėta GI ρE_i/π;
- dešinėje apačioje galutinė.

Vaizdai sukurti iš GPU paviršių duomenų CPU kopija trace interpoliacijos. Tai ne HDRP kadras.

| Scena | Rezultatas | GI dalis galutiniame |
|---|---|---|
| Šviesi bazės siena, balta šviesa | Energija ρ/(1−ρ) visuose kanaluose ≤ 0,4 % | 84 % |
| Balta šviesa, baltos sienos | Visi 1110 paviršių R = G = B, energija 4,006 / 4 | 82 % |
| Smėlis ir sniegas, 10⁵ lx saulė | Siena virš sniego / virš smėlio 2,2×, šiltas atspalvis virš smėlio (R/B 1,52) | 19 % |
| Tamsi uola ρ ≈ 0,04 | Energija 0,0418 / 0,0417 | 6 % |
| Durys, apšviestas laukas | Dėmė 6·10⁴ lx, gilumoje 3126 lx tik atspindžiu, uždaras kambarys 0 | 80 % |
| Atbraila | Po ja tiesioginės nėra, atspindys mažėja nuo krašto gilyn | 16 % |
| Visiškai uždara patalpa | Visi paviršiai ir pikseliai lygiai 0 | 0 % |

- **Tamsi uola.** 6 % GI dalis rodo, kad tamsioje uoloje GI fiziškai negali būti ryški. Ryškesnė GI ten pažeistų energijos balansą.
- **Durys.** Šioje scenoje 80 % to, ką žaidėjas mato kambaryje, sudaro saulės atspindys nuo apšviestos dėmės. 0.3.7 jo neturėjo.

## 7. Neišspręsta ir rizikos

1. **Saulės dydis** (1 skyriaus 5 punktas). Jei `saturated > 0`, kitas žingsnis yra ekspozicija padauginta saugykla, kaip HDRP pre-exposure.
2. **Forward režimas.** Jei `albedo source` rodo „palette (lit shader mode Forward)“, GBuffer0 nėra ir lieka paletė. Zondas tada neveikia.
3. **Našumas nematuotas.** Saulės matomumo spindulys pridėtas kiekvienam trace tekseliui (iki 384 žingsnių), bet tik kai grąžinama saulė. Zondas veikia kas 120 kadrų.
4. **Dangaus šviesa ir švytintys blokai** nėra šaltiniai.
5. **Langas 128 blokai.** Saulė patenka tik pro orą lango ribose.
6. **Kalibravimas.** Atspindžių albedas kalibruojamas tik ekrane matomiems blokams. Kiti blokai lieka su palete, kol jų nepamatys kamera.

## 8. Savininko patikra (tik gavus leidimą įdiegti)

1. Įdiegti vieną eksperimentinę kopiją vietiniame pasaulyje. Neperrašyti Workshop ir stabilios 0.3.3.
2. Nustatyti GI: Normal, 1×, 32 blokai, 8 spinduliai.
3. Dieną stovėti lauke 10 s, lėtai įeiti pro atviras bazės duris, sustoti 5 s. Pakartoti su GI OFF.
4. Po atbraila pasukti kamerą į apšviestą lauką ir atgal.
5. GI View: Direct (saulės dėmė pro duris), Albedo (spalvos), Delta.
6. Patikrinti šviesią sieną, smėlį ar sniegą, tamsią uolą, baltą dirbtinę šviesą ir uždarą patalpą. Uždara patalpa turi likti tamsi.
7. Išjungti GI ir patikrinti originalų vaizdą bei visus grafikos valdiklius.
8. Pateikti tik `PhoenixUltraGI` eilutes, kuriose yra: `gi sun`, `native transition`, `native follow-up`, `albedo source`, `albedo probe`, `transport albedo`, `material`, `lights used`, `gpu confirmed`, `composite measured`. Player.log neviešinti.

**Kaip skaityti rezultatus:**

| Žurnalas | Jei | Tada |
|---|---|---|
| `albedo source` | „HDRP GBuffer0 litShaderMode=Deferred …“ | Imtuvo albedas yra HDRP |
| `albedo source` | „palette (lit shader mode Forward)“ ar kita priežastis | Lieka paletė, reikia kito albedo šaltinio |
| `transport albedo` | HDRP ≈ paletė | Paletė yra fizinis atspindys |
| `transport albedo` | HDRP ≫ paletė (pvz., uola 0,2) | Paletė buvo per tamsi, 0.3.8 tai jau taiso |
| `gi sun` | `scalar=1000 light≈1.28e8` | Saulė viršija saugyklą, žr. `saturated=` |
| GPU eilutė | `saturated=0` | Saugojimo diapazonas pakankamas |
| `native transition` | `room≠-1`, `missing=1`, `roiSun>0` | GI grąžina saulę kambaryje |
