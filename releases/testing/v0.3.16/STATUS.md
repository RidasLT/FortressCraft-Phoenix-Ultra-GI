# 0.3.16 · TESTING · eksperimentinė versija · neįdiegta, žaidime nepatikrinta

**Aplinka:** Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2, D3D12, RTX 4090.

**Bazinė versija:** 0.3.15, kurią savininkas įdiegė ir išbandė (Live Tuning perjungiant langus, Eye Adaptation tamsoje ir šviesoje).

| Kas | Kur |
| --- | --- |
| Šaltiniai | `AstraF11/Cave0316` (kopija iš `AstraF11/Cave0315`, ji nepakeista) |
| GI šešėliuoklių rinkinys | tas pats kaip 0.3.13, SHA-256 `CBA7B912E6B96BFF7F063EAF2141A61E3CA87529589E27A66E3D1C08474999A1` |
| Patikrų žurnalai | `logs/2026-12-23-gi0316` |
| Tyrimas | `docs/GI_0_3_16_EXPOSURE_RESET.md` |

## Kas nustatyta

| Reiškinys | Priežastis | Tikrumas |
| --- | --- | --- |
| Ekspozicijos šuolis iki 1,5 EV einant | Patalpos riba: žaidimas pakeičia kameros `clearColorMode`, HDRP numeta ekspozicijos istoriją | Kodas ir visi 6 patalpos pokyčiai įrašuose sutampa |
| Vienas tamsus blyksnis (420,8 s) | Ekspozicija tapo 0 EV be HDRP atstatymo, tada 3 s grįžo | Eiga atkartota su tikrais HDRP branduoliais (3,0 s, žaidime 3,05 s). **Kas ją ištrynė, nežinoma** |

## Patikros (visos offline)

| Patikra | Rezultatas |
| --- | --- |
| DLL build | 0 įspėjimų, 0 klaidų |
| Eye Adaptation, Live Tuning, ekspozicijos GPU dalis | 134/134 (104 CPU, 30 su tikrais HDRP branduoliais) |
| Kompiuterio įrankis | 15/15 |
| Valdymo centras (`Regression.ps1`) | 10 rinkinių, visi praėjo |
| `ModuleTests`, `CheckWorld.ps1` | 163, 73 |
| GI šešėliuokliai, scenos, `Diagnose` | 28/28, 153/153, 130/130, 23/23; DXBC identiškas 0.3.13. Žaidimas tuo metu veikė, todėl GPU laikai iš šio bandymo nevertinami |

Grįžimas į šviesą, tikri HDRP branduoliai, savininko 100 % / 4 EV, 1 s:

| Situacija | 0.3.15: didžiausias peršvietimas | 0.3.16 | 0.3.15: ilgiau nei 2 EV | 0.3.16 |
| --- | --- | --- | --- | --- |
| Išeinama per 1,5 s | 2,9 EV | 2,1 EV | 0,85 s | 0 s |
| Išbėgama per 0,75 s | 4,6 EV | 2,1 EV | 0,78 s | 0 s |
| Staigus pokytis | 8,7 EV | 2,0 EV | 0,60 s | 0 s |

Prisitaikymas prie tamsos ir lempa, pašviesinanti vaizdą 1,8 EV, bitų tikslumu tokie patys kaip 0.3.15.

## Diegimas ir grįžimas

1. Uždarykite žaidimą. Pasidarykite aplanko `%USERPROFILE%\AppData\LocalLow\ProjectorGames\FortressCraftPhoenix\PhoenixUltraGI` kopiją (nustatymai).
2. Įdiekite `Phoenix-Graphics-GI-0.3.16.zip` taip pat, kaip diegėte 0.3.15.
3. **Grįžimas:** uždarykite žaidimą ir įdiekite `releases/testing/v0.3.15/Phoenix-Graphics-GI-0.3.15.zip`. Nustatymų failai tie patys.

## Bandymas žaidime

Žaidimą paleidžia ir žaidėją valdo tik savininkas. Skubus sustabdymas: NUM /.

1. Žurnale turi būti `Control Center 0.3.16 experimental registered` ir neturi būti `eye adaptation guard unavailable`.
2. Meniu „Eye Adaptation“ nustatykite savo reikšmes: ON, Strength 100 %, Maximum Dark Boost 4,0 EV. Jos išsaugomos.
3. Diagnostics → Live Tuning → ON, uždarykite meniu.
4. Pastovėkite tamsoje 10 s ir išeikite į dienos šviesą. Pakartokite bėgdami.
5. Kelis kartus pereikite per patalpos ribą: iš tamsos į šviesą ir atgal.
6. Tamsoje įjunkite ir išjunkite lempą arba fakelą.
7. Pastovėkite kelias minutes, langas fone. Jei pasikartos tamsus blyksnis, jis truks apie 0,1 s, o žurnale bus priežasties eilutė.

| Kas | Priimtina, kai |
| --- | --- |
| Grįžimas į šviesą | trumpai šviesu, bet matyti detalės, per ≈ 1 s normalu |
| Patalpos riba | nėra staigaus ryškumo šuolio |
| Įėjimas į tamsą | kaip 0.3.15, ≈ 3 s |
| Kontrastas | šviesu prie angos, tamsiau gilyn, juoda lieka juoda |
| Lempos | vaizdas nepulsuoja |

## Žinomos ribos ir nežinomi dalykai

- Žaidime nepatikrinta: visi 0.3.16 pakeitimai.
- Tamsaus blyksnio pirminė priežastis nenustatyta. Apsauga jį sutrumpina, bet visiškai nepanaikina: nuskaitymas iš GPU vėluoja 2–3 kadrus.
- Eye Adaptation OFF apsaugos nėra: žaidimo ekspozicija lieka visiškai nepaliesta.
- Lempa ar sprogimas, staiga pašviesinantis visą vaizdą daugiau kaip 2 EV, ekspoziciją pakeičia iš karto, o atgal ji grįžta per „Light to Dark Time“.
- Ekspozicija šviesina visą vaizdą vienodai, todėl labai tamsiose vietose gali išryškėti esamas triukšmas ar rūkas, ypač su 4 EV.
- Vis dar nepatikrinta: meniu su šešiomis kortelėmis, NUM / kai atidarytas kitas žaidimo langas.
