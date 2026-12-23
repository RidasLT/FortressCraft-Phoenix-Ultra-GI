# Phoenix Ultra GI 0.3.10 · Ultra kokybė, erdvinis tikslumas ir natyvi HDRP diagnostika

**Data:** 2026-12-23. **Vykdė:** Claude. **Užduotis:** „Phoenix Ultra GI v0.3.10 — Ultra Quality, Spatial Accuracy and Native HDRP Diagnostics“.

## 1. Būsena

Paruoštas vienas eksperimentinis paketas:

`E:\AI-Projects\FortressCraft-Phoenix-Ultra-GI\releases\testing\v0.3.10\Phoenix-Graphics-GI-0.3.10.zip`

- ZIP SHA-256: `BF4446A73A821A4F30A20783256E8E6AAA48EC0A41DE60057741092491C5CDA2`.
- Shader rinkinio SHA-256: `96CCBFA0429CD554AD3EF7BD8100B0A5FF2B35051791E41B78D2F62F1CA0A95A`. Kontraktas `0.3.10-gi`, antras build identiškas.
- DLL SHA-256: `136489F929039917B2CE01661B1525FE2478AD778A0E78DAA29CE2DB4EC0ED42`. mod.config: `8971F1E2…D283`.

Niekas neįdiegta ir nepaleista: nei žaidimas, nei Steam. Unity naudotas tik paketiniu režimu shader rinkiniui sukurti (`-batchmode -force-d3d11`). Darbas sustabdytas prieš savininko patikrą.

Visi šio dokumento skaičiai yra **offline** matavimai (RTX 4090, D3D11 bandymų programa, sintetinės scenos). Gyvų 0.3.10 matavimų nėra.

**Išbandyta bazinė versija:** v0.3.9 (`releases/testing/v0.3.9`, ZIP `5192D118…BFB8`).

- Įdiegti failai sutampa su v0.3.9 maišos sumomis (`logs/2026-12-23-gi0310/installed-hashes-0.3.9.txt`).
- Savininko žurnale yra `contract=0.3.9-gi`. Iš jo išrinktos tik GI eilutės (`live-0.3.9-gi-lines.txt`). Player.log nepublikuotas.
- Savininko stebėjimai: robotų spalvota šviesa matoma, nustatymai veikia, Albedo nuo GI nustatymų nepriklauso. Liko didelės apvalios raudonos, žalios ir baltos dėmės.

**Įrodymai:** `logs/2026-12-23-gi0310/`

| Failas | Turinys |
|---|---|
| `SUMMARY.txt` | Visų patikrų suvestinė prieš ir po |
| `baseline/` | Patikros prieš pakeitimus (nepakeista 0.3.9 kopija `AstraF11/Cave0310`) |
| `final/shaders.txt`, `final/reference.txt` | Shader patikros 25/25, skaitinis etalonas 140/140 |
| `final/acceptance/acceptance.txt` | Priėmimo scenos 69/69. 11–13 skyriai: spinduliai, vokselio dydis, raiška |
| `final/ray-sweep-perf.txt` | Spindulių kaina tankiame urvo lange |
| `final/regression.txt`, `moduletests.txt`, `checkworld.txt`, `diagnose.txt` | Kitos regresijos patikros |
| `unity/unity-final.log` | Unity rinkinio build |

## 2. Kas įgyvendinta

| Pakeitimas | Kur | Patikra |
|---|---|---|
| GI Quality 8 / 12 / 24 / 48 / 64 / 128 spindulių, numatyta 8 | `PhoenixGI.hlsl` (`PHX_GI_MAX_RAYS 128u`), kontraktas, `Center.cs` | Etalonas: lygiai ir artimiausio lygio parinkimas; `ModuleTests` |
| GI Resolution 50 / 75 / 100 %, numatyta 50 % | Tikslus santykio kodas `num | den<<16` (`PhxGiRatio`, `PhxGiTracePixel`), `Gi.cs` perskirstymas Update metu | Etalonas: dydžiai ir atvirkštinis atvaizdavimas; GPU: 50 % bitų tikslumu = 0.3.9 |
| Trumpi patarimai GI eilutėms ir kiekvienam View režimui | `src/Contract.cs` (`Tooltip`), `src/Surface.cs`, `Center.cs` | `ModuleTests`: visi ≤ 48 simbolių, View tekstas keičiasi su režimu |
| Šviesos modelio suderinamumas, žodžiai 60–63 | `PhxGiCompare`, `Gi.cs` palyginimo eilutė | GPU = CPU ±2 % |
| Žurnalas: `lights groups`, `native fog`, `gi resolution`, `motion=`, `res=`, atlaso `binding=` | `Gi.cs`, `Lights.cs` | DLL build; gyvai nepatikrinta |
| Atminties biudžetas 192 → 256 MiB | Kontraktas | Etalonas: visos raiškos prie 4K < 256 MiB |
| Bandymų programa: scena `PGI4` su raiškos kodu, palyginime E_d | `GpuHarness.cpp`, `GpuHarness.cs` | Priėmimo scenos |

GI architektūra nepakeista: 128³ vokselių langas, 1 m langeliai, E_d ir E_i paviršių talpyklos RGB9E5, τ 0,12 s, injekcija `AfterOpaqueAndSky`.

## 3. Spindulių skaičius

Matuota dviejose scenose.

- **Kokybė:** roboto urvo kambarys, 778 paviršiai.
  - Šviesos: raudona 47,7 cd su 0,5 m siekiu, 0,2 m nuo sienos; navigacijos prožektorius; neutralus žibintas.
  - Gamybinis α (60 FPS, τ 0,12 s), 300 kadrų.
  - Etalonas: 8 nuotraukų vidurkis su 128 spinduliais.
- **Kaina:** tankus sintetinis urvo langas, 298 575 gaunantys paviršiai, 64 taškinės šviesos ir saulė. 5 ratai, lygiai kaitaliojami, imta mediana.

| Spinduliai | Triukšmas (santykinis RMS per 37 kadrus) | Paklaida nuo etalono | Raudonos dėmės pusės srauto spindulys | Gather tankiame lange | Direct |
|---|---|---|---|---|---|
| 8 (numatyta) | 15,55 % | 10,54 % | 6,06 m | 1,116 ms | 0,63 ms |
| 12 | 11,14 % | 7,93 % | 6,51 m | 1,626 ms | 0,63 ms |
| 24 | 6,48 % | 4,36 % | 6,47 m | 3,144 ms | 0,63 ms |
| 48 | 4,06 % | 3,00 % | 6,59 m | 6,190 ms | 0,63 ms |
| 64 | 3,19 % | 2,29 % | 6,44 m | 8,187 ms | 0,63 ms |
| 128 | 2,20 % | 1,47 % | 6,47 m | 16,250 ms | 0,63 ms |

Etalono dėmės spindulys yra 6,54 m. Spinduliai VRAM nekeičia.

**Išvados:**

- Triukšmas mažėja maždaug kaip 1/√spindulių. 24 spinduliai triukšmą sumažina 2,4×, o gather kaina išauga 2,8×.
- Kaina beveik tiesinė: ~0,127 ms vienam spinduliui tankiame lange.
- Dėmių dydis nuo spindulių skaičiaus nepriklauso: visi lygiai duoda 6,1–6,6 m. Spinduliai mažina mirgėjimą, bet ne dėmes.
- Numatytoji vertė lieka 8. 12 ar 24 gali būti geras kompromisas, bet tai reikia patikrinti gyvai pagal FPS. 48–128 yra eksperimentiniai lygiai: 128 vien gather užima ~16 ms, o 60 FPS kadras yra 16,7 ms.

**Kadrų dažnio poveikis.** α = 1 − exp(−Δt/τ) mažėja didėjant FPS. `Gi.cs` α riboja iš apačios iki 0,02.

| α | 8 spinduliai: raudonas srautas grindyse | 128 spinduliai | 128 spinduliai, RMS nuo etalono |
|---|---|---|---|
| 0,130 (60 FPS) | 18,17 | 14,52 | 1,47 % |
| 0,056 (144 FPS) | 17,67 | 14,75 | 1,02 % |
| 0,034 (240 FPS) | 15,27 | 15,32 | 0,96 % |
| 0,02 (apatinė riba, > ~400 FPS) | 17,32 | 17,06 | 1,53 % |
| 0,01 (žemiau ribos, žaidime nenaudojama) | 15,09 | 26,14 | 5,46 % |

Etalono srautas yra 14,89 lx·m².

- 60–240 FPS ribose 128 spinduliai sutampa su etalonu 10 % tikslumu (patikrinta).
- Esant labai mažam α, silpnas spalvotas skirtumas įstringa. Tikėtina priežastis: RGB9E5 istorijoje nedidelis kadro pataisymas suapvalinamas iki nulio.
  - Ties α = 0,02 su 128 spinduliais srautas +15 %, ties α = 0,01 jau +76 %.
  - Žaidime α < 0,034 pasitaikytų tik virš ~240 FPS.
  - Tai apribojimas, ne ištaisyta klaida.

## 4. GI raiška

GPU Memory ataskaitos skaičiai sutampa su `GiOwnedBytes` dalimis:

- trace 1920 × 1080 × 8 B = 15,82 MiB;
- saulės trace × 2 B = 3,96 MiB;
- ROI 480 × 270 × 2 × 8 B = 1,98 MiB.

Persidengiantys natyvūs skaitikliai nesumuoti.

| Raiška | Trace prie 4K | PhxGiTrace | GI atmintis | Paklaida (visas vaizdas) | Paklaida ties kraštais | Pikseliai > 5 % |
|---|---|---|---|---|---|---|
| 50 % (numatyta) | 1920 × 1080 | 0,197 ms | 131,0 MiB | 0,078 % | 0,106 % | 0,003 % |
| 75 % | 2880 × 1620 | 0,436 ms | 155,7 MiB | 0,097 % | 0,122 % | 0,002 % |
| 100 % | 3840 × 2160 | 0,763 ms | 190,3 MiB | 0,072 % | 0,075 % | 0 % |

**Kaip matuota:**

- Laikas: 4K, 3 paleidimai × 9 dispatch, mediana.
- Tikslumas: 960 × 600 Delta vaizdas su keturiais stulpais, kad būtų gylio kraštų. Lyginta su B-splaino atkūrimu, įvertintu kiekviename pikselyje (CPU).
- „Kraštai“ reiškia pikselius, kurių kaimynas yra kitas paviršius arba nepaimtas pikselis.

**Išvados:**

- 50 % yra bitų tikslumu lygus 0.3.9: E_d, trace, Direct ir Albedo vaizdai (4 553 240 reikšmių, 0 skirtumų).
- Didesnė raiška tikslumo praktiškai nepagerina. Visos raiškos lieka FP16 lygyje (< 0,13 %).
  - Upsample jau atsižvelgia į paviršiaus kodą.
  - B-splaino laukas glotnus mastu 1 m, o trace texelis 50 % raiškoje yra keli centimetrai.
- 75 % yra šiek tiek prastesnis nei 50 %. Santykis 4/3 nėra sveikasis, todėl texeliai su pikseliais sulygiuojami netolygiai.
- Ribos ir detalės nepagerėja, nes jas riboja 1 m vokselio paviršius, ne ekrano raiška.
- Meniu siūlomos visos trys raiškos, nes visos veikia ir atitinka palyginimo branduolį (neatitikimų 0). Rekomenduojama palikti 50 %.

**Perskirstymas ir dinaminė raiška:**

- `ApplyResolution` veikia Update metu. Nauja trace pora sukuriama prieš atlaisvinant senąją.
- Viršijus biudžetą ar nepavykus sukurti, lieka sena raiška. Žurnale rašoma `refused=`.
- `DrawGi` dydį ir kodą ima iš tikrai sukurtos raiškos (`o.TraceMode`). Jei kameros dydis didesnis už trace, kadras nutraukiamas klaida, ne neteisingu vaizdu.
- HDRP dinaminė raiška: kameros dydis imamas kiekvieną kadrą iš `ctx`. Trace dengia mažesnį vaizdą, nes dydis skaičiuojamas pagal sukurtą tekstūrą. Gyvai su įjungta DRS nepatikrinta.
- Natyvi žaidimo raiška niekur nekeičiama.

## 5. Erdvinis tikslumas: iš kur didelės apvalios dėmės

### 5.1 Vokselio dydžio eksperimentas

Tas pats roboto kambarys sumodeliuotas su 1 m, 0,5 m ir 0,25 m langeliais.

- Pasaulio tūris tas pats.
- Šviesų padėtys ir siekiai padauginti iš mastelio, intensyvumai iš mastelio kvadrato. Taip ta pati šviesa duoda tą pačią apšvietą liuksais.
- Raudona išskirta kaip R − B: navigacijos prožektorius turi R = B, uola pilka.
- Vaizdas imtas per ekrano atkūrimą (B-splainą) kas 0,05 m.

| Langelis | Paviršių | Raudona tiesioginė ant sienos: srautas | Pusės srauto spindulys | Didžiausia vertė | Raudonas atspindys grindyse: srautas | Spindulys | Didžiausia vertė |
|---|---|---|---|---|---|---|---|
| 1 m (gamyba) | 778 | 121,0 lx·m² | 0,73 m | 54 lx | 14,94 | 6,48 m | 0,29 lx |
| 0,5 m | 3112 | 122,2 | 0,52 m | 112 lx | 15,60 | 6,58 m | 0,36 lx |
| 0,25 m | 12 448 | 122,4 | 0,33 m | 386 lx | 14,64 | 6,20 m | 0,55 lx |
| Tikra (analitinė) | — | 122,1 | 0,27 m | 1078 lx | — | — | — |

**Išvados:**

- Tiesioginės šviesos energija išlieka esant bet kokiam langeliui (121–122 lx·m²). 0.3.9 vidurkinimas per paviršių veikia teisingai.
- Su 1 m langeliais 0,27 m dydžio šviesos dėmė rodoma 2,7× platesnė (0,73 m) ir 20× blankesnė.
  - Mažą ryškią šviesą GI mato kaip visą 1 m² paviršių.
  - Ekrane 4 × 4 B-splainas ją dar išplečia iki ±2 m.
  - Tai Direct ir Delta vaizduose matomos „plokštės“ (savininko Direct 2,0× nuotraukos).
- Atspindžio dėmė grindyse yra ~6,5 m su bet kokiu langeliu. Mažas šaltinis apšviečia didelį plotą tolygiai, nes apšvieta krinta kaip cos/d². Tai fizikinis dydis, ne artefaktas. Smulkesnis langelis didina tik didžiausią vertę.
- Nei spindulių skaičius (3 skyrius), nei ekrano raiška (4 skyrius) dėmės nepakeičia.
  - Dėmės kyla vokselių erdvėje: iš 1 m paviršiaus ir 4 × 4 atkūrimo.
  - Diagnostiniuose vaizduose 8× stiprinimas jas dar išryškina.
- Smulkesnis vokselis tam pačiam 128 m langui: 0,5 m reikėtų 256³ langelių, E_d ir E_i užimtų 768 MiB vietoj 96 MiB (8×). Kaina skaičiavimams taip pat ~8×. Gamyboje neįgyvendinta.
  - Galimos alternatyvos: kaskados (smulkus langas tik arti kameros) arba mažų ryškių šviesų tiesioginis įvertinimas ekrane. Tai architektūros pakeitimas, reikia atskiro sprendimo.

### 5.2 Kitos priežastys

- **Efektai po mūsų pass.** Direct, Delta, Indirect ir Albedo vaizdai rašo be maišymo (Blend Off). Jei aplink robotą juose matyti švytėjimas, jį piešia efektai po `AfterOpaqueAndSky`: permatomi objektai, lens flare, bloom. Tai ne GI. Gyvai nepatikrinta. Savininkas gali tai patikrinti Albedo vaizde.
- **Šviesų perjungimas.** Žaidimo `PointLightPool` perjungia raudoną ir žalią roboto šviesą (47,75 cd, siekis 0,5 m). GI jas seka su τ 0,12 s. Nauja eilutė `lights groups [...]` parodys, kiek šviesų ir kurių tipų yra kiekvienoje grupėje.
- **Gather nedeterministinis** (yra nuo 0.3.9 ar anksčiau).
  - Du vienodi paleidimai skiriasi 254 iš 844 E_i paviršių mažomis vertėmis.
  - Priežastis: gather tame pačiame dispatch skaito pataikytų paviršių E_i, kuriuos kiti gijų blokai tuo pat metu perrašo (`PhoenixGI.hlsl` 202 ir 607 eilutės).
  - Šališkumo tai nesukelia (energijos patikros praeina), bet bitų tikslumo palyginimai įmanomi tik E_d ir trace keliui.
  - Užregistruota, netaisyta.

## 6. Natyvūs Developer Settings

**Užfiksuotos reikšmės** (savininko nuotraukos, pauzė):

- padėtis X 5, Y −23, Z 21; atmosferos gylis −39 m; „Surface / surface transition“; paviršiaus maišymas 28 %;
- kambarys ir oro šliuzas −1 / −1;
- dangaus ekspozicija −8,22 EV; horizonto gylio tamsinimas ON; horizonto tikslinis ryškumas 0,177;
- rūkas ON, tūrinis rūkas ON; tūrinio rūko siekis 64 m; vidutinis laisvas kelias 1248 m; didžiausias rūko atstumas 5000 m;
- Volumetrics: paviršiaus orų rūkas Automatic, Area fog On, atstumai „Normal 3000 m · Very foggy 100 m · Night 256 m“;
- dangus: tagged camera „Camera“, clear mode Sky.

Kameros near / far 0,050 / 0,060 m užfiksuoti pauzėje. Jie nelaikomi žaidimo reikšmėmis ir niekur nenaudojami.

**Natyvūs metodai** (dekompiliuota tik į laikiną katalogą, į projektą nekopijuota):

- `PauseMenusRuntime.DeveloperFogInformation()` skaito viešus laukus:
  - `SurvivalAtmospherics.instance.mFog` (HDRP Fog: `meanFreePath`, `depthExtent` = tūrinio rūko siekis, `maxFogDistance`, `enableVolumetricFog`);
  - `mGradSky.exposure` (dangaus ekspozicija);
  - statinius `SurvivalAtmospherics.GlobalDepth` ir `mrLerpedDepth`;
  - `AutoBiomeColourControl` objekte „HorizonBand“;
  - žaidėjo `CurrentRoomID` ir `CurrentAirlockID`;
  - `Camera.main` clip.
- `CaptureGpuMemoryAtPause` ir `DeveloperGpuMemoryInformation` naudoja `GpuMemorySnapshot.Capture()`. Puslapis turi „Copy“ mygtuką. Ataskaitos failu negavome, tik santrauką užduotyje.
- `DeveloperVolumetrics` valdo natyvų `LocalVolumetricFog` (paviršiaus rūko sankaupos ir urvų kišenės).

0.3.10 iš šių metodų pakartoja tik tikrus viešus laukus. Nauja eilutė `native fog ...` tai rodo. Rašyti niekas nerašoma.

**Dangaus ekspozicija ≠ kameros ekspozicija.**

- −8,22 EV yra tik `GradientSky` fono ekspozicija.
- Kadrą ir GI kompoziciją mastelį lemia kameros ekspozicija `_ExposureTexture`. 0.3.9 žurnale ji pastovi: 26,67.
- GI dangaus ekspozicijos nenaudoja ir neturi naudoti.

**Rūkas ir GI.**

- HDRP 17.2 dokumentacija (Context7): `AfterOpaqueColor` yra „po nepermatomų, bet prieš dangų ir rūką“. Taigi `AfterOpaqueAndSky` yra po rūko nepermatomiems paviršiams. GI pridedamas ant jau surūkyto vaizdo ir pats nėra slopinamas.
- Įprastu atveju (vidutinis kelias 1248 m) GI išnyksta 32–44 m atstumu, kur pralaidumas exp(−44/1248) = 0,965. Paklaida ~3,5 %, nereikšminga.
- Tirštame rūke (100 m kelias) ties 44 m pralaidumas 0,64. Tolimas GI būtų ~1,55× per ryškus, palyginti su surūkytu paviršiumi.
- `AfterOpaqueColor` žaidimo HDRP dll yra, bet injekcijos taškas nekeistas. Gyvai nepatikrinta, ar tai veiktų su mūsų buferiais. Rūkas ir ekspozicija nekeisti, kad nebūtų klastojamas GI.

**Staigūs perėjimai po žeme ir pro duris.**

- `mrLerpedDepth` žaidimas keičia tolygiai.
- Saulę žaidimas išjungia pagal kambarį (room ≠ −1). GI tą dalį grąžina pagal `sunMissing` ir saulės faktorių (nuo 0.3.8).
- Saulės faktoriaus ir E_d atkūrimo kraštuose lieka ~0,1 % likutis nuo grąžintos saulės (priėmimo scena 9).
- `native transition` eilutė (nuo 0.3.8) ir nauja `native fog` eilutė leis gyvai susieti šuolius su `room`, `globalDepth` ir `surfaceBlend`.

## 7. Natyvūs HDRP ištekliai

„Yra GPU Memory ataskaitoje“ nereiškia „prieinama mūsų custom pass“. Kiekvienas išteklius vertintas atskirai.

| Išteklius | Būsena | Įrodymas | Naudojimas |
|---|---|---|---|
| NormalBuffer | Naudojamas | Gyvai: R8G8B8A8_UNorm masyvas per `ctx.cameraNormalBuffer`. Formatas tikrinamas kiekvieną kadrą | Paviršiaus klasifikacija |
| Gylis (`ctx.cameraDepthBuffer`) | Naudojamas | Gyvai, pilna raiška | Pasaulio padėtis |
| GBuffer0 | Naudojamas nuo 0.3.8 | Gyvai: albedo zondas; deferred režimas | Gaunančio paviršiaus albedas |
| `_ExposureTexture` | Naudojama | Gyvai: 26,67 | Kompozicija ir palyginimas |
| Motion vectors | Tik žurnale (`motion=`, `motionFS=`) | Gyvai nepatikrinta | Nenaudojama. GI pasaulio erdvėje kaupiamas EMA per paviršius, ekrano istorijos perprojektuoti nereikia. Naudos neįrodyta |
| CameraDepthBufferMipChain | Nenaudojama | — | Reikėtų hierarchiniam sekimui ekrane. Vokselių DDA jo nereikia |
| TB_diffuse (keli ištekliai) | Naudojamas tas, kurį susieja reljefo medžiaga | `SegmentMeshCreator.instance.segmentMaterial` savybė; dydis, sRGB, pavadinimas. Gyvai 0.3.9: 2044 × 4088 R8G8B8A8_SRGB | Atspindinčio paviršiaus paletė. Žurnale dabar `binding=`, `id=` ir `mips=` |
| Reljefo aukščio atlasai | Nenaudojama | — | Vokselių pernešimui aukščio nereikia |
| HDRP mėginių triukšmas (blue noise) | Nenaudojama | — | Gather naudoja savo maišos seką. Triukšmas laike mažinamas EMA. Naudos offline neįrodyta |

## 8. Diagnostiniai režimai

Patikrinta offline per gamybinę kompoziciją (priėmimo scena 8, 0.3.10 kodas):

- **Delta** lygus Normal priedui (0 skirtingų pikselių) ir albedui × Indirect.
- **Albedo** lygus GBuffer0.
- **Direct** rodo E_d per tą patį atkūrimą (GPU 0,1915, CPU 0,1915).
- Ne gaunantys pikseliai diagnostikoje juodi.
- **Normal** po visų diagnostinių vaizdų bitų tikslumu lygus Normal prieš juos. Diagnostika Normal neužteršia.

Galutinį apšvietimą reikia vertinti Normal režimu. Patarimai būsenos eilutėje paaiškina kiekvieną režimą.

## 9. Šviesos modelio suderinamumas (nauja)

Palyginimo branduolys centriniame ROI kiekvienam priimtam pikseliui skaičiuoja du dydžius:

- natyvaus pikselio ryškumą prieš GI;
- GI šviesos modelio tiesioginį narį albedas × E_d / π × ekspozicija, be natyviai išjungtos saulės dalies.

Gyva eilutė rodys `modelToNative=` ir `modelOver=`:

- `modelToNative` ≈ 1: GI šviesos modelis atitinka tai, ką HDRP nupiešė.
- Daug didesnė vertė: GI mato daugiau šviesos nei HDRP. Pavyzdžiui, HDRP šešėliuoja tinklelius, kurių vokseliai nemato, arba skiriasi šviesos sluoksniai ar vienetai.

Offline sintetinė scena: santykis 1,016, GPU = CPU iki 2 %.

## 10. Našumas

- Offline GPU laikai (RTX 4090, D3D11) nėra FPS žaidime. Žaidime GPU laikas neišmatuotas.
  - 0.3.9 `timing gpuFrame` (FrameTimingManager) rodė 0,48–1,5 ms visam kadrui. Tai neįtikima.
  - `giPass=0`: recorder nedavė mėginių.
- Apytikrė GI kaina 4K kadre (offline, tankus langas), be kompozicijos fragmentų shader, kuris nematuotas:

| Derinys | Direct + gather + trace |
|---|---|
| 8 spinduliai, 50 % (numatyta) | 0,63 + 1,12 + 0,20 ≈ 1,95 ms |
| 24 spinduliai, 50 % | 0,63 + 3,14 + 0,20 ≈ 3,97 ms |
| 128 spinduliai, 100 % | 0,63 + 16,25 + 0,76 ≈ 17,6 ms (> 16,7 ms kadro) |

- GI VRAM: 131,0 / 155,7 / 190,3 MiB (50 / 75 / 100 %). Spinduliai VRAM nekeičia.
- Prieš matavimą GPU buvo laisvas: 2–9 % apkrova, 2,6–3,1 GiB užimta darbalaukio procesų.

## 11. Apsauga ir suderinamumas

- Stabilus Valdymo centras 0.3.3 nepakeistas (`releases/stable/v0.3.3`, ZIP `0942B54D…0AEC` patikrintas).
- Regresija identiška: 10 rinkinių, 0 įspėjimų.
- Visi grafikos nustatymai, GI meniu, išsaugojimas, numatytųjų žymos ir atskiri atstatymo mygtukai išlikę. Meniu nepertvarkytas: tik viena nauja eilutė (GI Resolution) po GI Quality.
- Nustatymų failas:
  - 0.3.9 failai su 5 laukais skaitomi;
  - 0.3.10 failą (6 laukai) 0.3.9 atmestų ir naudotų numatytuosius nustatymus;
  - netinkama raiškos reikšmė (pvz. 60) atmetama visa.
- Stationeers Ultra GI, Quest Assistant, Block Stack 10K ir Steam Workshop nepaliesti. Virtualių mašinų ir AI Computer Use nenaudota.

## 12. Ribojimai ir neišspręsta

- Gyvai nepatikrinta: vaizdas, FPS, GPU laikas, DRS, raiškos perjungimas žaidime.
- Didelės dėmės lieka. Jas lemia 1 m vokselis ir 4 × 4 atkūrimas. Pašalinti be architektūros pakeitimo neįmanoma (5.1 skyrius).
- Gather nedeterministinis (5.2 skyrius).
- RGB9E5 istorijos įstrigimas esant labai mažam α (3 skyrius).
- GI pridedamas po rūko (6 skyrius).
- Unity build: 4 nauji to paties seno Vulkan įspėjimo atvejai `PhxGiCompare` branduolyje (iš viso 92, anksčiau 88). Klaidų 0.

## 13. Savininko patikra

1. Įdiekite ZIP į `%LOCALAPPDATA%\ProjectorGames\FortressCraftPhoenix\Mods\`. 0.3.9 kopiją pasilikite.
2. Išjunkite InferSSD ir AI darbus. Patikrinkite GPU apkrovą ir užimtą VRAM.
3. Žurnale turi būti:
   - `contract=0.3.10-gi`;
   - `Control Center 0.3.10 experimental registered`;
   - `owned bytes=... res=50% rays=8`.
4. Normal režimu prie roboto pakeiskite GI Quality: 8, 24, 128. Laukiama: mažėja mirgėjimas, dėmių dydis nesikeičia. Užrašykite FPS.
5. Pakeiskite GI Resolution: 50, 75, 100 %.
   - Žurnale turi atsirasti `gi resolution requested=... active=...`.
   - Natyvus vaizdas ir raiška nesikeičia.
   - Užrašykite FPS.
6. Albedo ir Delta vaizduose patikrinkite, ar švytėjimas aplink robotą lieka. Jei lieka Albedo vaizde, jį piešia efektai po mūsų pass.
7. Prie durų ir po žeme išsiųskite eilutes:
   - `native fog`, `native transition`, `lights groups`, `gi resolution`;
   - palyginimo eilutę su `modelToNative=` ir `modelOver=`;
   - atlaso eilutę su `binding=`.

Sustota prieš savininko patikrą.
