# 0.3.5 · TESTING · savininko bandymas būtinas

Šaltinis AstraF11/Cave035. Rinkinys build/Cave035Builder/Build/StandaloneWindows64/out. Patikros logs/2026-12-23-gi035. Stabili kopija backups/2026-12-23-cc033-cave-02. Tikslinė aplinka Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2, D3D11.

## 0.3.4 savininko bandymas

Visi trys kadrai ON, 3×, 12 spindulių, 32 blokai. Normal yra įprasta kompozicija. Indirect ir Delta pakeičia vaizdą diagnostikai, todėl jų negalima laikyti OFF. Kamerų kadruotė skiriasi. Žurnale 20 Normal įrašų su nuliu skaisties neatitikimų ir patamsėjusių pikselių centrinėje 480×270 srityje. Paskutinis 3× matavimas prieš pridedant GI 0,0004567, prognozuotas priedas 0,06159, išmatuotas 0,06156. Ekspozicijos daugiklis 26,67. Tai vieno kadro palyginimas prieš ir po papildomo piešimo, be atskiro OFF paleidimo. Palyginimo ir piešimo shaderiai dalijasi formule, todėl atitiktis nepatvirtina fizikinio teisingumo.

TB_diffuse 2044×4088 R8G8B8A8_SRGB, vienas aparatinis sRGB dekodavimas. TerrainUVCoord žingsnis 146 ir kraštas 9 sutampa. Indirect atrodo neutralesnis už Delta. Albedo ir faktinės reljefo variacijos neatitikimas galimas, nes paletė sudaroma iš numatytojo bloko varianto. Ankstesniame žurnale atskirų RGB kanalų nebuvo. ARTHERPetSurvival valdo GreenLight, RedLight, NavLight ir ElectricLight, kurio intensyvumas gali kisti atsitiktinai. Jų būsena senuose kadruose nežinoma.

## Patikrinimas

1. Naudoti vieną eksperimentinę Control Center kopiją vietiniame pasaulyje. Nekopijuoti ant Workshop ar stabilios versijos. Nenaudoti atskiro GI modo.
2. NumPad / → Global Illumination. Esamas profilis išsaugojo ON ir 3×. Atkurti tik GI Intensity rodykle iki 1×. Palikti Normal, 32 cells, 12 rays. Jokios ekspozicijos ar spalvų korekcijos.
3. Toje pačioje vietoje, nekeliant pelės už meniu, palyginti OFF → ON → OFF. Kaskart laukti bent 3 s po GPU būsenos nusistovėjimo. Užfiksuoti nekintančią kameros kryptį, matymo kampą, paros laiką, žibintus ir šešėlius. Atmesti seriją, jei robotas juda, blyksi ar pasikeičia abiejų OFF kadrų apšvietimas.
4. Įvertinti akmens grūdėtumą, violetinį atspalvį, kampus, tamsią uždarą patalpą ir ar išlieka šviesa po robotu jam nuskridus. Patikrinti Indirect → Delta → Normal ir pakartoti įprastą vaizdą. Palyginti kadrų laiką su 0.3.4. Patikrinti ankstesnius valdiklius su išjungtu GI.
5. Diagnostikai tinka tik vietiniai PhoenixUltraGI įrašai. sampleFrame žymi matavimo kadrą. ARTHER yra aktyvių šviesų intensyvumai komandų įrašymo metu, ne jų įtakos konkrečiam pikseliui matavimas. preRGB ir postRGB yra centrinės srities vidurkiai prieš GI ir po jo. albedoRGB ir irradianceRGB yra priimtų pikselių vidurkiai. Statistika ribojama iki 4 ir 1 kanalui, šis ribojimas vaizdo nekeičia. Reikšmes lyginti tik esant mode=0. Neplatinti pilno Player.log.

## Patikros ir ribos

DLL 0 klaidų ir įspėjimų. 7 GI branduoliai FXC ir DXC, išliko keturi atominiai mainai. Unity batch kodas 0, du identiški generavimai, 34 Vulkan įspėjimų eilutės apie galimą neinicializuotų kintamųjų naudojimą. 10 grafikos testų rinkinių, 30 adapterio ir matomumo patikrų su imitacijomis. Sintetinis vienos plokštumos 12 spindulių modelis, standartinis nuokrypis 0,05868 → 0,02598, vidurkis 0,08009 → 0,08004. Tai nėra žaidimo matavimas.

0.3.5 dar nepaleistas žaidime. Neįrodyta konkreti violetinio atspalvio priežastis, tikras pokytis ar našumas. Platesnis filtras gali kainuoti daugiau GPU laiko. Ribotame tūryje keli paviršiai vis dar gali dalytis viena oro ląstele. Startinės ląstelės atmetimas gali sumažinti šviesą siauruose kampuose. Jei atlasas skiriasi, GI stabdomas. Stabilios 0.3.3 nepakeisti.
