# Phoenix Ultra GI 0.3.14 · akių prisitaikymas ir derinimas žaidimo metu · 2026-12-23

Autorius: Claude. Bazinė versija: 0.3.13 (`AstraF11/Cave0313`, nepakeista). Darbo kopija: `AstraF11/Cave0314`.
Paketas: `releases/testing/v0.3.14/Phoenix-Graphics-GI-0.3.14.zip`.
Būsena: TESTING. Neįdiegta, žaidimas nepaleistas. Visi skaičiai gauti offline, jei neparašyta kitaip.

Bandymo instrukcija savininkui: `releases/testing/v0.3.14/STATUS.md`.

## 1. Kaip žaidimas valdo ekspoziciją dabar

Šaltiniai: žaidimo duomenų failas `data.unity3d`, dekompiliuotas žaidimo kodas ir HDRP 17.2 kodas. Žaidimo failai tik skaityti.

| Nustatymas | Žaidimo reikšmė | Ką reiškia |
| --- | --- | --- |
| Režimas | Automatic, matavimas Average | ekspozicija pagal viso vaizdo vidurkį |
| Ribos | −5 … 0 EV | tamsiau nei −5 EV vaizdas nebešviesinamas (daugiklis 26,67) |
| Šviesa → tamsa | greitis 0,1 | 90 % per ≈ 33 s |
| Tamsa → šviesa | greitis 2 (išmatuota žaidime 2026-12-23; duomenų faile įrašyta 5) | 90 % per ≈ 1,7 s |

- Vadinasi, prisitaikymas žaidime jau yra, bet į tamsą toks lėtas, kad jo beveik nematyti, ir sustoja ties −5 EV.
- **Exposure comp.** dirba prieš šias ribas. Kai požemyje pasiekta −5 EV riba, teigiama kompensacija nieko nebekeičia.
- **Gylis ir atmosfera.** `SurvivalAtmospherics` apskaičiuoja nuo gylio priklausančią kompensaciją, bet jos nepritaiko. Gylis veikia tik dangaus ekspoziciją, rūką, saulės slopinimą ir atspindžių stiprumą. Kitas žaidimo kodas kameros ekspozicijos nekeičia, todėl konflikto su kambariais ar gyliu kode nerasta.
- Savininko 0.3.13 sesijoje ekspozicija kilo nuo 1,08 iki 26,67 ir ten liko (žurnalas).

## 2. Eye Adaptation

Pakeičiami tik tos pačios HDRP `Exposure` dalies parametrai, tik žaidėjo kamerai ir tik to kadro metu. Kadro pabaigoje jie grąžinami.

- Režimas: histograma su tiksline kreive, laipsniškas prisitaikymas.
- 10 % tamsiausių ir 10 % šviesiausių taškų nevertinama. Todėl maža lempa ekspozicijos nekeičia.
- Tikslas: `žaidimo tikslas − min(Maximum Dark Boost, Strength × kiek scena tamsesnė už −5 EV)`.

Iš to seka:

- Šviesiau nei −5 EV tikslas lygus žaidimo tikslui.
- Vaizdas niekada netampa tamsesnis nei žaidimo.
- Daugiausia pridedama tiek, kiek leidžia Maximum Dark Boost.
- Ekspozicija yra vienas daugiklis visam vaizdui. Paviršių šviesumo santykiai, GI skaičiavimas ir šviesos sklidimas nesikeičia. 0 lieka 0.
- Dviejų ekspozicijos skaičiavimų nėra: histograma pakeičia žaidimo matavimą, o ne prisideda prie jo.

Jei kita programinė dalis kamerai nustato rankinį ekspozicijos režimą, valdiklis tampa neprieinamas ir nieko nekeičia.

### Matavimai su tikru Unity šešėliuokliu

Iš vietinio HDRP 17.2 paketo sukompiliuotas `HistogramExposure.compute` ir paleistas RTX 4090 su šios versijos kreive ir greičiais.

| Bandymas | Rezultatas |
| --- | --- |
| Nusistovėjusi ekspozicija, 17 scenų × 7 nustatymų derinių | visos per vieną histogramos padalą (0,174 EV) nuo tikslo; didžiausias nuokrypis 0,194 EV ten, kur kreivė statesnė |
| Šviesa → tamsa, 3 s, esant 30 / 60 / 144 kadrams per sekundę | 3,03 / 3,02 / 3,01 s, be svyravimo |
| Tamsa → šviesa, 1 s | 1,00 s visais atvejais |
| Kiti laikai (6 s ir 2 s) | 6,03 s ir 2,00 s |
| Labai ryški lempa 8 % vaizdo, 10 s | 0 EV pokytis |
| 0,1 s blyksnis 30 % vaizdo | iki 0,40 EV, po 5 s 0,01 EV |
| Visiškai juodas vaizdas | sustoja ties −7 EV, juoda lieka juoda |

## 3. Šviesos slopimas

GI šešėliuokliai nepakeisti. Visi 0.3.14 dvejetainiai šešėliuoklių failai sutampa su 0.3.13, rinkinys tas pats. Todėl 0.3.13 slopimo matavimai galioja be pakeitimų (`docs/GI_0_3_13_NATURAL_FALLOFF.md`).

Savininko nustatymuose buvo GI Intensity 8,0x. Slopimui vertinti rekomenduojama 1–2x.

## 4. Live Tuning

Kas įmanoma ir kaip padaryta:

| Klausimas | Atsakymas |
| --- | --- |
| Žaidimo lango nuotraukos | Taip. Žaidimas pats įrašo savo kadrą. Darbalaukis nematomas. |
| GI diagnostika, ekspozicija, GPU laikas | Taip. 10 kartų per sekundę į `trace.csv` ir prie kiekvienos nuotraukos. |
| Parametrų keitimas | Taip, 14 leidžiamų meniu parametrų, tik jų pačių ribose. |
| Nuotraukos prieš ir po | Taip, viena komanda `compare`. |
| Šviesumo ir gradiento matavimas | Taip, `measure` ir `-Line` (baigtame vaizde, po tonų suvedimo). |
| Greitas grąžinimas | Taip, NUM / arba STOP. Offline STOP suveikė per 0,15 s. |
| DLL ar šešėliuoklių keitimas veikiant žaidimui | Ne. Saugaus esamo būdo nerasta, nedaroma. |

Apsaugos:

- Pagal nutylėjimą OFF. Įjungia tik savininkas meniu, tik vietiniame pasaulyje, įjungimas neišsaugomas.
- Tik failai viename vietiniame aplanke. Nėra tinklo, klaviatūros ar pelės valdymo, kodo įkėlimo.
- Visa komanda patikrinama prieš pirmą žingsnį. Klaidinga komanda nieko nepakeičia.
- Seanso metu nustatymų failai nerašomi, todėl ir žaidimui užstrigus lieka ankstesni.
- Seansas baigiasi ir reikšmės grąžinamos: NUM /, STOP failas, komanda `stop`, 10 min be komandų, išėjimas iš pasaulio, kameros pakeitimas, modifikacijos išjungimas.

Leidžiami parametrai (sveikieji meniu žingsniai):

| Raktas | Pavyzdys |
| --- | --- |
| `gi.enabled`, `gi.distance`, `gi.quality`, `gi.resolution`, `gi.softness`, `gi.stability`, `gi.view` | kaip meniu |
| `gi.intensity` | 15 = 1,5x |
| `exposure.comp` | 10 = 1 EV |
| `eye.enabled`, `eye.strength` | 0 / 1, procentai |
| `eye.boost` | 20 = 2 EV |
| `eye.dark`, `eye.light` | 30 = 3 s |

## 5. Rastos ir ištaisytos klaidos kuriant

- Seansas pranešdavo „done“ dar nepasibaigus paskutiniam laukimui.
- Failo klaida pradedant seansą būtų išjungusi visą modifikaciją. Dabar ji tik įrašoma žurnale.
- Kitos programos užrakintas STOP failas galėjo uždelsti sustabdymą. Dabar pirma grąžinamos reikšmės, tik tada trinamas failas.

## 6. Neįrodyta

- Žaidime nepatikrinta niekas: vaizdas, GPU kaina, ekspozicijos skaitymas, nuotraukos, meniu išdėstymas.
- Nežinoma, ar OFF iš karto grąžina ekspoziciją. Pagal HDRP kodą reikšmė apribojama iki −5 EV jau kitame kadre.
- Nuotraukos įrašymas 4K gali trumpam sustabdyti kadrą.
- Išsaugoti grafikos nustatymai, taip pat ir Eye Adaptation, įsijungia tik pirmą kartą atidarius meniu. Taip buvo ir 0.3.13.

## 7. Pakartojimas

```
AstraF11/Cave0314/EyeTests/Gpu/Exposure.ps1 -Out <aplankas>
AstraF11/Cave0314/EyeTests/Run.ps1 -Kit <aplankas> -Out <žurnalai>
tools/PhoenixLive/Test.ps1 -Work <naujas aplankas>
AstraF11/Cave0314/Regression.ps1
AstraF11/Cave0314/RunGi.ps1
```
