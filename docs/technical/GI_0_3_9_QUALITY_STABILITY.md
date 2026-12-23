# Phoenix Ultra GI 0.3.9 · apšvietimo kokybė ir stabilumas

**Data:** 2026-12-23. **Vykdė:** Claude. **Užduotis:** „Lighting Quality and Stability“, prižiūrėtojo verdiktas 0.3.8 versijai: PARTIAL PASS.

## Būsena

Paruoštas vienas eksperimentinis paketas:

`E:\AI-Projects\FortressCraft-Phoenix-Ultra-GI\releases\testing\v0.3.9\Phoenix-Graphics-GI-0.3.9.zip`

- ZIP SHA-256: `5192D118597807738EFD7481011564D97518B38F3B4EE4F6B14F078BB2C7BFB8`.
- Shader rinkinio SHA-256: `C0FAAF0BB7A722AC4270F325F5ECF7E4CDC9A1E6498943F19DFB9EE50174F81D`. Kontraktas `0.3.9-gi`, antras build identiškas.

Niekas neįdiegta ir nepaleista: nei žaidimas, nei Steam. Unity naudotas tik paketiniu režimu shader rinkiniui sukurti, kaip ir anksčiau. Darbas sustabdytas prieš savininko patikrą.

**Išbandyta bazinė versija:** v0.3.8 (`releases/testing/v0.3.8`, ZIP `168E9B91…8B7573`).
- Įdiegti žaidimo failai sutampa su šio paketo maišos sumomis (`logs/2026-12-23-gi039/installed-hashes.txt`).
- Savininko žurnale `contract=0.3.8-gi` ir „Control Center 0.3.8 experimental registered“.
- Iš žurnalo išrinktos tik GI eilutės (`live-0.3.8-gi-lines.txt`). Player.log nepublikuotas.

**Įrodymai:** `logs/2026-12-23-gi039/`

| Failas | Turinys |
|---|---|
| `baseline/` | Visos patikros prieš pakeitimus (nepakeista 0.3.8 kopija `AstraF11/Cave039`) |
| `final/shaders.txt`, `final/reference.txt` | Shader patikros 25/25, skaitinis etalonas 134/134 |
| `final/acceptance/acceptance.txt`, `*.png` | Priėmimo scenos 48/48 ir jų vaizdai |
| `final/perf-ab.txt` | Našumas, 0.3.8 ir 0.3.9 branduoliai kaitaliojami |
| `final/regression.txt`, `moduletests.txt`, `checkworld.txt`, `diagnose.txt` | Kitos regresijos patikros |
| `dxbc-0.3.8/` | Užšaldyti 0.3.8 branduoliai palyginimui |
| `unity/unity-final.log` | Galutinis rinkinys: 0 shader klaidų, 88 Vulkan įspėjimai (tiek pat kaip 0.3.8) |

Įrodymų rūšys žymimos taip:
- **[GPU]**: gamybiniai branduoliai, kompozicijos programos ir palyginimo branduolys offline RTX 4090 per `GpuHarness.exe`. 0.3.9 pridėtas ekrano etapas: Trace → kompozicija (pass 4 / 5, tikras blend) → Compare.
- **[CPU]**: CPU etalonas, tiksli branduolių kopija.
- **[gyva]**: savininko 0.3.8 žurnalas.
- **[šaltinis]**: dekompiliuotas žaidimo kodas (tik laikinajame aplanke).
- **[išvada]**: apskaičiuota iš šių duomenų.

## 1. Išvados

1. **Raudonos apvalios dėmės turėjo konkrečią priežastį, ir ji pašalinta. [GPU, CPU]**
   - 0.3.8 šviesą prie bloko vertino tik paviršiaus centre ir priskirdavo visam 1 m² paviršiui.
   - Roboto raudona šviesa (`Arther_Light_Red`, 47,7 cd, siekis 0,5 m) 0,2 m nuo sienos davė 1144 lx vietoj tikrų 122,9 lx, t. y. 9,3× per daug.
   - Šis karštas paviršius per atspindį tapdavo apvaliomis raudonomis dėmėmis.
   - 0.3.9 apskaičiuoja tikrą paviršiaus vidurkį (121 lx). Raudonas atspindžio perteklius sumažėjo 4,9×, dėmė ekrane 5,5×.
2. **Mirgėjimas sumažėjo nuo 30,4 % iki 7,1 % [GPU]** (Indirect 8×, santykinis RMS per 37 kadrus). Tai bendras dviejų pakeitimų rezultatas, atskirai jie nematuoti:
   - tikslus šaltinio įvertinimas;
   - tolygesnis B-splaino atkūrimas.
3. **GI Intensity grandinė veikia tiksliai. [GPU]**
   - 0× vaizdas bitų tikslumu lygus natyviam.
   - 1/2/4/8× priedas tiksliai tiesinis ir monotoniškas kiekvienam pikseliui.
   - Nevienodą atsaką žaidime lemia scena, ne kodas (2 skyrius).
4. **Diagnostiniai režimai atskirti ir neužteršia Normal vaizdo. [GPU]**
5. **Saulės grąžinimas prie durų veikia. [GPU]**
   - Gyvame 0.3.8 žurnale `sunPx=0` buvo teisingas: visi įrašai daryti urve 39 m gylyje.
   - Užstojimas sienomis neapeinamas, ambientas nedidinamas.
6. **Kaina [GPU]:** sunkiausioje sintetinėje scenoje Direct + Gather + Trace 4K užtrunka 1,95 ms vietoj 1,39 ms (+0,56 ms). Daugiausia jo tenka Direct etapui: dvigubai daugiau šviesų ir artimojo lauko skaičiavimas. Žaidime 4K / 60 FPS nepatikrinta.

## 2. P1: GI Intensity

**Grandinė [kodo skaitymas]:**
1. Meniu eilutė „GI Intensity“ (0–80, numatyta 10) kviečia `GiSettings.SetIntensity(0,1 × v)`.
2. `Validate` riboja reikšmę intervale 0–8 su 0,1 žingsniu ir didina `Revision`.
3. `DrawGi` kas kadrą perduoda reikšmę į `_PhxGiView.z` (kompozicija) ir `_PhxGiCmpView.z` (palyginimas).
4. `PhxGiCompositeColour` ją daugina su netiesiogine apšvieta.
5. Reikšmė saugoma `gi-034.cfg`. „Restore defaults“ grąžina 1×.
6. Natyvus tiesioginis apšvietimas nekeičiamas: GI pridedamas One One blend, o 0× nieko neprideda.

**Patikra per tikrą kompoziciją [GPU]** (scena „intensity_chain“, 480 × 300):

| Patikra | Rezultatas |
|---|---|
| 0×: pikseliai lygūs natyviam vaizdui | 144 000 iš 144 000 bitų tikslumu |
| Tiesiškumas: ROI ir visas kadras | 2×, 4×, 8× tiksliai (2,000 / 4,000 / 8,000) |
| Monotoniškumas kiekvienam pikseliui | 0 pažeidimų |
| Palyginimo branduolys | santykis 0,9996, neatitikimų 0, FULL prognozė lygi nupieštam vaizdui |
| Dangus ir ne bloko pikseliai | nepakeisti esant bet kuriam intensyvumui |

**Kodėl žaidime atsakas atrodo nevienodas [išvada iš gyvo žurnalo]:**
- Urvuose GI fiziškai silpnas. Uolos albedas HDRP GBuffer0 yra apie 0,03–0,07 (`albedoRGB≈(0,047; 0,056; 0,029)`), todėl atspindys sudaro tik kelis procentus krintančios šviesos. Lange `indirectMax` buvo iki 76 lx, ekrane `traceMax` iki 0,40, o vidurkis `meanClipped` ne didesnis nei 0,027.
- Natyvus urvo vaizdas daugiausia yra žaliai atspalvintas ambientas: Control Center nustato indirect diffuse ×1,67. GI ambiento nemodeliuoja.
- 0.3.8 dalis matomo GI buvo karštos raudonos dėmės aplink robotą. Jos atsirasdavo ir dingdavo kartu su šviesa (žr. P3), todėl efektas atrodė atsitiktinis.
- HDRP auto-ekspozicija gali iš dalies kompensuoti pridėtą šviesą. Gyvame žurnale `exposure` svyravo nuo 14,3 iki 26,7. Kiek ji kompensuoja GI, gyvai neišmatuota.

Grandinės pakeisti nereikėjo.

## 3. P2: apvalios dėmės ir erdvinė kokybė

### 3.1 Šviesa prie paviršiaus [CPU, GPU]

Paviršiaus talpykla E_d turi būti **vidutinė** apšvieta per 1 m², nes atspindys spinduliuoja ρ·E_d iš viso paviršiaus. Šviesai esant aukštyje h virš paviršiaus centro:

- centro vertė yra I/h²;
- tikrasis vidurkis yra I·Ω/A, kur Ω yra paviršiaus erdvinis kampas, matomas iš šviesos.

0.3.8 centro vertės santykis su tikruoju vidurkiu: 1,24× ties 1 m, 2,4× ties 0,4 m, 9,3× ties 0,2 m (siekis 0,5 m), iki 75× ties 5 cm.

**0.3.9 sprendimas** (`PhxGiLightNear`, `PhxGiLightFace`):
- Taškinė ar prožektorinė šviesa, kurios atstumas iki paviršiaus centro mažesnis nei 3 m:
  - paviršius skaidomas į 8 × 8 langelius, tolygius kampu atan(x/h);
  - kiekvieno langelio Ω skaičiuojama tiksliai (kampo funkcija atan(xy / (h·√(x²+y²+h²))));
  - HDRP window² × spot² vidurkinamas per 2 × 2 taškus langelyje;
  - šešėlis tikrinamas vienu spinduliu kiekvienam paviršiaus ketvirčiui.
- Tarp 2 ir 3 m vertė tolygiai pereina į 0.3.8 centro vertę (skirtumas < 6 %). Todėl ties perjungimo atstumu neatsiranda žiedų.
- Toliau nei 3 m: bitų tikslumu 0.3.8 rezultatas.
- Saulė ir stačiakampės šviesos nekeistos.

| Patikra | Rezultatas |
|---|---|
| 120 taškinių šviesų, 0,05–1,9 m, 5 poslinkiai, siekis 0,5 / 3 / 30 m, lyginant su skaitiniu integravimu (400 × 400) | ≤ 79 % paklaidos biudžeto (2,5 % arba 0,005·I); paviršiuose > 10 lx didžiausia paklaida 2,1 % |
| Prožektoriai 0,15–1,2 m, 3 kryptys | ≤ 1,5 % (anksčiau 15 cm aukštyje kūgis galėjo būti visai praleistas) |
| Iš dalies šešėlyje esantis paviršius | ketvirčių rezultatas skiriasi nuo tikslaus 1,2 % neužstoto srauto |
| Aukščio keitimas 1–4 m kas 1 cm | tolygus, didžiausias žingsnis 1,4 % |
| Toliau nei 3 m | identiška 0.3.8 |
| GPU ir CPU E_d, scena „nearfield“, 1558 paviršiai | sutampa (paklaida 0) |
| Roboto scena (paveikslas `robot_light_indirect8x_038_vs_039.png`) | siena 1144 → 121 lx; perteklius 4,9× ir didžiausias 9× mažesni; ekrane 5,5× |

### 3.2 Atkūrimas ekrane [CPU, GPU]

- 0.3.8 interpoliavo bilinijiškai per 2 × 2 paviršius. Paviršiaus centre jo triukšmas praeidavo nefiltruotas, o kampuose buvo glodinamas. Todėl triukšmas ir vienas karštas paviršius atrodė kaip paviršiaus dydžio dėmės ir rombai.
- 0.3.9 naudoja kubinį B-splainą per 4 × 4 vienos plokštumos paviršius (`PhxGiFaceIrradiance`):
  - jis tolygus (C2) ir išlaiko vidurkį;
  - tiesinius gradientus atkuria tiksliai;
  - branduolio standartinis nuokrypis 0,58 m (bilinijinio 0,41 m).
- Paviršius naudojamas tik tada, kai jis 4-kryptiškai sujungtas su pikselio paviršiumi per egzistuojančius gaunančius paviršius.

| Patikra | Rezultatas |
|---|---|
| Grindys prie vieno bloko sienos, kitoje pusėje apšviestos grindys | 0 (šviesa nepraeina) |
| L formos sienos kampas, įstrižai apšviestos grindys | 0 |
| Tiesinis gradientas | paklaida 2,5·10⁻⁷ |
| GPU tekseliai lyginant su CPU kopija | 36 000 iš 36 000, didžiausia paklaida 0,09 % |

### 3.3 Įstrižai matomos sienos [GPU]

- Kompozicija imdavo tik tekselius, esančius 0,25 bloko atstumu. Kai siena matoma labai įstrižai, gretimi tekseliai būna toliau, ir 0,74 % pikselių negaudavo GI (taškuotos linijos sienų sandūrose).
- 0.3.9 prideda atsarginį žingsnį, kuris vykdomas tik tada, kai pirmasis nerado nieko: ta pati plokštuma ir tas pats paviršius, iki 0,9 bloko. Tai mažiau už vieną bloką, todėl vieno bloko siena vis tiek skiria dvi grindų dalis.
- Rezultatas: 0 iš 144 000 pikselių be GI.

## 4. P3: laikinis stabilumas

| Šaltinis | Kas daroma | Rezultatas |
|---|---|---|
| Karšti paviršiai prie šviesų ir atkūrimo triukšmas | tikslus E_d (3.1) ir B-splainas (3.2) | mirgėjimas 30,4 % → 7,1 % (bendrai) |
| Šviesų keitimasis ties riba | 64 šviesos ir histerezė (2×) | per 200 kadrų 489 keitimai → 0 |
| Žaidimo `PointLightPool` [šaltinis] | Žaidimas pats perjungia savo šviesas pagal žvilgsnio kryptį, kambarį ir atstumą. GI tai seka su τ = 0,12 s glodinimu. | nekeista: GI atkartoja natyvų vaizdą |
| Laikinis glodinimas τ | nekeistas (0,12 s) | Didesnis τ mažintų triukšmą, bet ilgintų vėlavimą (pasenusi šviesa). Keisti verta tik turint gyvų įrodymų. |

Žurnale `lights used=` eilutėje dabar rodoma `overCap=` (virš ribos) ir `kept=` (išlaikytos šviesos). `culled=` reiškia tik šviesas už lango ribų.

## 5. P4: diagnostiniai režimai [GPU]

| Režimas | Patikra | Rezultatas |
|---|---|---|
| Delta (pass 5) | lygu Normal priedui tuo pačiu intensyvumu | 0 skirtingų pikselių |
| Indirect | Delta = albedas × Indirect | 0 skirtingų pikselių |
| Albedo | lygu GBuffer0 kiekviename priimtame pikselyje | 0 skirtingų pikselių |
| Direct | E_d per tą patį atkūrimą; ekrano santykis Direct / Indirect lyginant su CPU | 0,1915 ir 0,1915 |
| Ne bloko pikseliai | diagnostiniuose vaizduose juodi, ne natyvi spalva | 0 pažeidimų |
| Užteršimas | Normal 1× po Indirect, Delta, Direct, Albedo lyginant su Normal 1× prieš juos | bitų tikslumu vienodi |

View režimas nesaugomas: po paleidimo visada Normal [kodo skaitymas].

## 6. P5: požemis ir durys

**[GPU] scena „doorway_sun“** (žaidėjas kambaryje, natyvi saulė 0, `missing=1`):
- saulėtose grindyse prie durų daugiklis yra 924 iš 924 tekselių, vidurkis 0,5996 (= cos);
- galinėje kambario dalyje daugiklis 0;
- palyginimo laukai `sunPx`, `sunAdd` > 0;
- 0× nieko neprideda.

**[gyva] 0.3.8 žurnalas:** visos 103 eilutės su gylio lauku (tarp jų 34 `native transition`) rodo `globalDepth=-39` (urvas). Spindulys iš matomo paviršiaus iki dangaus kerta uolą, todėl `sunPx=0` ir `roiSun=0` yra teisingi. Iki 19 244 saulės paviršių (`sunFaces`) yra žemės paviršiuje, lango viršuje.

Prie durų paviršiuje tai gyvai dar neišbandyta.

Užstojimas sienomis neapeinamas, dirbtinio ambiento nėra. Uždaros patalpos testai lieka tiksliai 0, tiek CPU, tiek GPU.

## 7. Našumas [GPU]

RTX 4090, D3D11 bandymų programa, 0.3.8 ir 0.3.9 kaitaliojant po 5 kartus. Galutinis matavimas atliktas be kito GPU darbo; ankstesnis matavimas, kurį iškreipė kitas GPU procesas, atmestas.

| Etapas | 0.3.8 | 0.3.9 | Pastaba |
|---|---|---|---|
| Direct (tankus urvas, 64 šviesos, pusė 0,3 m nuo paviršiaus, + saulė) | 0,205 ms | 0,631 ms | 0.3.8 naudojo daugiausia 32 šviesas |
| Gather (8 spinduliai, 298 575 paviršiai) | 1,117 ms | 1,114 ms | nekeista |
| Trace 4K (1920 × 1080 tekselių) | 0,065 ms | 0,200 ms | B-splainas 4 × 4 |

- Pirmasis artimojo lauko variantas naudojo 78 registrus ir lokalų masyvą (Direct 0,80 ms). Perrašytas į vieno langelio ciklą: 34 registrai, 0,63 ms.
- 6 × 6 langeliai būtų pigesni, bet neatitiko tikslumo biudžeto, todėl palikta 8 × 8.

## 8. Regresija

| Patikra | Prieš | Po |
|---|---|---|
| `Shaders.ps1` | 24/24 | 25/25 |
| `GiReference` (CPU + GPU) | 114/114 | 134/134 |
| `Acceptance` | 21/21 | 48/48 |
| `Diagnose` | 23/23 | 23/23 |
| `CheckWorld` | 73 | 73 |
| `Regression.ps1` | 10 rinkinių, 0 įspėjimų | visos PASS eilutės identiškos |
| `ModuleTests` | 30 (19 senų įspėjimų) | 30 (19) |
| DLL | 0 / 0 | 0 / 0 |
| `verify-releases.py` | – | `TOTAL failures=0` |

- Stabilios 0.3.3 ir testinių 0.3.6, 0.3.7, 0.3.8 ZIP maišos sumos nepakeistos.
- Meniu, Control Center valdikliai ir `gi-034.cfg` formatas nekeisti.

## 9. Neišspręsta ir rizikos

- Viskas patikrinta tik offline. Vaizdas žaidime, FPS ir 4K / 60 FPS biudžetas neišmatuoti. Kadro laikas su išjungtu GI niekada nematuotas. `giPass` matuoklis gyvai turėjo 0 mėginių.
- Likęs triukšmas prie mažų ryškių šviesų (~7 % Indirect 8× sintetinėje scenoje). Mažinti būtų galima didesniu τ arba daugiau spindulių. Abu turi kainą, todėl sprendžiama tik pagal gyvus duomenis.
- Žaidimo šviesų telkinys keičia natyvias šviesas. GI jas seka, ir tai teisinga, bet matoma.
- Atstumas iki šviesos vertinamas iki paviršiaus plokštumos. Šviesa pačiame bloke ar už plokštumos neįskaitoma, kaip ir 0.3.8.
- Vulkan: 88 HLSLcc „potentially uninitialized“ įspėjimai, tie patys kaip 0.3.8. Žaidimas naudoja D3D12.

## 10. Savininko patikra (tik gavus leidimą įdiegti)

1. Įdiegti vieną kopiją vietiniame pasaulyje. Neperrašyti Workshop ir stabilios 0.3.3. Nediegti kartu su 0.3.8: tas pats mod ID.
2. GI: Normal, 1×, 32 blokai, 8 spinduliai.
3. **Robotas prie sienos:** palaukti, kol robotas priskris prie uolos sienos.
   - Indirect 8×: raudona dėmė turi būti maža ir silpna, ne didelė ir apvali.
   - Delta 8× ir Normal.
4. **Intensyvumas:** urve prie žibinto perjungti 0 / 1 / 2 / 4 / 8×. Žurnalo `composite measured` eilutėje `gain=` turi sekti slankiklį, `ratio≈1`, `mismatch=0`.
5. **Stabilumas:** lėtai pasukti kamerą 360°, paeiti 10 m. Stebėti, ar Indirect vaizdas nemirga ir nešokinėja.
6. **Durys paviršiuje (dieną):** įeiti pro atviras duris. Žurnale `native transition` turi rodyti `room≠-1`, `missing=1`, `roiSun>0`.
7. Išjungti GI ir patikrinti originalų vaizdą bei visus grafikos valdiklius.
8. Pateikti tik `PhoenixUltraGI` eilutes: `lights used`, `gi sun`, `native transition`, `gpu confirmed`, `composite measured`. Player.log neviešinti.

| Žurnalas | Jei | Tada |
|---|---|---|
| `lights used=… overCap=` | > 0 | Žaidime yra daugiau nei 64 šviesos lange; silpniausios neįskaitomos |
| `lights … kept=` | artima `used` | Pasirinkimas stabilus |
| `composite measured … ratio` | ≈ 1, `mismatch=0` | Intensyvumas pritaikomas tiksliai |
| `native transition … roiSun` | > 0 prie durų | Saulės grąžinimas veikia gyvai |
