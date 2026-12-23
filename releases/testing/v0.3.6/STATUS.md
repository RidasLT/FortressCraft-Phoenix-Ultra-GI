# 0.3.6 · TESTING · laukiama savininko patikros

Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2, D3D11. Šaltiniai AstraF11/Cave036. Rinkinys build/Cave036Builder/Build/StandaloneWindows64/out. Patikros logs/2026-12-23-gi036. Apsaugota kopija backups/2026-12-23-cc033-cave-02.

## 0.3.5 bandymo analizė

Savininko OFF, Indirect, Delta, Normal kadrai rodo menką galutinį efektą. Kameros aprėptis skiriasi, todėl pikselių skirtumo tarp nuotraukų neskaičiavome. Žurnalo įrašuose prie 8× vienas matavimas rodė 346243 įrašus ir tiek pat sunaudotų mėginių, tik 31 stebėtą paviršių supančią oro ląstelę ir 37 su šviesos istorija. Lit nėra apšviestų ekrano pikselių ar visų šviesą galinčių atspindėti blokų skaičius.

Normal 19335 kadro 480×270 srityje prieš GI skaistis 0,00105. Tikėtinas priedas 0,001730, išmatuotas 0,001729, 0 neatitikimų, 0 patamsėjimų. Didelis santykinis pokytis tamsioje srityje vis tiek duoda mažą absoliutų signalą. RGB prieš (0,001286 / 0,001445 / 0,001063), po (0,002155 / 0,003196 / 0,005122). ARTHER navigacinė ir raudona šviesa buvo aktyvios. Mėlyna spalva savaime nepatvirtina defekto. Ankstesnis paletės vidurkis (0,1456 / 0,1022 / 0,8218) stipriai slopino žalią kanalą. Nežinoma, ar būtent šis paviršius turi kitokią mValue tekstūrą.

RGB imamas prieš GI, pašalinamas HDRP ekspozicijos daugiklis, o piešiant grąžinamas vieną kartą. 19335 kadre jis buvo 26,67. Indirect praleidžia gavėjo albedą. Delta jį įtraukia. Abu priklauso nuo intensyvumo ir atstumo slopinimo. Normal prideda Delta prie vaizdo. 0.3.5 diagnostiniai skaitikliai galėjo rodyti nulį dėl mažo fiksuoto kablelio tikslumo. Naujasis meanClipped riboja pavienio mėginio skaistį iki 2047/65536, ROI irradiance iki 0,015625, šios ribos taikomos tik statistikai.

SunControl slopina saulę pagal gylį ir nustato tikslą 0 kai CurrentRoomID skiriasi nuo -1. Ankstesniame matavime kambario ID neužfiksuotas. Šviesos, kurios kamera niekada nematė, šis metodas negali savarankiškai atkurti. Papildomas atspindys gali pasiekti nematomą sieną iš kito matyto šaltinio. Antras etapas naudoja 8 spindulius kiekvienam tinkamam gretimam paviršiui ir svorį mažina 12–16 blokų intervale. Galutinis sekimas naudoja meniu pasirinktus 4/8/12 spindulių. Užstojimas abiejuose etapuose tikrinamas DDA iki pirmo bloko. Geometrijos atnaujinimas ir atmintis riboti. Bendros kampinės ląstelės gali maišyti paviršius. Trumpalaikiai pėdsakai pasitraukus šviesai, staigus istorijos praradimas kasant ir triukšmas judant dar galimi.

## Patikros

DLL 0 įspėjimų ir klaidų. FXC ir DXC po 8 GI branduolius. Keturi atominiai mainai išliko. Unity galutiniai du generavimai identiški. Vulkan 34 įspėjimų eilutės apie galimą neinicializuotų reikšmių naudojimą. 10 grafikos testų rinkinių, 30 adapterio ir 73 pasaulio bei paletės patikros su imitacijomis. CheckTransport.py CPU modelis 0,023177 → 0,034779 su papildomu atspindžiu, už sienos ir be šaltinio 0. Po 1 s išliko 0,4995–0,5010 stabilios šviesos, anksčiau 0,03125. Tai sintetiniai rezultatai. 0.3.6 GPU vykdymas, matomumas, stabilumas ir 4K našumas nepatikrinti.

## Savininko patikra

1. Viena eksperimentinė kopija vietiniame pasaulyje. Nerašyti ant Workshop ar stabilios kopijos. Naudoti Normal, 1×, 32 blokus, 12 spindulių. Esamas profilis gali prisiminti 8×.
2. Prie tos pačios angos palyginti OFF → ON → OFF iš vieno taško, išlaikant apšvietimą. Pasižymėti Lit ir new, kambario ID, saulės intensyvumą ir ekspoziciją. Stebėti robotą. Palyginti Indirect ir Delta, grįžti į Normal.
3. Pažiūrėti į apšviestą įėjimą, pasukti kamerą ir įvertinti sieną iškart, po 1 s ir po 3 s. Uždaryti angą, patikrinti vieno bloko sieną, iškasti bloką ir pakartoti. Stebėti grūdėtumą, tinklelius, šviesos likučius ir nuotėkį. Patikrinti visiškai uždarą tamsią ertmę.
4. Išjungti GI ir patikrinti originalų vaizdą bei grafikos valdiklius. Išmatuoti tą patį 60 s maršrutą 3840×2160 OFF ir ON. 60 FPS tikslas yra 16,67 ms visam kadrui. Naudoti tik atrinktus PhoenixUltraGI duomenis, neviešinti Player.log.
