# Spot Lights · 0.3.3 · tyrimo ribos

## Istoriniai paketai

Patikrinti releases/testing ZIP failai. Mono.Cecil perskaitytų DLL metodų IL instrukcijų teksto SHA-256 pradžios (UTF-8, instrukcijos sujungtos vertikaliu brūkšniu). Tai palyginimo žymės, paketų kontrolinės sumos yra kiekvienos versijos SHA256SUMS.txt.

| Versija | Softness.Adjust | Softness.Eligible | Intensity.Visit | SoftnessPass.Run | Highlights.SetSpot |
|---|---|---|---|---|---|
| 0.2.2, 0.2.3 | 1BDBECD0 | EEA4E2B9 | nėra | 7F346FFD | BBE7907C |
| 0.2.4 | 1BDBECD0 | EEA4E2B9 | DF1E4A6A | 88F81A6D | BBE7907C |
| 0.2.5, 0.3.0, 0.3.1, 0.3.2 | 1BDBECD0 | EEA4E2B9 | DF1E4A6A | 8FA80504 | BBE7907C |

Ankstyviausia rasta minkštumo realizacija yra AstraF11/Softness (0.2.2). 0.2.3 išlaikė tą patį vykdymo metodą. Pagal savininko 20:46 JK laiko vizualinį patvirtinimą paskutinė žinoma veikianti versija yra 0.2.2. 2026-12-22 0.2.1 ZIP sukurtas 16:53:36, Softness.cs ir SoftnessPass.cs įrašyti 17:21:20, 0.2.2 build.txt 20:31:23, ZIP 20:31:55, o 0.2.3 ZIP tik 20:55:05. Originalo ir releases/testing/v0.2.2 ZIP SHA-256 sutampa (E6BA980026BF3C0451E0012A5E804C5894B45DA7BC386F0BAD24088FEB209E52). 0.2.4, 0.2.5, 0.3.0 ir 0.3.1 atsarginėse kopijose Softness.cs SHA-256 pradžia 6D380781D164 sutampa su 0.2.2 ir 0.3.2. Atskiro 20:46 paleidimo žurnalo nerasta. 0.2.4 pridėjo atskirą intensyvumo keitimą. 0.2.5 pridėjo Point minkštumą ir atskirą atspindžių kameros apdorojimą. Žr. ir AstraF11/Refined/ATASKAITA-LT.md apie 0.3.0.

## Ankstesnis 0.3.2 paleidimas

Privataus žurnalo suvestinė, be žurnalo kopijos. 13 kartų užregistruotas 23 prožektorių išjungimas ir tiek pat kartų 23 iš 23 atkūrimas. 18 tinkamų įrašų grupėje lygio mėginys keitėsi nuo 0,001 iki 0. Minkštumo 100 % mėginys keitėsi nuo 0,0000461662 iki 0,0865305. Tai rodo, kad žaidėjo kameros atranka ir parametrų perdavimas bent dalyje kadrų veikė. Komandos pateikimas neįrodo, kad konkretus paviršius naudojo šiuos duomenis.

HDRP 17.2 LightLoop.cs susieja _LightDatas, HDGpuLightsBuilder.Jobs.cs skaičiuoja specularDimmer. Tikrintas vietinis šaltinis ir Runtime DLL metaduomenys. Probe060 C# kode konkuruojančio _LightDatas susiejimo nerasta. Saulės stiprumas GraphicsPanel.cs taikomas tik Directional. Point ir Spot skiriasi pagal lightType (1 ir 2), zondo kamera tikrinama Capture.cs. Ties nuliniu blizgesiu minkštumo skirtumo nesimato.

## Būsimas vizualinis patikrinimas tik gavus leidimą

Toje pačioje vietoje fiksuoti kamerą ir tiesiogiai prožektoriaus apšviestą blizgų paviršių. Direct specular įjungtas. Esant 100 % lygiui palyginti OFF ir ON, po to 0 ir 100 % minkštumą. Nekeičiant minkštumo palyginti 100, 50 ir 0 % lygį. Patikrinti grąžinimą po OFF, atskirus atkūrimo mygtukus, įrašymą ir nepakitusį Point bei atspindžių vaizdą. Šis bandymas neatliktas.


Papildomas to meto šaltinis AstraF11/Refinement/CLAUDE-HANDOFF-LT.md tiesiogiai fiksuoja savininko patvirtintą Spotlight Softness poveikį prieš 0.2.3. Ten atskirai išskirti smulkūs balti atspindžiai, kurie ir tuo metu nesireguliavo nepriklausomai.

## 0.3.2 kontrolinis bandymas

AstraF11/SpotBaseline033 yra izoliuota Cleanup šaltinių testų kopija. Septynios pradinės grupės praėjo (17, 26, 23, 32, intensyvumo ir išplėstinių testų matricos, Graphics 27). Papildomai praėjo 42 SpotRegressionTests patikros ir 12 SpotPageMatrix derinių. Compare022.ps1 atmintyje įkėlė istorinę 0.2.2 DLL ir kontrolinę 0.3.2 DLL. Visais 5 454 atvejais Softness.Adjust rezultatai sutapo bitų tikslumu (6 spinduliai × 3 šviesų tipai × 3 intensyvumai × 101 slankiklio padėtis). 0.3.2 žurnale minkštumas buvo keičiamas nuo 0 iki 100 % ir esant 100 % lygiui. Vien nuliu nustatytas intensyvumas nepaaiškina šio pranešimo.

## 0.3.3 bandomoji pataisa

Prieš keisdamas integraciją „Codex Astra“ išsaugojo 83 failus backups/2026-12-22-spot-033/before-spot-033.zip ir patikrino juos baitų tikslumu. 0.3.2 šaltiniai liko AstraF11/Cleanup. Claude testų failas nepakitęs.

Softness.cs sutampa su 0.2.2. SpotIntegration.Visit vykdo istorinę atranką ir minRoughness keitimą pagal pirminį HDRP įrašą, tuomet atskirai pritaiko intensyvumą. SoftnessPass pateikia vieną privačią kopiją. Host išlaiko šią procedūrą aktyvią ir išjungus Spotlight Specular. Ankstesnė integracija tikėjosi, kad visi prožektoriai jau išjungti scenos objektuose. Jei sąraše likdavo teigiamas specularDimmer, ankstesnė imitacija jį palikdavo. Dabar toks likutis žaidėjo kopijoje nustatomas į nulį. Tai patikrintas ribinis atvejis. Nėra įrodymo, kad būtent jis lėmė visą savininko matytą gedimą arba kad pakeista veiksmų tvarka pakeis vaizdą esant ON.

Kompiliavimas be klaidų ir įspėjimų. Praėjo visos 7 ankstesnės grupės, 42 Claude patikros, 12 meniu derinių, 648 naujo integracijos metodo atvejai ir 5 454 palyginimai su 0.2.2. Patikrinta 6 raiškų maketo imitacija. Meniu, nustatymų, Point, atspindžių ir kitų grafikos valdiklių šaltiniai nepakito. Žr. run.txt, metadata.txt ir verify-releases.txt. 173 paketų patikros praėjo, 0 klaidų. ZIP viduje tik mod.config ir DLL. Žaidimas nepaleistas. GPU rezultatas ir matomas pokytis laukia savininko patikros.

E:\AI-Projects\FortressCraft-Phoenix-Ultra-GI\releases\testing\v0.3.3\Phoenix-Graphics-0.3.3.zip
