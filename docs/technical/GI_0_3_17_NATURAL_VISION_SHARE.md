# 0.3.17 · Natural Vision ir Share Settings · techninė ataskaita · 2026-12-23

Šaltiniai: `AstraF11/Cave0317`. Žurnalai: `logs/2026-12-23-gi0317`. **Visi rezultatai yra offline.** Žaidimas šiai versijai nepaleistas, gyvų patikrų nėra.

## 1. Natural Vision

### Kaip veikia

| Dalis | Sprendimas |
| --- | --- |
| Scenos šviesumas | HDRP jau skaičiuoja 128 stulpelių histogramą Eye Adaptation reikmėms. Ji nuskaitoma asinchroniškai, vidurkis skaičiuojamas kaip HDRP (10–90 %) |
| Tamsos lygis | 0, kai scena ≥ −4,5 EV; visas, kai ≤ −8 EV. Kinta pagal „Light to Dark Time“ ir „Dark to Light Time“ |
| Blankumas grįžtant | Atsiranda tik tada, kai akys buvo pripratusios prie tamsos, scena jau šviesi, o ekspozicija dar vėluoja |
| Vaizdas | Dvi HDRP `ColorCurves` kreivės ir `ShadowsMidtonesHighlights` šešėlių spalva. Jos įrašomos vienai kamerai ir po jos grąžinamos. Naujo vaizdo žingsnio nėra |
| Kurie taškai keičiasi | Pagal jų ryškumą ekrane: visas poveikis iki 5 % balto, jokio nuo 25 % |

- Gylis, patalpa ir medžiagos nenaudojami, todėl jokia nešviečianti medžiaga nelaikoma šviesos šaltiniu.
- GI, šviesos, ekspozicija, Bloom ir vartotojo spalvų slankikliai nerašomi. Vartotojo spalvų korekcija veikia kartu su Natural Vision.
- Jei žaidimo zona pati naudoja tas dvi HDRP funkcijas arba histogramos nėra, Natural Vision nesiūlomas, o Eye Adaptation veikia toliau.
- Visada lieka bent 3 % spalvos. Visai pilka įvestis su ACES tonų kreive 16 bitų tikslumu davė juodus taškus. Kokį tikslumą naudoja žaidimas, nežinoma.

### Išmatuota su tikru Unity `LutBuilder3D` branduoliu (RTX 4090)

| Kas | Rezultatas |
| --- | --- |
| Įprasta šviesa, Natural Vision ON | bitų tikslumu kaip OFF |
| Švytintys kristalai ir lempos, 100 % / 100 % | spalvos pokytis 0 % |
| Tamsūs paviršiai, 40 % / 10 % | praranda 21–38 % spalvos |
| Jų ryškumas | pokytis iki 0,02 EV be ACES, iki 0,12 EV su ACES (numatytosios reikšmės), iki 0,17 EV su ACES (100 %) |
| Šviesos slopimas tamsoje | vietinis kontrastas lieka ≥ 94 % |
| Blankumas 20 % | šešėliai pakyla iki 0,27 EV, vietinis kontrastas trumpam krinta iki 66 % (ACES) |
| Blankumas 100 % | iki 1,13 EV, kontrastas iki 34 % (ACES) |
| Pilka spalva, vėsinimas 10 % | 27,27,27 → 26,27,29 |
| Scenos vidurkis, palyginti su HDRP | sutampa iki 0,001 EV |

### Laikas (modelis, 3 s ir 1 s)

| Situacija | Didžiausias blankumas (iš 1) | Blankumas < 10 % po | 90 % spalvų grįžta po |
| --- | --- | --- | --- |
| Išeinama per 1,5 s | 0,65–0,79 | 2,4 s | 1,5 s |
| Išbėgama per 0,75 s | 0,80–0,82 | 1,9 s | 1,3 s |
| Staigus pokytis | 0,59 | 1,3 s | 1,0 s |
| Lempa tamsoje, +1,8 EV | 0,12 | | |

Įeinant į tamsą 90 % pokyčio įvyksta per 3,0 s, vienodai esant 30, 60 ir 144 kadrams per sekundę. Lentelės blankumas dar dauginamas iš „Light Recovery Glare“ (numatyta 20 %).

### Kaina

- GPU: vienas spalvų lentelės perskaičiavimas 2,5–13 µs, tik tuose kadruose, kai prisitaikymas keičiasi. 60 FPS kadras yra 16 700 µs.
- Atmintis: dvi 128 taškų tekstūros (kartu 512 B) ir 512 B nuskaitymas.
- 4K kadrų dažnis žaidime neišmatuotas.

## 2. Share Settings

Kodas: `PUG1-ALL-…`, `PUG1-GI-…` arba `PUG1-EYE-…`, 240, 56 ir 64 simboliai.

| Kode yra | Kode nėra |
| --- | --- |
| Schemos numeris, mod versija, apimtis, nustatymų sąrašo kontrolinis kodas, reikšmės, kontrolinė suma | Live Tuning, GI View ir kita diagnostika, keliai, vardai, bet koks tekstas |

- **Suderinamumas:** priimama tik patikrinta 1 schema. Kita mod versija tinka tik tada, kai sutampa ir schema, ir nustatymų sąrašo kontrolinis kodas (pavadinimai, ribos, tvarka).
- **Prieš taikant** tikrinama: ilgis, simboliai, kontrolinė suma, schema, apimtis, reikšmių skaičius ir kiekvienos reikšmės ribos.
- **Taikymas:** pirmiausia diske išsaugoma grąžinimo kopija (`share-undo.cfg`), tada nustatoma, perskaitoma atgal ir įrašoma į failus. Bet kuri klaida grąžina visas reikšmes.
- Kodai su GI taikomi tik vietiniame vieno žaidėjo žaidime. Kol veikia Live Tuning, importas negalimas. Importas Live Tuning neįjungia.
- Iškarpinė skaitoma tik paspaudus „Paste“, jos tekstas į žurnalą nerašomas.

### Patikros su tikrais nustatymų moduliais (62/62)

| Patikra | Rezultatas |
| --- | --- |
| Eksportas ir importas, 200 atsitiktinių konfigūracijų, 64 nustatymai | visos sutapo |
| Kitos mod versijos su ta pačia schema | priimamos, versija rodoma |
| Schema 0 arba 2, kitas nustatymų sąrašas | atmetama |
| Vienas klaidingas simbolis | aptiktas 336 iš 336 kartų |
| 20 000 atsitiktinių tekstų | visada priežastis, nė vienos programos klaidos |
| Reikšmės už ribų su teisinga kontroline suma | atmestos 274 iš 274 |
| Peržiūra | nekeičia nei reikšmių, nei failų |
| Klaida taikant, 116 vietų | visada grąžinta visa ankstesnė konfigūracija |
| Užrakintas nustatymų failas (4 failai) | ankstesni nustatymai lieka |
| Undo, taip pat iš naujo paleidus | grąžina viską |

GI reikšmės šiame rinkinyje laikomos testo viduje. Tikro GI modulio septynių nustatymų keitimas ir įrašymas tikrinamas atskirai (`ModuleTests`, 175).

Bandymai rado ir vieną klaidą: po nepavykusio įrašymo antras bandymas pranešdavo sėkmę nieko neįrašęs. Pataisyta prieš pakuojant.

## 3. Meniu

- Natural Vision yra kategorijoje „Eye Adaptation“ pagal pateiktą maketą, su dviem antraštėmis.
- „Share Settings“ atidaromas mygtuku apačioje, nes abi kortelių eilutės pilnos.
- Įspėjimo tekstas rodomas raudonai būsenos eilutėje, kuri matoma visada.
- Tekstų pločiai patikrinti su Arial ir Segoe UI. Tikras vaizdas žaidime nematytas.

## 4. Kas nepasikeitė

- GI šešėliuokliai: DXBC identiškas 0.3.13. Etalonas 153/153, scenos 130/130, `Diagnose` 23/23. 128 spinduliai ir 100 % GI raiška palikti.
- 0.3.16 ekspozicijos apsauga: `EyeGuard.cs`, `EyeModel.cs` ir `ExposureHistory.cs` nepakeisti. Jos 134 patikros praėjo.
- Visi ankstesni paketai ir stabilus 0.3.3: SHA-256 patikrinti pakuojant.

## 5. Liko

- Visos gyvos patikros: išvaizda, 4K kadrų dažnis, iškarpinė žaidime, meniu vaizdas.
- Tamsaus blyksnio pirminė priežastis vis dar nežinoma. Ši versija jo nesprendžia, tik palieka 0.3.16 apsaugą ir žurnalą.
- Labai blausus spalvotas švytėjimas tamsoje dalį spalvos praranda, labiausiai mėlynas. Ar tai trukdo, parodys bandymas.
- Pakeitus nustatymų sąrašą, reikia naujo schemos numerio. Tai saugo testas (`ShareTests/schema-1.txt`).
