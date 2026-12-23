# Advanced Graphics Control Center 0.3.12 · eksperimentinė GI versija (Normal režimo vaizdo kokybė)

Pakeitimai, palyginti su Astra 0.3.11. Visa ataskaita: `docs/GI_0_3_12_NORMAL_QUALITY.md`.

Visa tai patikrinta tik offline, RTX 4090. Gyvai nepatikrinta.

## Nauja

- **GI Softness, 0–100 %, numatyta 50 %.**
  - Nauja eilutė pagrindinėje GI kategorijoje, po GI Resolution.
  - Naujas branduolys `PhxGiSmooth`. Jis glotnina tik netiesioginę apšvietą, kurią trace paima iš paviršiaus (E_i). Naudojamas Gauso filtras 5 × 5 toje pačioje plokštumoje. Sigma lygi 1,25 langelio × procentai. Žemiau 0,2 langelio filtras praleidžiamas.
  - Filtras kertamas ties siena, kaip ir trace rekonstrukcijoje. Šviesa nepereina per vieno bloko sieną (patikrinta: 638 paviršiai už sienos lieka lygiai 0).
  - Albedo dauginama vėliau, kiekvienam pikseliui atskirai. Tekstūros nesuliejamos: šachmatų lentos kraštuose albedo santykis išlieka 0,14 % tikslumu.
  - Šviesos transportas, E_d, kaupimo istorija ir Direct vaizdas nesikeičia.
- **GI Stability, 0–100 %, numatyta 50 %.**
  - Nauja eilutė po GI Softness.
  - Toli nuo pokyčių paviršiai kaupia apšvietą lėčiau: τ = 0,12 s × (1 + 7 × procentai). Istorija saugoma RGB9E5 formatu su atsitiktiniu (dither) apvalinimu, todėl lėtas kaupimas nekrypsta.
  - Šalia pokyčio 0,6 s naudojamas 0.3.11 greitis. Pokyčiu laikoma, kai šviesa atsiranda, dingsta, pasislenka ≥ 0,1 m, pakeičia spalvą, intensyvumą ar diapazoną ≥ 2 % arba kryptį ≥ 1°. Taip pat, kai saulė šokteli ≥ 5° ar ≥ 10 %, arba kai pakeičiami blokai.
  - Pokyčio sritis yra rutulys: šviesos diapazonas + Trace Distance + 1 langelis. Saulė ir blokų pakeitimai apima visą langą.
  - Sprendimas nepriklauso nuo triukšmingo kadro įverčio, todėl vidurkis nepasislenka.
- **Meniu.**
  - Pagrindinėje GI kategorijoje lieka tik žaidimo nustatymai: GI Enabled, GI Intensity, Trace Distance, GI Quality, GI Resolution, GI Softness, GI Stability ir informacinės eilutės.
  - GI View selektorius perkeltas į Diagnostics kategorijos viršų. Po juo eilutė „Selected view“ trumpai paaiškina pasirinktą režimą.
  - Diagnostikos režimas niekada neišsaugomas, kiekviena sesija prasideda Normal. Kai įjungtas ne Normal, GI būsenos eilutė rodo „Diagnostic view … active (Diagnostics)“.
  - Kiti valdikliai, dizainas, individualus atkūrimas ir NumPad / nepakeisti.
- **Naujas diagnostikos vaizdas „Surface smoothness“ (Smooth).** Rodo natyvų HDRP glotnumą (1 − perceptualRoughness iš normal buffer). Šviesu reiškia aštrius atspindžius. GI čia nedalyvauja.
- **Nustatymų failas.** `gi-034.cfg` dabar turi 8 laukus (`…|softness|stability`). 0.3.9 (5 laukai) ir 0.3.10–0.3.11 (6 laukai) failai įkeliami su numatytomis Softness ir Stability reikšmėmis.
- **Žurnalas.** Eilutė `lights …` papildyta `stability changes=… appeared=… removed=… global=… overflows=… active=…`. Eilutė `settings …` papildyta `softness=` ir `stability=`.

## Ryškūs balti atspindžiai uoloje

Nauji „Surface Highlight“ valdikliai nepridėti. Atspindžiai kyla iš natyvaus HDRP tiesioginio specular, ne iš GI. Esami valdikliai jau tai valdo: Spot specular level, Spotlight highlight softness, Point specular, Point softness, Direct specular ir SSR. Priežastys ir rekomendacijos pateiktos ataskaitoje.

## Techninė dalis

- Shader kontraktas `0.3.12-gi`, rinkinys `4A5F1AFEA7A3E1C4286F097D0BC77C3ED699646F8D71E8E4B36303D566FE021C`. Antras build identiškas.
- Nauja GPU atmintis: E_s 48 MiB. Iš viso 238,3 MiB esant 4K ir 100 % (biudžetas 256 MiB).
- Abu nustatymai ties 0 % duoda 0.3.11 aritmetiką. E_d ir Direct bei Albedo vaizdai bitų tikslumu sutampa su 0.3.11 branduoliais.
- Išsaugota: dinaminė raiška (Astra 0.3.11), iki 128 spindulių, iki 100 % raiškos, Trace Distance ir Intensity, kietų sienų užtamsinimas, pasaulio erdvės apšvietimas ir visi kiti valdikliai.
