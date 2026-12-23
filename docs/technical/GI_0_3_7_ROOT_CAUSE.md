# Phoenix Ultra GI 0.3.7 · kodėl nematyti pagerėjimo: priežasties analizė

**Data:** 2026-12-23. **Vykdė:** Claude.

**Būsena:**
- Naujas paketas nekurtas.
- Niekas neįdiegta ir nepaleista: nei žaidimas, nei Steam, nei Unity.
- Shader ir mod kodas nekeistas.
- Pridėtas tik offline diagnostikos įrankis `AstraF11/Cave037/Diagnose` (nediegiamas) ir šis dokumentas.

**Įrodymai:** `logs/2026-12-23-gi037-rootcause/`

| Failas | Turinys |
|---|---|
| `installed-hashes.txt` | Įdiegtų failų SHA-256 palyginimas su paketu |
| `live-0.3.7-gi-lines.txt` | GI eilutės iš savininko žurnalo. Tik skaičiai, be kelių. Žaliavinis `Player.log` liko privatus. |
| `diagnose.txt` | 23 GPU patikros |
| `dxbc/` | Branduoliai, kurių baitai sutampa su 0.3.7 patikros kompiliacija |

Įrodymų rūšys žymimos taip:
- **[gyva]**: savininko 0.3.7 sesijos žurnalas;
- **[GPU]**: gamybiniai PhxGiClear / PhxGiDirect / PhxGiGather branduoliai, offline vykdyti RTX 4090 per `GpuHarness.exe`;
- **[išvada]**: apskaičiuota iš šių duomenų su nurodyta prielaida.

## 1. Išvada

1. **Išbandyta būtent 0.3.7.**
   - Visi trys įdiegti failai baitas į baitą sutampa su `releases/testing/v0.3.7`.
   - Žurnale yra „Control Center 0.3.7 experimental registered“ ir `contract=0.3.7-gi`.
2. **Grandinėje šviesa neprarandama.**
   - Tiesioginė apšvieta įterpiama. Rinkimas tausoja energiją: ΣE_i/ΣE_d atitinka uždarą formulę ρ/(1−ρ) 0,3 % tikslumu.
   - RGB kanalai teisingi, kryžminio nutekėjimo 0.
   - Kompozicija atitinka prognozę santykiu 1,000.
3. **Matomo efekto nėra dėl fizikos, ne dėl klaidos.** Uolos albedas tamsus: ρ ≈ 0,03–0,05 (paletė); ROI A 0,0315, uolos plytelės vidurkis 0,054.
   - Pirmasis atspindys sugeria 95–97 % šviesos.
   - Visi atspindžiai kartu prideda tik ρ/(1−ρ) = 3,3–5,7 % tiesioginės šviesos.
   - Gyvai išmatuota [gyva]: esant 8× diagnostiniam stiprinimui ROI A pikselis šviesesnis +74–77 %, vadinasi, esant 1× tik apie +9,6 %. Akis to neskiria.
4. **Antroje vietoje (B) GI lygiai 0.** Taip yra todėl, kad ten nėra šviesos, kurią būtų galima atspindėti.
   - HDRP ROI pikselis: 0,00089 eksponuotas, ≈3·10⁻⁵ neeksponuotas (beveik juodas, 70× tamsesnis nei A). Saulė po žeme išjungta (`directional=0`).
   - Paskutinė sesijos dalis, kurioje buvo bandomi intensyvumo ir spindulio ilgio slankikliai, vyko būtent čia.
5. **Architektūros keisti nereikia.**
   - 0.3.7 jau yra 3 etape siūloma architektūra: pasaulio erdvės vokselizacija iš žaidimo blokų, nepriklausoma nuo kameros, su šviesų įterpimu ir užstojimu.
   - Bet kokia energiją tausojanti GI (HDRP SSGI/RTGI, path tracing) tokiai medžiagai duotų tą patį ρ/(1−ρ).
6. **Liko vienas nepatikrintas prielaidos taškas:** ar HDRP reljefui naudoja tą patį albedą kaip mūsų paletė (TB_diffuse plytelės vidurkį). Tai vienintelis likęs būdas, kuriuo GI galėtų būti tikrai per silpna. Jį galima patikrinti tik gyvu matavimu (6 skyrius).

## 2. 1 etapas: kuri versija išbandyta

| Failas | Įdiegtas SHA-256 | v0.3.7 paketas |
|---|---|---|
| `mod.config` | `984BAB00…52C1A5` | sutampa |
| `plugin_InferSSD.PhoenixReflections.dll` | `6A5F2A3D…C23C23` | sutampa |
| `GI/phoenix_ultra_gi_shaders.bundle` | `3736F413…434DE4` | sutampa |

- **Įdiegtas aplankas:** `%LOCALAPPDATA%\ProjectorGames\FortressCraftPhoenix\Mods\InferSSD.PhoenixReflections\1`. Jame yra tik 3 failai, papildomų ar senų nėra.
- **Žurnalai:**
  - `Player.log` (2026-12-23 09:24 UTC) yra 0.3.7 sesija.
  - `Player-prev.log` (03:20 UTC) yra ankstesnė 0.3.6 sesija (`contract=0.6.5-t3`).
- **Kas pasikeitė nuo 0.3.6:**
  - Radiacija nebeimama iš kameros vaizdo. Ją skaičiuoja `PhxGiDirect` iš žaidimo `Light` komponentų (HDRP 17.2 vienetai ir slopinimas, DDA šešėliai).
  - `PhxGiGather` renka kelis atspindžius per pasaulio erdvės paviršių talpyklas (RGB9E5, 128³).
  - `PhxGiTrace` tik nuskaito paviršiaus E_i/π.
  - Paletės atlaso eilutės apverstos, todėl dingo mėlynas albedas.
  - Kompozicija, ekspozicija, 8× riba ir meniu nepakeisti.

**0.3.6 ir 0.3.7 palyginimas [gyva]**, ROI centre, Normal režimas, 8×:

| | 0.3.6 | 0.3.7 (A) |
|---|---|---|
| ROI albedas (paletė) | 0,140 / 0,094 / 0,863 (mėlynas) | 0,034 / 0,033 / 0,017 (rudas) |
| ROI netiesioginė E_i/π | ≈3·10⁻⁵ … 6,7·10⁻⁵ | 0,0090–0,0106 (≈300× daugiau) |
| GI priedas prie pikselio | +6,7 % | +74–77 % |

Mėlynos spalvos klaida gyvai ištaisyta. Netiesioginė apšvieta dabar šilta: R > G > B. Iš šešių stipriausių šviesų žurnale penkios yra žaidimo „External Spot“ šviesos. Jų spalva pagal pačius `Light` komponentus yra žydra (257 / 711 / 879). Jų atspindys žydras pagrįstai. Baltoji ARTHER navigacijos šviesa yra neutrali (187 / 178 / 187).

## 3. 2 etapas: kur prarandama netiesioginė šviesa

### 3.1 Dvi gyvos vietos [gyva]

| Rodiklis | A (kadrai 3460–4497) | B (kadrai 6924–7950) |
|---|---|---|
| Lango priimantys paviršiai | 71 998 | 71 998 |
| Šviesos (naudota / rasta) | 32 / 336, kryptinių 0 | 32 / 336 |
| Tiesiogiai apšviesti paviršiai | 2 715 (3,8 %) | 2 465–2 751 |
| `directMax` | 109 | 2 360–2 929 |
| Apšviesti iš viso / tik atspindžiu | 16 517 / 13 802 | 31 847 / 29 340 |
| `indirectMax` | 6,2–7,0 | 58–61 |
| Ekrano tekseliai su paviršiumi | 1 960 082 | 2 072 646 |
| Iš jų E_i > 0 | 1 960 081 (100 %) | **0** |
| ROI HDRP pikselis (iki GI, eksponuotas) | 0,079 | 0,00089 |
| ROI E_i/π | 0,0090 | 0 |
| ROI priedas 8×, išmatuota / prognozė | +74–77 %, santykis 1,000 | 0 |
| Ekspozicija | 26,67 (pastovi, tikėtina riba) | 26,67 (pastovi, tikėtina riba) |

- **B yra ne klaida.** Kiekvienas matomas paviršius klasifikuotas, bet nė viename nėra apšvietos (E_i = 0). Tuo pat metu pati HDRP rodo beveik juodą vaizdą: ROI pikselis 70× tamsesnis nei A ir neeksponuotas ~3·10⁻⁵.
- **Ką tai reiškia:** per 32 ląstelių spindulio ilgį nuo matomų paviršių nėra apšviesto paviršiaus.
- **Kodėl tai rodo teisingą veikimą:** apšviesti paviršiai lange egzistuoja (31 847), tik ne matomoje srityje. GI pasaulio erdvėje veikia ir už ekrano. Šviesos, kurios nėra, ji neperneša.

### 3.2 Energija kiekviename etape

| Etapas | Matavimas | Nuostolis |
|---|---|---|
| Šviesos srautas → E_d | ΣE_d = 4πI: 1257,75 / 1256,64 lm [GPU, 0.3.7 regresija] | 0 % |
| Kanalai | balta, raudona, žalia ir mėlyna: E_d = spalva × I/d² (8,156 / 8,165) [GPU, D1] | 0 % |
| Šešėlis | siena ir uždara ertmė lygiai 0 [GPU] | fizikinis |
| **E_d → atspindys** | radiacija = ρ/π·E. Esant ρ = 0,0315, sugeriama 96,8 % | **fizikinis, pagrindinis** |
| Gather, visi atspindžiai | ΣE_i/ΣE_d = 0,03261 / 0,03252 (ρ = 0,0315) … 3,988 / 4 (ρ = 0,8) [GPU, D2] | ≤ 0,3 % |
| Spindulio ilgis 32 ląstelės | uždarame urve surenkama 99,1 % (48 ląstelių atžvilgiu) [GPU, D3] | 0,9 % |
| Gyvas langas | 67,9 % spindulių pataikė į paviršių, 32,1 % grąžino 0 (atvira erdvė arba lango kraštas) [gyva] | iki 32 % gyvame lange, viršutinė riba; žr. žemiau |
| Trace | 100 % apšviestų tekselių A vietoje [gyva] | 0 % |
| Kompozicija → HDRP spalva | išmatuota / prognozė 1,000 (Normal) [gyva] | 0 % |

**Gyvo lango 32 % pastaba:** šie spinduliai realybėje pataikytų į tolimesnę tamsią uolą. Esant ρ ≈ 0,03, jų įnašas būtų dar ~30× mažesnis. Todėl šis nuostolis matomumo nekeičia.

### 3.3 Albedo įtaka matomumui [GPU, D2]

Testas: uždaras triukšmo urvas, 377 146 paviršiai, 12 šiltų šviesų, saulės nėra (kaip gyvai).

| ρ | ΣE_i/ΣE_d | ρ/(1−ρ) | Mediana E_i/E_d (apšviesti) | Paviršių su ≥ +25 % | Stiprinimas +25 % medianai |
|---|---|---|---|---|---|
| 0,0315 (ROI A) | 0,0326 | 0,0325 | 0,036 | 7,8 % | 7,0× |
| 0,054 (uolos vidurkis) | 0,0572 | 0,0571 | 0,063 | 12,2 % | 3,9× |
| 0,11 (ROI B) | 0,124 | 0,124 | 0,141 | 28,2 % | 1,8× |
| 0,25 | 0,334 | 0,333 | 0,404 | 72,0 % | 0,62× |
| 0,5 | 1,002 | 1 | 1,32 | 98,6 % | 0,19× |
| 0,8 (sniegas ≈ 0,78–0,92) | 3,99 | 4 | 5,80 | 100 % | 0,04× |

**Gyvo rezultato atitikimas [gyva ir išvada]:** gyvas ROI A rezultatas esant 1× yra +9,6 %. Tai ta pati eilė kaip modelio 3,6–6,3 %. ROI yra šviesos kūgio pakraštyje, todėl jo santykis didesnis už medianą.

**Kodėl ekrano diagnostiniai vaizdai tokie [gyva]:**
- „Indirect lighting only“ rodo E_i/π × ekspozicija × 8 be albedo: (1,86 / 1,53 / 1,26), t. y. šviesu.
- „Final GI contribution“ rodo tą patį, padaugintą iš albedo: (0,069 / 0,055 / 0,024), t. y. juoda.
- Santykis ≈ 27 = 1/ρ.

Taigi šviesa į paviršių atkeliauja. Tamsi uola grąžina tik ~3 % jos, lygiai kaip ir HDRP tiesioginės šviesos. Todėl ekspozicija ir taip nekyla aukščiau 26,67 (tikėtina automatinės ekspozicijos riba [išvada]).

### 3.4 Kiti 2 etapo punktai

- **RGB kanalai [GPU, D1, 18 patikrų]:**
  - Balta, raudona, žalia ir mėlyna šviesa: E_d tik skleidžiamuose kanaluose. Kituose kanaluose lygiai 0 visuose 2 166 paviršiuose, ir E_d, ir E_i.
  - Kiekvieno kanalo ΣE_i/ΣE_d = 1,003 (ρ = 0,5).
  - Raudonos, žalios ir mėlynos grindys: lubų atspindys turi grindų kanalą (0,0477 prieš 0,0039).
- **Albedas [gyva]:** ROI A (0,034 / 0,033 / 0,017), ROI B (0,124 / 0,108 / 0,087). Neutralūs arba rudi, mėlynos nebėra. sRGB dekoduojamas vieną kartą: aparatinis sRGB, `_PhxGiFrame.w = 0`.
- **Normalės ir paviršių klasifikacija [gyva]:** ROI priimta 100 %, viso kadro 94,5–100 %. 5,5 % sudaro ne blokų pikseliai (mašinos ir objektai).
- **Pasaulio aprėptis ir šviesa už ekrano:**
  - Visi 71 998 lango paviršiai apdorojami kiekvieną kadrą, nepriklausomai nuo kameros [gyva].
  - Offline: 1477 / 1477 matomų paviršių gauna šviesą nuo nematomų [GPU, 0.3.7 regresija].
- **Kompozicija prieš ir po HDRP [gyva]:** Normal režime išmatuota / prognozė 1,000. Ekspozicija padauginama teisingai.
- **Saulės slopinimas [gyva]:** visuose 0.3.7 šviesų įrašuose `directional=0`, ARTHER `sun=0`.
  - Žaidimas po žeme saulę išjungia pats, todėl ir HDRP tiesioginės saulės nerodo.
  - Įterpti saulę, kurios žaidimas nepiešia, reikštų sukurti šviesą iš niekur. Tai būtų klastotė, ne GI.

### 3.5 Tiksli vieta, kur prarandama šviesa

**Prarandama ne grandinėje, o pirmajame difuziniame atspindyje nuo uolos (ρ ≈ 0,03).** Tai fizikinis medžiagos dydis, ir jį taiko pati HDRP. Visi skaičiavimo etapai energiją perduoda be nuostolių: ≤ 0,3 %, kompozicija 1,000.

## 4. 3 etapas: architektūros sprendimas

- **Ekrano priklausomybės nebėra nuo 0.3.7.**
  - Tiesioginė šviesa ir atspindžiai skaičiuojami pasaulio erdvėje iš žaidimo blokų (`WorldFrustrum` segmentų) ir `Light` komponentų, su DDA užstojimu.
  - Ekrano buferiai (gylis ir normalė) naudojami tik paskutiniame žingsnyje: nustatyti, kuriam paviršiui priklauso pikselis. Taip daro bet kuri GI.
  - Taigi 3 etape siūlomas „world-space terrain voxelization“ jau įgyvendintas ir patikrintas.
- **Pakeitus architektūrą, rezultatas nepasikeistų.**
  - Ribą nustato ρ/(1−ρ), o ne algoritmas.
  - Net idealus path tracing tamsiam urvui duotų +3–6 %.
- **Stationeers Ultra GI (tik skaityta, nekeista):**
  - Tai ekrano erdvės, built-in pipeline sprendimas.
  - Jo kompozicija (`src/Shaders/ScreenSpaceDiffuseGI.shader`: kaimynų scenos spalvos rinkimas eilutėse 96–102, kompozicija eilutėse 178–182) prie pikselio prideda kaimynų scenos spalvą × intensyvumas × „headroom“, **nepadaugintą iš gaunančio paviršiaus albedo**.
  - Tai lygiai mūsų „Indirect lighting only“ vaizdas: 1/ρ ≈ 30× ryškiau už fizikinę vertę, t. y. sukurta energija.
  - Todėl ten efektas matomas. Brief tai draudžia, todėl perkelti nėra ko.
- **Sprendimas:**
  - 0.3.7 transporto nekeisti ir naujos shader versijos neruošti.
  - Nedidinti stiprinimo, ambient šviesos ar ekspozicijos.

## 5. Likę nežinomieji

1. **HDRP reljefo albedas lyginant su palete.**
   - Paletė yra TB_diffuse plytelės vidurkis. Ar žaidimo reljefo shaderis jo nedaugina iš atspalvio, viršūnių spalvos ar detalių tekstūros, nepatikrinta.
   - Jei HDRP albedas būtų, pvz., 3× didesnis, mūsų atspindys būtų 3× per silpnas, ir tai būtų tikra klaida.
2. **Šviesos vienetų mastas.**
   - Patikrinta [išvada]: ROI A HDRP apšvieta ≈ π·(0,079/26,67)/0,0315 = 0,295 lx (jei HDRP albedas lygus paletei).
   - Mūsų E_i = 0,028 lx, t. y. 9,6 %. Modelis prognozuoja 3,6–6,3 %.
   - Vadinasi, mūsų E_d ir HDRP apšvieta sutampa maždaug 3 kartų tikslumu. Tai atmeta 4π (12,6×) vienetų klaidą į bet kurią pusę, bet tik su 1 punkto prielaida.
3. **B vietos šviesos.** 32 šviesų sąrašas B vietoje nebuvo įrašytas: žurnalas jį rašo tik pasikeitus skaičiui. Tačiau HDRP vaizdas ten irgi juodas.

## 6. Rekomenduojama kryptis

Kiekvienam žingsniui reikia atskiro savininko leidimo.

1. **Uždaryti 5.1 ir 5.2 vienu gyvu matavimu.**
   - Reikia diagnostinio, vaizdo nekeičiančio paketo su nauju versijos ID.
   - Tame pačiame ROI jis žurnale rašytų:
     - HDRP GBuffer albedą prieš paletės albedą;
     - mūsų E_d prieš HDRP difuzinę apšvietą (π·L/ρ).
   - **Sprendimo slenkstis:** santykis 0,75–1,33 reiškia, kad GI patvirtinta teisinga. Jei HDRP albedas akivaizdžiai didesnis, paletę reikia imti iš HDRP medžiagos. Tai būtų tikras, ne kosmetinis pataisymas.
   - Prieš rašant šį paketą reikia patikrinti, ar custom pass gali skaityti `_GBufferTexture0` (deferred). Tai nepatikrinta.
2. **Peržiūrėti priėmimo kriterijų.** Tai savininko sprendimas.
   - „Matoma natūrali netiesioginė šviesa esant 1×“ tamsios uolos urve fiziškai nepasiekiama be klastojimo.
   - Teisingas testas būtų sniegas (ρ ≈ 0,8), smėlis (0,40) ar šviesios bazės sienos. Ten modelis prognozuoja +40 % … +580 % medianai esant 1×.
   - Testą reikia daryti ten, kur HDRP vaizdas apšviestas, ne B tipo tamsoje.
3. **Ištirti teisėtus trūkstamus šviesos šaltinius.**
   - Emisiniai blokai ir paviršiai (švytinčios rūdos, lempų paviršiai) dabar neįterpiami. Jie fizikiškai apšviestų aplinką.
   - Taip pat reikia peržiūrėti praleistas ploto šviesas (4) ir 32 šviesų ribą.
4. **Nedaryti:**
   - nedidinti 8× ribos, ambient šviesos, ekspozicijos ar spalvų korekcijos;
   - neperkelti Stationeers be-albedo kompozicijos;
   - nekurti naujos eksperimentinės GI versijos, kol 1 punktas neatsakytas.

## 7. Apribojimai ir kas nepadaryta

- Gyvai nieko naujo nematuota, žaidimas nepaleistas. Gyvi skaičiai paimti iš esamo savininko 0.3.7 žurnalo.
- `PhxGiTrace` ir kompozicija offline GPU nevykdyti: jiems reikia HDRP gylio ir normalių. Jų teisingumas pagrįstas gyvu santykiu 1,000 ir 0.3.7 CPU regresija.
- Kadro laikas su GI gyvai: 8,5–9,9 ms 4K kadrui (~100–115 FPS). Atskiro GI pass laiko `ProfilingRecorder` nedavė (`giPass=0 samples`).
- **Saugomi artefaktai:**
  - Stabilus 0.3.3, testing 0.3.6 ir 0.3.7, Cave036 bei integruotas meniu nekeisti.
  - Stationeers Ultra GI, Quest Assistant, Block Stack 10K ir Workshop neliesti.
