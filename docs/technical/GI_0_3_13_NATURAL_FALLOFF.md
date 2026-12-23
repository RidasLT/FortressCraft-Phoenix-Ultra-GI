# Phoenix Ultra GI 0.3.13 · natūralus šviesos slopimas · 2026-12-23

Autorius: Claude. Bazinė versija: 0.3.12 (`AstraF11/Cave0312`, nepakeista). Darbo kopija: `AstraF11/Cave0313`.
Paketas: `releases/testing/v0.3.13/Phoenix-Graphics-GI-0.3.13.zip`, SHA-256 `291DDC478ED7757DDEAD42F015952E38C4379032FFD0E8032D3BC2B2BC91F37D`.
Būsena: TESTING. Neįdiegta, žaidimas nepaleistas. Visi skaičiai gauti offline, jei neparašyta kitaip.

## Įrodymų lygiai

| Žymė | Reiškia |
| --- | --- |
| **Žurnalas** | Savininko 0.3.12 sesijos Player.log. Ištrauktos tik GI ir `[AstraReflections]` eilutės: `logs/2026-12-23-gi0313/live-0.3.12/gi-lines.txt` (16514 eilučių). |
| **Nuotraukos** | Dvi savininko ekrano nuotraukos: 0.3.12 šachta ir ta pati vieta su 0.3.11. |
| **Offline** | CPU etalonas ir GPU branduoliai RTX 4090 per D3D11 bandymų programą. Tai ne žaidimas. |
| **Gyvai** | Nėra. 0.3.13 žaidime neveikė. |

## 1. Savininko pastebėjimas

- 0.3.12 požeminis apšvietimas atrodo per daug vienodas ir plokščias.
- 0.3.11 šviesa buvo ryški prie angos ir silpo gilyn.
- **Nuotraukos.** 0.3.12 šachtos sienos tolygiai pilkai žalsvos, viršų dengia tamsūs `Phoenix_Base_Foundation` blokai. 0.3.11 laiptuota uola tamsiai melsva, šviesa nuo angos viršuje silpsta žemyn.

## 2. Savininko 0.3.12 sesija (žurnalas)

- **Įdiegti failai** baitų tikslumu sutampa su `releases/testing/v0.3.12`. Hash pradžios: `mod.config` 054D870E, DLL 58169985, rinkinys 4A5F1AFE.
- **GI Intensity buvo 5,6–8,0.**
  - Sesija pradėta nuo UI 80, perkelto iš 0.3.11 nustatymų failo.
  - Tai diagnostinis stiprinimas. Esant 5,6, GI tyrimo srityje (ROI) prideda ≈ 280 % natyvios vertės. Esant 1,0, prideda ≈ 55 %.
  - Toks stiprinimas išryškina natūraliai plokštesnę atšokusią šviesą: ji ima dominuoti prieš natyvų tiesioginį apšvietimą, kuris ir neša kontrastą.
- **ROI apšvieta** ≈ 0,0055, nepriklausomai nuo Intensity. `maxDelta=4` yra tik statistikos riba. Ekspozicija 26,67.
- **Kiti nustatymai.**
  - Restore Game Defaults paspaustas 13 kartų.
  - Exposure comp. keistas tarp 0 ir 3,1 EV; keisti Contrast ir Floor capture specular.
  - Softness keista tarp 0 ir 73 %, Stability iki 100 %.
  - Paskutinis `gi-034.cfg` = `1|1|80|12|128|75|52|47`.
- **Natyvus rūkas.** `globalDepth` šioje sesijoje −16, 0.3.11 sesijoje −39. Natyvi scena nebuvo tokia pati kaip 0.3.11 nuotraukoje.
- **`Phoenix_Base_Foundation` (tipas 1003)** yra tikras šviesos gavėjas ir užstoja šviesą, turi transporto albedo. Tai ne nutekėjimas.

Išvada: dalį plokštumo savininko kadre lėmė didelis GI Intensity ir kita natyvi scena. Šie nustatymai nekeisti, nes brief'as draudžia keisti ekspoziciją ar pridėti apšvietimo. Tomis pačiomis sąlygomis offline rastos dar dvi tikros 0.3.12 klaidos (3 skyrius).

## 3. Patvirtintos 0.3.12 klaidos (offline, tos pačios scenos, 128 spinduliai)

### 3.1 GI Softness lygino gradientus

- 0.3.12 `PhxGiSmooth` skaičiavo normalizuotą Gauso vidurkį per 5 × 5 tos pačios plokštumos paviršius.
- Kampe, siauroje sienoje ar nupjautame plote kaimynai yra tik iš vienos pusės. Vidurkis traukia paviršių link jų: šviesus kampas tamsėja, tamsus kraštas šviesėja.
- Matavimas: 4 langelių pločio šachtos siena šalia saulės apšviestos sienos (priėmimo skyrius 17), 4 paleidimų vidurkis. Kiek kampo ir tolimo krašto log santykio išlieka, palyginti su 0.3.11:

| Juosta | 0.3.11 santykis | 0.3.12 Softness 50 % | 0.3.13 Softness 50 % | 0.3.13 Softness 100 % |
| --- | --- | --- | --- | --- |
| saulėta 2–11 m | 2,428 | 2,130 (85,2 %) | 2,432 (100,2 %) | 2,448 (100,9 %) |
| šešėlis 12–19 m | 1,413 | 1,357 (88,2 %) | 1,432 (103,8 %) | 1,498 (116,9 %) |
| gilu 20–27 m | 0,4058 | 0,4912 (78,8 %) | 0,4109 (98,6 %) | 0,426 (94,6 %) |

0.3.12 Softness 100 % tame pačiame matavime (tarpinis paleidimas) išlaikė tik 50–66 %.

### 3.2 GI Stability lėtino šviesos sklaidą ir gesino silpną tolimą šviesą

- 0.3.12 lėtesnė alfa veikė pačiame `PhxGiGather`, todėl kiekviena atšokimo pakopa kaupėsi lėčiau. Gilios daugkartinio atšokimo vietos nusistovi k·τ lėčiau, taip pat po kiekvieno lango poslinkio.
- `PhxPackRGB9E5Dither` reikšmes, kurių m < 2⁻²⁴ (E < 7,6·10⁻⁶ lx), be dither nustatydavo į 0. Lėtas vidurkis nuo 0 likdavo 0.
- Tarpinis paleidimas su 0.3.12 Stability mechanizmu (`logs/2026-12-23-gi0313/intermediate/acc0313a-…`, 900 kadrų):

| Intervalas | 0.3.11 | 0.3.12 tipo Stability 50 % |
| --- | --- | --- |
| šachta 32–35 m | 1,849 lx | 1,587 (−14 %) |
| tunelis 28–31 m | 3,58·10⁻⁵ | 1,40·10⁻⁵ (−61 %) |
| tunelis 32–35 m | 7,45·10⁻⁶ | 4,2·10⁻⁷ (−94 %) |
| fakelas 44–47 m | 3,20·10⁻⁵ | 1,80·10⁻⁶ (−94 %) |
| fakelas 48–55 m | 2,4·10⁻⁵ / 9,3·10⁻⁷ | 0 / 0 |

Pastaba apie triukšmą: 128 spindulių vieno kadro gilios šachtos vertės svyruoja ≈ ±30 %. Pats 0.3.11 tarp 900 ir 4000 kadrų skiriasi tiek pat. Todėl galutiniuose skyriuose 15 ir 16 visi variantai, taip pat ir 0.3.11, lyginami pagal 8 (ekrane 4) kadrų vidurkį, imant kas 37 kadrus.

## 4. Pataisymai 0.3.13

### 4.1 GI Softness: svertinė vietinė tiesinė aproksimacija

- Tame pačiame 5 × 5 plote, su tais pačiais Gauso svoriais ir ta pačia sienų kirtimo taisykle: E ≈ a + b·u + c·v (svertiniai mažiausieji kvadratai, 3 × 3 normalinės lygtys, Cramerio taisyklė).
- Rodoma a, t. y. plokštumos reikšmė paties paviršiaus vietoje.
- Ridge 10⁻⁴ × Σw, kad vienos eilės ar stulpelio plotas būtų išsprendžiamas. Išsigimusi sistema grįžta į svertinį vidurkį.
- Rezultatas apribotas ploto min / max: nėra perlėkimo ir neigiamos šviesos.
- Simetriškas plotas duoda lygiai Gauso vidurkį: triukšmo mažinimas plokščiose vietose toks pat kaip 0.3.12.
- CPU kopija `Transport.LocalLinear` yra tokia pati.

### 4.2 GI Stability: rodymo laikinis vidurkis, ne transporto

- `PhxGiGather` grąžintas į 0.3.11 kodą. Skiriasi tik vienas komentaras (patikrinta `diff`).
- `PhxGiSmooth` dabar yra abiejų filtrų rodymo etapas:
  1. Erdvinis žingsnis: Softness tiesinė aproksimacija, o kai Softness 0 %, paties paviršiaus E_i.
  2. Laikinis žingsnis: E_s ← E_s + (rodoma − E_s) · αd, dither RGB9E5.
- **αd.** Laiko konstanta τd = GiGatherTau × 7 × % / 100, t. y. 0,42 s esant 50 % ir 0,84 s esant 100 %. Esant 60 FPS αd = 0,0389 / 0,0197.
  - Bendras atsilikimas τ + τd = 0,12 × (1 + 7 × %) s, lygiai kaip 0.3.12.
  - αd = 1 (be vidurkio), kai: paviršius yra pokyčio rutulyje (0,6 s po šviesos, saulės šuolio ar blokų pakeitimo); ląstelė neturi praeito lango istorijos; C# pažymėjo, kad E_s neturi praeito kadro rodymo (`EsValid`: GI išjungtas, buferiai išvalyti ar perkurti, Direct vaizdas, filtrai buvo išjungti).
- Stacionaraus lauko vidurkis lygus laukui. Nusistovėjusi energija ir slopimas su atstumu lieka kaip be Stability, mažėja tik mirgėjimas. Šviesos transportas Stability nebemato.
- Trace skaito E_s, kai įjungtas bent vienas filtras. Direct vaizdas lieka E_d.

### 4.3 Dither be nukirpimo

`PhxPackRGB9E5Dither` (ir CPU `PackRawDither`) į 0 pakuoja tik tikslų 0. Žemiau mažiausio kvanto apvalinimas atsitiktinis ir nepasislinkęs. CPU testas: 3·10⁻⁶ ir 1·10⁻⁶ lx vidurkis atkuriamas 0,03 % tikslumu. Stability vidurkis 2·10⁻⁶ lx reikšmei nuo 0 konverguoja į 1,97·10⁻⁶ (0.3.12 likdavo 0).

### 4.4 Kas sąmoningai nekeista

- Ekspozicija, GI Intensity, atšokimų energija, albedo ir tiesioginė šviesa.
- Jokio dirbtinio „ambient“ ir jokio gylio tamsinimo.
- GI meniu, diagnostikos vaizdai, valdiklių numatytos reikšmės, dinaminė raiška, 128 spinduliai / 100 %, `gi-034.cfg`.
- Softness ir Stability ties 0 % yra lygiai 0.3.11: transporto ir trace kodas tas pats, `PhxGiSmooth` nevykdomas.

## 5. Matavimai po pataisymų (offline, RTX 4090)

### 5.1 Šviesos slopimas su atstumu (skyrius 15, rodomas netiesioginis E, 8 kadrų vidurkis)

Scenos:
- A: 4 × 4 šachta, 40 m gylio, atvira dangui. Saulė apšviečia viršutinius ≈ 12 m. Nuo dugno 36 m tunelis. Uolos albedo 0,17 / 0,17 / 0,15 (savininko GBuffer0).
- B: uždaras 3 × 3 tunelis, 60 m, fakelas viename gale.

Didžiausias nuokrypis nuo 0.3.11 intervaluose virš 10⁻³ piko:

| Variantas | Šachta | Fakelas |
| --- | --- | --- |
| 0.3.13 off (0 % / 0 %) | 0,007 % | 0,007 % |
| Softness 50 % | 2,7 % | 3,3 % |
| Stability 50 % | 0,76 % | 2,7 % |
| Stability 100 % | 1,0 % | 2,9 % |
| abu 50 % (numatyta) | 2,2 % | 3,2 % |
| abu 100 % | 9,6 % | 12,4 % |

- Riba: 10 %, o su Softness 100 % 15 %.
- Softness 100 % (didžiausias plotis σ = 1,25 langelio) pakelia išgaubtą slopimą šalia šviesos ar saulės krašto iki ≈ +12 %: tai bet kokio glotninimo kreivumo poslinkis. Slopimo neapverčia ir neišlygina (17 skyrius: 94,6–116,9 % kontrasto).
- Tolimi galai vėl ne 0: tunelis 32–35 m 7,57·10⁻⁶ (0.3.11 7,45·10⁻⁶), fakelas 48–51 m 2,34·10⁻⁵ (0.3.11 2,31·10⁻⁵).

### 5.2 Ekrano vaizdas (skyrius 16, Normal = natyvi tiesioginė + GI, gain 1, 4 kadrų vidurkis)

| Variantas | Kamera aukštyn šachta | Kamera tuneliu nuo fakelo |
| --- | --- | --- |
| off | 0,006 % | 0,001 % |
| Softness 50 % | 2,5 % | 1,3 % |
| Stability 50 % | 2,5 % | 0,8 % |
| abu 50 % | 2,2 % | 1,2 % |
| abu 100 % | 8,7 % | 4,8 % |

Riba 5 %, su Softness 100 % 10 %. Globalus kontrastas (log10 std) pateiktas tik informacijai: jis apima ir pikselių triukšmą, todėl bet koks triukšmo mažinimas jį sumažina.

### 5.3 Triukšmas, energija, reakcija (skyrius 14)

- **Softness 50 %** (8 spinduliai): margumas 19,5 → 13,6 %, laikinis triukšmas 15,6 → 9,1 %, energija −0,6 %. 128 spinduliai: triukšmas 2,2 → 1,26 %.
- **Stability**, rodomas mirgėjimas su Softness 50 %:

| Spinduliai | 0 % | 50 % | 100 % | energija 50 % / 100 % |
| --- | --- | --- | --- | --- |
| 8 | 7,60 % | 3,16 % | 1,90 % | −0,08 % / −0,07 % |
| 64 | 1,75 % | 0,78 % | 0,53 % | +0,04 % / +0,03 % |
| 128 | 1,18 % | 0,54 % | 0,38 % | +0,06 % / +0,06 % |

- **Reakcija į šviesos pokytį** (fakelas išjungtas, įjungtas, pritemdytas 50 %, nudažytas žaliai, perkeltas 4 m): 64 ir 128 spindulių 50 % / 90 % taškai su Stability 50 % ir 100 % tokie patys kaip su 0 % (pvz. 5 / 21 kadras ≈ 0,35 s esant 60 FPS). Perkėlimas 4 m: 128 spinduliai 2 / 16 → 2 / 17 kadrų.
- **Sienos kirtimas:** su Softness ir Stability 100 % visi 638 paviršiai už vieno bloko sienos lieka lygiai 0.
- **Kaina tankiame sintetiniame olos lange** (298 575 paviršiai, 64 šviesos ir saulė, 60 kadrų mediana, `logs/2026-12-23-gi0313/perf-filters.txt`):

| Spinduliai | 0.3.11 kelias (gather) | Stability 50 % | + Softness 50 % | + Softness 100 % |
| --- | --- | --- | --- | --- |
| 64 | 8,199 ms | 8,185 + 0,219 ms | 8,188 + 0,384 ms | 8,194 + 0,385 ms |
| 128 | 16,250 ms | 16,248 + 0,219 ms | 16,263 + 0,385 ms | 16,275 + 0,385 ms |

  Gather nebepriklauso nuo nustatymų: transportas vienodas. `PhxGiSmooth` kainuoja 0,22 ms, kai įjungta tik Stability, ir 0,385 ms, kai įjungta ir Softness. Šis paleidimas absoliučiais laikais nelyginamas su 0.3.12 `perf-filters.txt`: tai kitas GPU būsenos paleidimas. FPS žaidime neišmatuotas.

## 6. Testai

- **CPU etalonas** (`Reference/Program.cs`), nauji arba pakeisti testai:
  - tiesinis gradientas išlieka centre, krašte, kampe ir vienoje eilėje;
  - simetriškas plotas lygus Gauso vidurkiui; šuolis apribotas;
  - Stability alfa: 0 % išjungta, < 1, mažėja monotoniškai, τd = 7 × τ × %;
  - dither žemiau kvanto nepasislinkęs; silpnos reikšmės vidurkis konverguoja nuo 0.
- **GPU priėmimas:**
  - 14 skyrius: rodomo lauko energija ir mirgėjimas;
  - 15 ir 16 skyriai: slopimas su atstumu, kadrų vidurkiai;
  - 17 skyrius: šviesa per sieną su 0.3.12 regresijos eilute.
- **Bandymų programa** `GpuHarness.cpp`: `PhxGiSmooth` vykdomas kiekvieną kadrą po gather (kaip `Gi.cs`), matuojamas kiekvieną kadrą; zondai skaito rodomą lauką.

## 7. Žinomos ribos ir nežinomi dalykai

- Niekas nepatikrinta žaidime. Vaizdas, FPS, `EsValid` elgesys po lango poslinkio ir pokyčio rutuliai gyvai neįrodyti.
- Savininko kadras buvo daromas su GI Intensity 5,6–8 ir kitu natyviu rūku. Prieš lyginant su 0.3.11 nuotrauka, rekomenduojama Intensity 1,0–2,0 (UI 10–20) ir tas pats Exposure comp.
- Softness 100 % palieka ≈ +9–12 % kreivumo poslinkį šalia šviesos. Numatyta 50 % duoda ≤ 3,3 %.
- Labai silpni galai (< 10⁻³ piko) yra ribojami spindulių triukšmo ir RGB9E5. Jie nevertinami ir nematomi.
- Stability 100 % rodomą vaizdą vėlina iki ≈ 0,84 s ten, kur nėra pokyčio rutulio (pvz. antras atšokimas už rutulio ribos).
