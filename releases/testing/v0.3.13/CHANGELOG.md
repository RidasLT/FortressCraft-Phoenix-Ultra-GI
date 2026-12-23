# Advanced Graphics Control Center 0.3.13 · eksperimentinė GI versija (natūralus šviesos slopimas)

Pakeitimai, palyginti su 0.3.12. Visa ataskaita: `docs/GI_0_3_13_NATURAL_FALLOFF.md`.

Patikrinta tik offline, RTX 4090. Gyvai nepatikrinta.

## Kas buvo blogai 0.3.12

Savininkas pastebėjo, kad 0.3.12 požemio apšvietimas atrodo per daug vienodas. 0.3.11 šviesa buvo ryški prie angos ir silpo gilyn. Tomis pačiomis sąlygomis (tos pačios scenos, 128 spinduliai, tie patys kadrai) rastos dvi priežastys.

1. **GI Softness lygino gradientus.**
   - 0.3.12 filtras skaičiavo paprastą Gauso vidurkį.
   - Kampe, siauroje sienoje ar prie nupjauto ploto kaimynai yra tik iš vienos pusės. Tada vidurkis traukia paviršių link tų kaimynų: šviesus kampas tamsėja, tamsus kraštas šviesėja.
   - Siauros šachtos sienoje skirtumas tarp kampo ir tolimo krašto (log santykis) prieš 0.3.11:
     - Softness 50 % išlaikė tik 79–88 %;
     - Softness 100 % išlaikė tik 50–66 %.
2. **GI Stability lėtino pačią šviesos sklaidą ir slopino tolimą šviesą.**
   - 0.3.12 lėtesnis kaupimas buvo pačiame šviesos transporte, todėl lėtėjo kiekvienas atšokimas. Gilios, daug kartų atšokusios vietos nusistovėdavo lėčiau, taip pat ir po lango poslinkio.
   - Dither pakavimas labai silpnas reikšmes (< 7,6·10⁻⁶ lx) be dither nustatydavo į 0. Lėtas kaupimas nuo 0 likdavo 0, todėl tolimi uodegų galai užgesdavo:
     - tunelis 28–35 m → 0;
     - fakelo tunelis 44–51 m → 0.

## Kas pakeista

- **GI Softness: vietinė tiesinė aproksimacija vietoj vidurkio.**
  - Tame pačiame 5 × 5 plote, su tais pačiais Gauso svoriais, per paviršių pravedama plokštuma (svertiniai mažiausieji kvadratai). Imama jos reikšmė paties paviršiaus vietoje.
  - Simetriškame plote rezultatas lygiai toks pat kaip 0.3.12 vidurkis.
  - Ties kraštu, kampu ar nupjautu plotu išlaikomas šviesos nuolydis. Tiesinis gradientas atkuriamas tiksliai.
  - Rezultatas apribotas paties ploto min / max: jokio „perlėkimo“, jokios neigiamos šviesos.
  - Siena toliau kerta filtrą, albedo dauginama vėliau, tekstūros nesuliejamos.
- **GI Stability perkelta iš šviesos transporto į rodymo filtrą.**
  - `PhxGiGather` vėl yra lygiai 0.3.11 kodas, nepriklausomai nuo nustatymų.
  - Stability dabar yra rodomo lauko (E_s) laikinis vidurkis `PhxGiSmooth` branduolyje. Laiko konstanta τd = 0,12 s × 7 × procentai, ji pridedama prie nepakeisto kaupimo. Bendras atsilikimas toks pat kaip 0.3.12.
  - Stacionaraus lauko vidurkis lygus pačiam laukui. Todėl nusistovėjusi energija ir šviesos slopimas su atstumu lieka tokie kaip be Stability; mažėja tik mirgėjimas tarp kadrų.
  - Pokyčio rutuliai (0,6 s po šviesos ar blokų pokyčio) veikia kaip anksčiau: juose rodymas iškart seka E_i.
  - Kai trūksta praeito kadro rodymo (lango kraštas, GI išjungimas, buferio perkūrimas, Direct vaizdas), vidurkis pradedamas iš naujo.
- **Dither pakavimas.** Į 0 pakuojamas tik tikslus 0. Silpnos reikšmės apvalinamos atsitiktinai ir be poslinkio.
- **Nauji testai.**
  - CPU etalonas: tiesinis gradientas išlieka (centras, kraštas, kampas, viena eilė), simetriškas plotas lygus Gauso vidurkiui, šuolis apribotas, dither nepasislenka net žemiau mažiausio kvanto, Stability vidurkis silpnai reikšmei konverguoja nuo 0.
  - GPU priėmimo skyriai:
    - 15: šviesos slopimas su atstumu nuo saulės angos ir nuo fakelo, 4 m intervalais, 8 kadrų vidurkis;
    - 16: tas pats ekrano vaizde, Normal režimu, 4 kadrų vidurkis;
    - 17: šviesa per siauros šachtos sieną (nuo kampo iki tolimo krašto).

## Kas nepakeista

- GI meniu, diagnostikos vaizdai, GI Softness ir GI Stability valdikliai bei jų numatytos reikšmės (50 % / 50 %).
- Dinaminė raiška, iki 128 spindulių ir 100 % raiškos, visi grafikos valdikliai.
- Ekspozicija ir GI Intensity. Dirbtinio „ambient“ apšvietimo ar gylio tamsinimo nepridėta.
- Abu nustatymai ties 0 % duoda lygiai 0.3.11 rezultatą.
- `gi-034.cfg` formatas tas pats.

## Techninė dalis

- Shader kontraktas `0.3.13-gi`, rinkinys `CBA7B912E6B96BFF7F063EAF2141A61E3CA87529589E27A66E3D1C08474999A1`. Antras build identiškas.
- `_PhxGiTune.y` dabar yra rodymo alfa: 50 % → 0,0389, 100 % → 0,0197 esant 60 FPS. Kaupimo alfa nepakeista: 0,130.
- `PhxGiSmooth` vykdomas, kai įjungtas bent vienas filtras (anksčiau tik su Softness). RTX 4090 tai užtrunka ≈ 0,18–0,20 ms per kadrą.
- Atmintis nepakeista: 238,3 MiB esant 4K ir 100 %.
