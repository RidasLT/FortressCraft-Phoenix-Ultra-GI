# Phoenix Ultra GI 0.3.12 · Normal režimo vaizdo kokybė · 2026-12-23

Autorius: Claude. Bazinė versija: Astra 0.3.11 (`AstraF11/Cave0311`, nepakeista). Darbo kopija: `AstraF11/Cave0312`.
Paketas: `releases/testing/v0.3.12/Phoenix-Graphics-GI-0.3.12.zip`, SHA-256 `32BA40CB66450638A6755A27D387B69CD6BF58C6F3B1160F380839BBC6D7062D`.
Būsena: TESTING. Neįdiegta, žaidimas nepaleistas. Visi skaičiai gauti offline, jei neparašyta kitaip.

## Įrodymų lygiai

| Žymė | Reiškia |
| --- | --- |
| **Žurnalas** | Savininko 0.3.11 sesijos Player.log. Ištrauktos tik GI eilutės: `logs/2026-12-23-gi0312/live-0.3.11/gi-lines.txt`. |
| **Šaltinis** | HDRP 17.2 ir mūsų kodo skaitymas. |
| **Offline** | CPU etalonas ir GPU branduoliai RTX 4090 per D3D11 bandymų programą. Tai ne žaidimas. |
| **Gyvai** | Nėra. 0.3.12 žaidime neveikė. |

## 1. Bazinė versija ir įdiegtos versijos patikra

- **Įdiegta versija (žurnalas ir failai).** Prieš analizę palyginau įdiegtą modą su `releases/testing/v0.3.11`: `mod.config`, DLL ir shader rinkinys sutampa baitų tikslumu. Žurnale `Control Center 0.3.11` ir `contract=0.3.10-gi`.
- **Dinaminė raiška (žurnalas).** Astra pataisa veikė: raiška 0,85–1,00, GI pauzių nėra, `mismatch=0`.
- **Meniu (žurnalas).** 25 atidarymai ir 25 uždarymai paeiliui: 15 savininko, 10 dėl lango fokuso praradimo. Išimčių nėra. Patvirtinto meniu defekto nėra, todėl meniu matomumo logikos nekeičiau.
- **GPU laikas (žurnalas).** 15–18 ms kadro GPU laikas su 128 spinduliais ir 100 %. Tai visas kadras, ne vien GI.

## 2. Savininko sesijos nustatymai (žurnalas)

| Nustatymas | Reikšmė | Poveikis atspindžiams |
| --- | --- | --- |
| Exposure comp. | UI 50 = +5 EV (didžiausia) | Kiekvieną šviesią vietą padaugina 32 kartus |
| Bloom | intensyvumas 1,0, slenkstis 7,1 | Peršviestos vietos tampa baltu švytėjimu |
| Indirect diffuse | 167 % | Natyvus HDRP, ne mūsų GI |
| Spot specular level | 100 % | Vienintelis prožektorius yra roboto `Arther_Light_Navigate` |
| Spotlight highlight softness | 100 % (minRoughness 0,0865) | Atspindys platesnis, bet ne silpnesnis |
| Point specular / softness | 3 % / 50 % | Taškiniai šviesos šaltiniai beveik neturi atspindžio |

- **Uolos medžiaga (žurnalas):** `_MaterialID=1` (standartinė), `_Control=TB_SpecStr` (specular stiprumo tekstūra), `_ReceivesSSR=1`, glotnumo skaliaro nėra.
- **Kadro 11001 ROI matavimas (žurnalas):** natyvi vertė ≈ 0,0009, GI prideda (0,027, 0,156, 0,009). Tai žalsvas papildymas tamsioje vietoje.
- **Žalias fakelas nepateko į žurnalą.** Šviesų ir nustatymų įrašai ribojami ir sesijoje baigėsi ties ≈ 11000 kadru. Ribos nekeičiau.
- **Saulė (žurnalas).** Saulė dreifuoja ≈ 2,4° ir ≈ 2 % kas ≈ 10 s. Tai svarbu GI Stability sprendimui (4 skyrius).

## 3. Ryškūs balti atspindžiai uoloje

### Kas tikrinta

| Šaltinis | Išvada | Lygis |
| --- | --- | --- |
| GI kompozicija | Normal = natyvus vaizdas + Delta, pass 4 One One. GI prideda tik difuzinę netiesioginę šviesą. Specular dalies nėra. | Šaltinis |
| Albedo dekodavimas | HDRP 17.2 `Lit.hlsl` 724 eilutė: GBuffer0 = diffuseColor. Dekodavimas teisingas, metalų specular spalva į GI nepatenka. | Šaltinis |
| Glotnumas | Normal buffer `.a` = perceptualRoughness. Naujas Smoothness vaizdas jį rodo. | Šaltinis |
| Uolos medžiaga | `TB_SpecStr` tekstūra valdo natyvų specular. | Žurnalas |
| Prožektorius | Roboto navigacijos prožektorius, Spot specular level 100 %. | Žurnalas |
| Ekspozicija ir bloom | +5 EV ir bloom peršviečia net silpną specular. | Žurnalas |
| Atspindžio zondai ir SSR | Valdomi esamais Control Center nustatymais. GI jų neliečia. | Šaltinis |

### Išvada

- Balti atspindžiai yra natyvus HDRP tiesioginis specular: roboto prožektoriaus šviesa, atspindėta pagal `TB_SpecStr`, sustiprinta +5 EV ekspozicijos ir bloom.
- **Kodėl Delta jų neturi.** Delta rodo tik mūsų pridėtą difuzinę šviesą. Natyvaus vaizdo, taigi ir natyvaus specular, joje nėra. Todėl Delta negali pakeisti Normal: jame nėra ir tiesioginės šviesos, šešėlių ar tekstūrų atspindžių.
- Tai išvada iš šaltinio ir žurnalo. Kiekvieno šaltinio dalies savininko kadruose neišmatavau.

### Sprendimas

- Naujų „Surface Highlight Intensity / Softness“ valdiklių nepridėjau. Jie dubliuotų esamus: Spot specular level, Spotlight highlight softness, Point specular, Point softness, Direct specular ir SSR.
- Atspindžių globaliai neišjungiau ir medžiagų nekeičiau.
- Pridėjau diagnostikos vaizdą **Surface smoothness (Smooth)**. Jis rodo, kur natyvus glotnumas aukštas (šviesu = aštrūs atspindžiai). GI čia nedalyvauja.

### Rekomendacijos savininkui

1. Spot specular level sumažinti iki 30–50 %. Tai paveikia tik prožektorius.
2. Exposure comp. grąžinti nuo +5 EV link +1…+2 EV. Jei olos per tamsios, padidinti GI Intensity: ji šviesina difuzinę šviesą, bet ne atspindžius.
3. Jei reikia, Direct specular ar SSR sumažinti tik pagal Smooth vaizdą.
4. Palyginti tą patį kadrą su GI OFF: jei atspindžiai lieka, jie natyvūs.

## 4. GI Softness

- **Problema.** 8 spindulių režimu paviršiai margi. 128 spindulių režimu triukšmas mažas, bet 1 m paviršių ribos vis dar matomos.
- **Sprendimas.** Naujas branduolys `PhxGiSmooth` (14-as). Kiekvienam paviršiui jis skaičiuoja normalizuotą Gauso vidurkį per 5 × 5 tos pačios plokštumos paviršių. Įtraukiami tik paviršiai, sujungti per kitus apšviečiamus paviršius (4 kryptimis). Taip filtras nepereina per sieną ar plyšį. Rezultatas rašomas į naują buferį E_s (48 MiB). Trace jį skaito visuose vaizduose, išskyrus Direct.
- **Parametrai.** σ = 1,25 langelio × procentai / 100. Žemiau 0,2 langelio filtras praleidžiamas. Numatyta 50 % (σ 0,625).
- **Tekstūros nesuliejamos.** Glotninama tik šviesa (E_i). Albedo dauginama vėliau, kiekvienam pikseliui.

| Matavimas (offline, roboto ola) | 0 % | 50 % | 100 % |
| --- | --- | --- | --- |
| Margumas, 8 spinduliai | 19,5 % | 12,7 % | 10,2 % |
| Laikinis triukšmas, 8 spinduliai | 15,6 % | 8,4 % | 5,1 % |
| Margumas, 128 spinduliai | 12,8 % | 11,4 % | 9,8 % |
| Laikinis triukšmas, 128 spinduliai | 2,2 % | 1,09 % | 0,62 % |
| Raudono atspindžio pusės spindulys r50 | 6,47 m | 6,53 m | 6,62 m |

- GPU rezultatas sutampa su CPU kopija tiksliai (didžiausias skirtumas 0, 778 paviršiai). Energija kinta +0,13…0,69 %.
- **Siena.** 638 paviršiai už vieno bloko sienos lieka lygiai 0.
- **Tekstūros.** Šachmatų lentos krašto klaida be filtrų 0,0018, su filtrais 0,0014.
- **Kriterijaus pastaba.** 128 spindulių margumą lemia tikri šviesos gradientai. Todėl kriterijų nustačiau po pirmo matavimo: margumas mažėja, o triukšmas sumažėja bent 25 %.

## 5. GI Stability

### Atmestas pirmasis variantas

Pirmasis variantas keitė kaupimo greitį pagal santykinį kadro pokytį (slenkstis K / √spindulių). Matavimas jį atmetė:

- raudonas srautas iškrypo +27 % su 128 spinduliais ir +130 % su 8 spinduliais, nes greitis priklausė nuo triukšmingo įverčio;
- įjungimo, pritemdymo ir perkėlimo reakcija buvo 2–3 kartus lėtesnė.

### Galutinis variantas: pokyčio rutuliai

- **Lėtas kaupimas toli nuo pokyčių.** Paviršiai kaupia lėčiau: τ = 0,12 s × (1 + 7 × procentai / 100), alfa ne mažesnė už 0,01. Lėtesnis greitis naudojamas tik tada, kai jis lėtesnis už bazinį. Istorija saugoma RGB9E5 su atsitiktiniu (dither) apvalinimu, todėl mažos alfos nekrypsta.
- **Greitas kaupimas šalia pokyčių.** C# `GiChangeTracker` atidaro rutulį (šviesos diapazonas + Trace Distance + 1 langelis) senoje ir naujoje vietoje, kai šviesa:
  - atsiranda arba dingsta;
  - pasislenka ≥ 0,1 m;
  - pakeičia spalvą, intensyvumą, diapazoną ar kitą parametrą ≥ 2 %;
  - pasisuka ≥ 1°.

  Rutulio viduje 0,6 s naudojamas 0.3.11 greitis.
- **Saulė** turi plačias ribas: 5° ir 10 %. Jas viršijus, rutulys apima visą langą. Natūralus 2,4° dreifas rutulio neatidaro.
- **Blokų pakeitimas** atidaro rutulį visam langui.
- **Rutulių skaičius.** Daugiausia 8 rutuliai GPU (`_PhxGiChange[8]` cbuffer gale, ankstesni poslinkiai nepakito). Daugiau kaip 64 įrašai sujungiami į vieną globalų rutulį, o likę sujungiami iki 8 pagal mažiausią apimantį rutulį.
- **Nešališkumas.** Greitis nepriklauso nuo triukšmingo įverčio, todėl vidurkis nepasislenka.

| Rodomas mirgėjimas (offline, Softness 50 %) | 0 % | 50 % | 100 % |
| --- | --- | --- | --- |
| 8 spinduliai | 6,88 % | 2,71 % | 1,69 % |
| 64 spinduliai | 1,58 % | 0,68 % | 0,49 % |
| 128 spinduliai | 1,05 % | 0,48 % | 0,37 % |

- **Srautas.** Palyginta su 128 spindulių 0 % etalonu (15,4). 8 spinduliai: 15,59 ir 15,21; 64 spinduliai: 15,36 ir 15,51; 128 spinduliai: 15,31 ir 15,46 (Stability 50 % ir 100 %). Bendra E_i kinta mažiau nei 0,35 %.
- **Reakcija į šviesos pokytį** (kadrai iki 50 % ir 90 % pokyčio, 60 FPS):
  - išjungimas, įjungimas, pritemdymas ir spalvos keitimas į žalią: 5 / 21 visais nustatymais (8 spinduliai, pritemdymas 100 %: 5 / 23);
  - perkėlimas 4 m, 64 spinduliai: 3 / 9, 3 / 8, 3 / 11 (0 / 50 / 100 %);
  - perkėlimas 4 m, 128 spinduliai: 2 / 16, 1 / 17, 2 / 16;
  - perkėlimas 4 m, 8 spinduliai: neišmatuojamas, nes pokytis tik 0,4–2,9 karto viršija triukšmą. Netikrinamas.

## 6. Meniu

- **GI kategorija** rodo tik žaidimo nustatymus: GI Enabled, GI Intensity, Trace Distance, GI Quality, GI Resolution, GI Softness, GI Stability ir informacines eilutes.
- **Diagnostics kategorijos viršuje** yra GI View: Normal, Direct, Indirect, Delta, Albedo, Smooth. Po juo eilutė „Selected view“ trumpai paaiškina pasirinktą režimą.
- **Vaizdas neišsaugomas.** Kiekviena sesija prasideda Normal. Kai įjungtas ne Normal, GI būsena rodo „Diagnostic view … active (Diagnostics)“.
- **Nustatymų failas.** `gi-034.cfg` turi 8 laukus. 5 ir 6 laukų failai įkeliami su numatytomis Softness ir Stability reikšmėmis. Grįžus į 0.3.11, 8 laukų failas atmetamas ir GI nustatymai atstatomi į numatytus.
- **Nepakeista.** Kiti valdikliai, dizainas, individualus atkūrimas ir NumPad /.

## 7. Regresijos apsauga (offline)

| Patikra | Prieš (0.3.11 kopija) | Po (0.3.12) |
| --- | --- | --- |
| `Shaders.ps1` | 25/25 | 28/28 |
| `GiReference` | 140/140 | 148/148 |
| `Acceptance` | 69/69 | 102/102 |
| `Diagnose` | 23/23 | 23/23 |
| `CheckWorld.ps1` | 73 | 73 |
| `Regression.ps1` | 10 rinkinių, 0 įspėjimų | identiška |
| `ModuleTests` | 123 | 161 |
| DLL | 0 įspėjimų, 0 klaidų | 0 įspėjimų, 0 klaidų |
| Unity rinkinys | — | 0 klaidų, antras build identiškas |

- **Bitų tapatumas.** Su Softness ir Stability ties 0 % E_d, Direct ir Albedo sutampa su 0.3.11 branduoliais bitų tikslumu. Smooth vaizdas: 0 iš 144 000 pikselių skiriasi nuo etalono.
- **Išsaugota:** dinaminė raiška, iki 128 spindulių, iki 100 % raiškos, Trace Distance, Intensity, sienų užtamsinimas, pasaulio erdvės apšvietimas, kiti apšvietimo, atspindžių, atmosferos ir spalvų valdikliai, išsaugojimas ir atkūrimas, NumPad /.
- **GI OFF.** Kodas nepakeistas: GI OFF praleidžia kompoziciją ir išvalo istoriją. Gyvai nepatikrinta.
- **Unity įspėjimai.** 132 Vulkan HLSLcc „potentially uninitialized“ įspėjimai (0.3.10: 92). Tai tos pačios rūšys: `PhxGiSmooth` naudoja tas pačias funkcijas.
- **CheckWorld rodymas.** `SUMMARY.txt` rodo „pass=1 fail=1“, nes skriptas išveda vieną eilutę. Tikrasis rezultatas yra `PASS 73`.

Žurnalai: `logs/2026-12-23-gi0312/{baseline,final,unity}`, santrauka `logs/2026-12-23-gi0312/SUMMARY.txt`.

## 8. Našumas (offline, ne FPS)

- **Sąlygos.** Prieš matavimą GPU buvo laisvas (10 %, tik darbalaukio programos). Ollama modelis neįkeltas, InferSSD neveikė.
- **Scena.** Tankus sintetinis olos langas: 298 575 paviršiai, 64 šviesos ir saulė, 5 raundų mediana.

| Gather | 64 spinduliai | 128 spinduliai |
| --- | --- | --- |
| 0.3.11 kelias | 9,581 ms | 22,132 ms |
| Stability 50 % | 10,229 ms | 22,320 ms |
| Stability ir Softness 50 % | 9,809 ms | 22,779 ms |
| Stability ir Softness 100 % | 9,610 ms | 22,728 ms |

- Skirtumai neviršija sklaidos tarp raundų (≈ ±0,6 ms).
- `PhxGiSmooth` užtrunka 0,351 ms (128³ langas). Trace 4K ir 100 %: 0,764 ms (nepakito).
- Tai atskirų branduolių laikas sintetinėje scenoje, ne žaidimo kadro laikas. 4K / 60 FPS žaidime nepatvirtinta.
- Duomenys: `logs/2026-12-23-gi0312/perf-filters.txt`.

**Atmintis:** 238,3 MiB esant 4K ir 100 % (0.3.11: 190,3 MiB; +48 MiB dėl E_s). Biudžetas 256 MiB.

## 9. Ribos ir nežinomi dalykai

- Nieko nepatikrinta žaidime: vaizdas, mirgėjimas, reakcija į fakelą ir FPS.
- Unity `SetComputeVectorArrayParam` į cbuffer masyvą `_PhxGiChange` gyvai nepatikrintas. Jei jis neveiktų, rutuliai būtų nuliniai, ir Stability visur naudotų lėtą greitį. Žurnalo `stability … active=` skaičius rodo tik C# pusę.
- Antras atšokimas už rutulio ribos gali vėluoti iki ≈ 0,5 s (τ esant 50 %).
- Mirgantis žaidimo šviesos šaltinis savo rutulyje nuolat laiko 0.3.11 greitį.
- Blokų pakeitimas ir saulės šuolis 0,6 s naudoja greitą greitį visam langui.
- Šviesų žurnalas ribojamas, todėl vėlai sesijoje pastatytas fakelas gali būti neužfiksuotas.
- Atspindžių priežastys nustatytos iš šaltinio ir žurnalo, ne iš kadro matavimo.
- `PhoenixShaderContract.cs` po rinkinio build gavo dvi C# konstantas saulei. Shader šaltiniai nepakito, rinkinio manifestas sutampa.
- `Center.cs` nėra galiojantis UTF-8. Jį redaguoti tik baitų lygiu.

## 10. Kitas žingsnis

Sustota prieš savininko patikrą. Patikros žingsniai: `releases/testing/v0.3.12/STATUS.md`.
