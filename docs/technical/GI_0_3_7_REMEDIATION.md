# Phoenix Ultra GI 0.3.7 · nepavykusios gyvos patikros analizė ir GI architektūros pakeitimas

**Data:** 2026-12-23. **Vykdė:** Claude.

**Būsena:** paketas paruoštas, bet neįdiegtas. Gyvai nepatikrinta. Darbas sustabdytas prieš įdiegimą ir gyvą patikrą, kaip nurodyta.

**Paketas:** `E:\AI-Projects\FortressCraft-Phoenix-Ultra-GI\releases\testing\v0.3.7\Phoenix-Graphics-GI-0.3.7.zip`, SHA-256 `590F0A5C3A76F4F9F7F4B42DE376E6C9086DC36EBA38EC8D3A1094B0ED83A23C`.

**Šaltiniai ir patikros:**

| Kas | Kur |
|---|---|
| Šaltiniai | `AstraF11/Cave037` |
| Skaitinis etalonas | `AstraF11/Cave037/Reference` |
| Shader rinkinio projektas | `build/Cave037Builder` |
| Patikrų žurnalai | `logs/2026-12-23-gi037` |

## 1. Išvada

Supervizoriaus FAIL verdiktas pagrįstas. 0.3.6 GI turėjo dvi nepriklausomas esmines klaidas. Abi nustatytos skaitiniais įrodymais, ne spėjimu.

1. **Mėlyna šviesa: paletės klaida.** Bloko albedas buvo imamas iš veidrodiškai apverstos atlaso eilutės.
   - Žaidimo `TerrainUVCoord` eilutes skaičiuoja nuo atlaso vaizdo viršaus, o Unity tekstūros v koordinatė didėja nuo apačios.
   - 0.3.4–0.3.6 naudojo `y / H` be apvertimo. Todėl visos 0–13 plytelės (žolė, uola, smėlis ir kt.) gavo nenaudojamos apatinės juostos spalvą.
   - Matuota iš žaidimo atlaso TB_diffuse (2044×4088, sRGB). Atlasas išskleistas tik į laikiną aplanką, į projektą nekopijuotas.

   | Plytelė | 0.3.6 vidurkis | Teisingas vidurkis |
   |---|---|---|
   | Uola 1 | 0,136 / 0,067 / 0,619 | 0,054 / 0,044 / 0,035 |
   | Žolė 0 | 0,090 / 0,073 / 0,668 | 0,031 / 0,088 / 0,013 |
   | Smėlis 12 | 0,104 / 0,097 / 0,888 | 0,401 / 0,258 / 0,087 |
   | Sniegas 25 | 0,000 / 0,109 / 1,000 | 0,784 / 0,871 / 0,922 |

   Savininko 0.3.6 žurnale ROI albedas (0,1404 / 0,0938 / 0,8625) sutampa su apversta juosta 0,013 tikslumu. Balta roboto šviesa, padauginta iš šio albedo, ir tapo mėlyna. Ankstesniame STATUS teiginys „mėlyna spalva savaime nepatvirtina defekto“ dabar patikslintas: defektas patvirtintas.
2. **Beveik juoda GI: šviesos šaltinių nebuvo.** 0.3.6 neturėjo šviesos šaltinių injekcijos.
   - Spinduliuotė buvo imama tik iš kameros vaizdo, iš ekrane matomų paviršių.
   - Savininko žurnale buvo 31 apšviesta ląstelė iš 2 097 152 lango ląstelių.
   - Už ekrano esanti šviesa dingdavo per ≤ 2,5 s.
   - Spindulys, pataikęs į nestebėtą paviršių, grąžino 0.
   - Iš esmės toks metodas negali duoti šviesos už kampo ar nuo nematomų paviršių. Intensyvumo didinimas iki 8× tik padidino klaidingą mėlyną signalą.

**Ekspozicija ir kompozicija buvo teisingos.** Žurnale prognozuotas ir išmatuotas priedas sutapo santykiu 1,000. HDRP ekspozicija taikoma vieną kartą. Todėl šios dalys nepakeistos.

**Supervizoriaus ribojimų laikytasi:**
- GI neimituojama aplinkos šviesa, ekspozicija ar spalvų korekcija.
- 8× riba nekeista.
- Meniu ir visi grafikos valdikliai išlaikyti.
- Stabili 0.3.3 versija, Stationeers Ultra GI, Quest Assistant ir Block Stack 10K nepakeisti.
- Steam Workshop nenaudotas.

## 2. Architektūros auditas pagal užduoties punktus

| Punktas | Rezultatas |
|---|---|
| Spinduliuotės injekcija | **Klaida.** Injekuota tik kameros spalva iš matomų paviršių, šviesos šaltiniai nenaudoti. Pakeista: tiesioginė apšvieta iš žaidimo `Light` komponentų pasaulio erdvėje. |
| Pasaulio erdvės aprėptis | **Klaida.** 31 ląstelė iš 2 mln. Dabar apskaičiuojami visi gaunantys paviršiai 128³ lange (sintetiniame urve 298 575 paviršiai). |
| Šviesa už ekrano | **Klaida.** Nematoma šviesa buvo prarandama. Dabar skaičiavimas nepriklauso nuo kameros. Testas 6: ekrane matoma siena gauna 0,109 lx atspindį nuo už ekrano esančios sienos, o 0.3.6 ekrano modelis gauna 0. |
| RGB kanalai | **Be klaidos.** Kanalai apdorojami nepriklausomai. Mėlynumas kilo iš albedo, ne iš kanalų sukeitimo. Testas 2: šviesos santykis 1 : 0,25 : 0,05 išlieka. Spalvotos grindys perduoda savo spalvą lubom. |
| HDRP ekspozicija ir spalvų erdvė | **Be klaidos.** Kompozicija sutampa santykiu 1,000. Atlasas yra sRGB, todėl skaitant gaunamos tiesinės reikšmės. Šviesos spalva imama tiesinė (`color.linear`), kaip HDRP `finalColor`. |
| Reljefo medžiagos ir emisija | **Klaida dėl atlaso orientacijos, ištaisyta.** Švytinčių blokų emisija nenaudojama (ribojimas, 5 skyrius). |
| Požeminis saulės slopinimas | Žaidimo `SunControl` mažina saulės intensyvumą pagal gylį ir nustato 0, kai `CurrentRoomID != -1`. 0.3.7 kiekvieną kadrą skaito esamą intensyvumą, todėl GI elgiasi kaip žaidimas: kai žaidimo saulė lygi 0, GI saulės šviesos nėra. Saulė apšviečia paviršių tik tada, kai šešėlio spindulys palieka langą per orą. |
| Slopinimas ir energijos nuostoliai | 0.3.6 energiją mažino keli dirbtiniai daugikliai, istorijos blėsimas ir ribojimai. 0.3.7 yra energiją taupantis modelis. Uždaroje patalpoje ΣE_i = ΣE_d·ρ/(1−ρ): ρ = 0,5 duoda 1257,5 prieš 1257,8, ρ = 0,8 duoda 5030 prieš 5031. |
| Diagnostikos interpretacija | Skaičiai „Lit 41 / new 37“ yra ląstelių skaičiai, ne apšviestų pikselių skaičiai. Nenuliniai GPU skaitikliai nebuvo GI įrodymas. Dabar rodoma: šviesų skaičius, gaunantys ir tiesiogiai apšviesti paviršiai, paviršiai, apšviesti tik atspindžiu („bounce“). Indikatorius tikrina skaitiklių tarpusavio nuoseklumą ir praneša priežastį, pvz. „no light sources reach the window“. |

## 3. Stationeers Ultra GI palyginimas (tik skaityta)

Stationeers Ultra GI veikia kitokiomis sąlygomis: BepInEx ir įprasta (built-in) vaizdavimo grandinė. Tai paprastas ekrano erdvės spalvos surinkimas ir suliejimas su ryškumo rezervo („headroom“) koregavimu. Jame nėra vokselių, šviesos injekcijos, sklidimo ir pasaulio erdvės paviršių.

Todėl iš jo perkelti nėra ko. Jis turi tą pačią esminę ribą, kuri sužlugdė 0.3.6: šviesa imama tik iš ekrano. Be to, jis naudoja ekspozicijos tipo koregavimą, kurį ši užduotis draudžia. Stationeers kodas nekopijuotas ir nekeistas.

## 4. Naujas GI posistemis

1. **PhxGiDirect.** Skaičiuoja tiesioginę apšvietą E_d kiekvienam bloko paviršiui lange iš iki 32 žaidimo šviesų.
   - Šviesos šaltiniai: saulė, ARTHER, mašinų ir žaidėjo šviesos.
   - Taikomos HDRP 17.2 formulės, paimtos iš išleisto HDRP DLL šaltinio:
     - slopinimas (min(1/d, 100)·window)²;
     - prožektoriaus kampo mastelis ir poslinkis;
     - `lightDimmer` ir `affectDiffuse`;
     - išnykimas atstumu;
     - kryptinė šviesa be HD duomenų dauginama iš π.
   - Šešėlis tikrinamas vokselių DDA spinduliu.
2. **PhxGiGather.** Renka netiesioginę apšvietą E_i: 4/8/12 kosinusu svertų pusrutulio spindulių iki 32 blokų.
   - Pataikius į paviršių, naudojama jo spinduliuotė ρ/π·(E_d + E_i). Taip kas kadrą pridedamas dar vienas atspindys.
   - Kaupimas eksponentiniu vidurkiu, τ = 0,12 s.
   - Duomenys saugomi pasaulio koordinatėse toroidiniame buferyje. Pasislinkus langui, senoji naujų ląstelių E_i nenaudojama.
3. **PhxGiTrace.** Kiekvienam pusės raiškos pikseliui paimama jo bloko paviršiaus E_i/π, bilinijiniu būdu interpoliuota tarp gretimų plokštumoje esančių paviršių.
   - Kompozicija nepakeista: albedas × E_i/π × ekspozicija × intensyvumas.
   - Tiesioginę šviesą jau piešia HDRP, todėl pridedama tik netiesioginė.
4. **Paletė** ima teisingas atlaso eilutes (`GiAtlasUv`).

**GPU atmintis:** 124 MiB prie 4K raiškos, riba 192 MiB.

**Pakeisti failai:** `PhoenixGI.hlsl`, `PhoenixCapability.compute`, `PhoenixShaderContract.cs`, `Gi.cs`, `World.cs`, `Indicator.cs`, `Center.cs` (tik etiketė „bounce“), versijos eilutės.

**Nauji failai:** `GI/LightMath.cs` (be Unity priklausomybių), `GI/Lights.cs`, `Reference/*`.

## 5. Patikros (neprisijungus prie žaidimo)

Įrankiai:
- **Etalonas.** `Reference/Transport.cs` yra nepriklausomas CPU atkartojimas su tais pačiais maišos ir RGB9E5 skaičiavimais. Gamybiniai `LightMath.cs` ir kontraktas kompiliuojami nepakeisti.
- **GPU vykdymas.** `Reference/GpuHarness` paleidžia tuos pačius FXC (cs_5_0 /O3) sukompiliuotus branduolius šio kompiuterio RTX 4090 per D3D11. Visi resursai susiejami pagal vardus per D3DReflect.

| Patikra | Rezultatas |
|---|---|
| 1. Balta šviesa ant neutralaus paviršiaus | E_d 8,156 prieš analitinį 8,165 lx. R = G = B. Atspindys neutralus. L = ρ/π·E. |
| 2. Spalvota šviesa ant neutralaus paviršiaus | Santykis 1 : 0,25 : 0,05 išlieka. Pilkos sienos atspindi tą pačią spalvą. Spalvotos grindys (0,6 / 0,3 / 0,1) nudažo lubas. |
| 3. Šviesa už kampo | Šoninėje sienoje E_d = 0. E_i lygi 0,224 → 0,055 → 0,015 → 0,006 ir mažėja tolstant. 8 spinduliai skiriasi nuo 32 spindulių etalono < 8 %. |
| 4. Kieta siena | Už vieno bloko sienos ir už įstrižinės sienos, kurios blokai liečiasi tik briaunomis, visi 990 paviršių lygiai 0. |
| 5. Visiškai uždara ertmė | 80 paviršių ertmėje apšviestoje salėje lygiai 0. |
| 6. Už ekrano apšviesta geometrija | Ekrane tiesiogiai apšviestų paviršių nėra. Visi 1477 matomi paviršiai gauna atspindį. 0.3.6 ekrano modelis gauna 0. |
| Energija | Spinduliuojamas srautas 4πI: 1257,75 prieš 1256,64 lm. Uždaros patalpos balansas tenkinamas (2 skyrius). |
| Saulė | Atvira žemė 50 lx. Po stogeliu šešėlis, bet yra atspindys 2,31 lx. Uždaras urvas po žeme lygiai 0. |
| Vienetų testai | RGB9E5, atlaso orientacija, HDRP šviesų formulės, atmintis, branduolių sąrašas. |
| GPU prieš CPU | E_d visiems paviršiams sutampa tiksliai (santykinė paklaida 0). ΣE_i sutampa 0,1 % tikslumu. Tamsios sritys ir GPU lygiai 0. |
| **Iš viso** | **71/71** (43 CPU, 28 GPU) |

**Sintetinis tankus urvo langas** (298 575 paviršiai, 13 šviesų, RTX 4090): tiesioginė šviesa 0,23 ms. Netiesioginė 0,59 / 1,11 / 1,57 ms su 4 / 8 / 12 spindulių. Tai ne žaidimo matavimas.

**Kitos patikros:**
- `Shaders.ps1`: 20/20. FXC ir DXC kompiliuoja 6 branduolius. Direct ir Gather neskaito jokios tekstūros. Trace skaito tik gylio ir normalių tekstūras. Kameros spalvos neskaito joks branduolys.
- Valdymo centro regresija sutampa su 0.3.6: 10 testų rinkinių, 30 adapterio patikrų, 73 pasaulio ir paletės patikros.
- DLL: 0 įspėjimų.
- Unity rinkinys paleistas paketiniu režimu, kaip 0.3.4–0.3.6. Abu generavimai identiški. Shader įspėjimai tik Vulkan: 74, 0.3.6 turėjo 34. D3D įspėjimų ir klaidų nėra.
- Release tikrintuvas: TOTAL failures=0.
- Stabilios 0.3.3 ir testinės 0.3.6 ZIP maišos nepakeistos. Visi 80 `AstraF11/Cave036` failų nepakeisti.

## 6. Likę blokuotojai ir nežinomieji

1. **Gyva patikra neatlikta.** Nepatikrinta: ar žaidimo šviesų reikšmės ir padėtys tokios, kokių tikimasi (žurnalo eilutė `lights used=…`), galutinis vaizdas, spalvos, stabilumas judant ir kasant, našumas 4K raiška.
2. **Tamsi uola.** Uolos albedas apie 0,05, todėl atspindys nuo uolos yra apie 5 % tiesioginės šviesos. Tamsiame uolos urve fiziškai teisinga GI esant 1× bus subtili. Ji ryškesnė prie smėlio, sniego, metalo ir šviesių paviršių.

   Priėmimo kriterijus „natūrali netiesioginė šviesa esant ~1×“ tamsiame uolos urve gali atrodyti silpnai. Tai fizika, ne klaida, ir dirbtinai ji nestiprinta. Spręsti savininkui ir supervizoriui.
3. **Šviesos šaltiniai:**
   - Švytintys blokai (magma, kristalai) ir dangaus šviesa nėra šaltiniai. Atviroje vietoje šviečia tik saulė.
   - Ploto, dėžės ir piramidės šviesos praleidžiamos.
   - Naudojamos daugiausia 32 šviesos.
4. **Geometrija ir medžiagos:**
   - Blokai laikomi kubais. SmartCubes glotninimas ir dažyti blokai neatsižvelgiami.
   - Permatomumas imamas iš žaidimo blokų požymių.
5. **Ribos:**
   - Spinduliai iki 32 blokų, langas 128 blokai.
   - Atspindys vėluoja apie 0,12 s.
   - Viena reikšmė vienam paviršiui, todėl smulkūs šešėliai paviršiaus viduje nematomi.
   - Gather branduolys atnaujina duomenis vietoje. Tai suderinama su CPU Jacobi modeliu ir konverguoja į tą patį rezultatą (žr. GPU prieš CPU patikras), tačiau kadro triukšmas šiek tiek skiriasi.
6. **Našumas žaidime nematuotas.** Visas langas skaičiuojamas kiekvieną kadrą.
7. Lango poslinkio logika patikrinta tik peržiūrint kodą. Skaitiniuose testuose langas nejuda.

## 7. Gyva patikra (tik gavus atskirą leidimą)

Procedūra yra `releases/testing/v0.3.7/STATUS.md`, skyriuje „Savininko patikra“. Pagrindiniai klausimai:
- ar roboto šviesa po GI lieka balta;
- ar šviesa matoma už kampo;
- ar uždaryta ertmė lieka juoda;
- ar apšvieta išlieka pasukus kamerą;
- kokie kadro laikai 4K raiška su OFF ir ON.

## 8. Ką agentas darė ir ko nedarė

**Darė:**
- skaitė žaidimo failus (Assembly-CSharp dekompiliavimas, TerrainData.xml, atlasas) tik į laikiną aplanką;
- paleido Unity paketiniu režimu shader rinkiniui sukurti;
- paleido D3D11 testą vietiniame GPU, be žaidimo.

**Nedarė:**
- nediegė paketo, nepaleido žaidimo ir Steam;
- nepublikavo ir nekeitė žaidimo failų;
- nekeitė `docs/evidence/**` ir galimybių studijos;
- neviešino Player.log. Iš jo panaudotos tik apibendrintos skaitinės reikšmės.
