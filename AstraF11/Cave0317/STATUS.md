# 0.3.17 · TESTING · eksperimentinė versija · neįdiegta, žaidime nepatikrinta

**Aplinka:** Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2, D3D12, RTX 4090.

**Bazinė versija:** 0.3.16. Savininko vertinimu, jos apšvietimas ir akių prisitaikymas atrodo geriau nei originaliame žaidime. Išsamus gyvas 0.3.16 patikrinimas dar neatliktas.

| Kas | Kur |
| --- | --- |
| Šaltiniai | `AstraF11/Cave0317` (kopija iš `AstraF11/Cave0316`, ji nepakeista) |
| GI šešėliuoklių rinkinys | tas pats kaip 0.3.13, SHA-256 `CBA7B912E6B96BFF7F063EAF2141A61E3CA87529589E27A66E3D1C08474999A1` |
| Patikrų žurnalai | `logs/2026-12-23-gi0317` |
| Techninė ataskaita | `docs/GI_0_3_17_NATURAL_VISION_SHARE.md` |

## Offline patikros (žaidimas nepaleistas)

| Patikra | Rezultatas |
| --- | --- |
| DLL build | 0 įspėjimų, 0 klaidų |
| Eye Adaptation, Live Tuning, ekspozicija (0.3.16 rinkinys) | 134/134 |
| Natural Vision: taisyklės ir meniu | 46/46 |
| Natural Vision: tikras Unity spalvų lentelės branduolys, 4 tonų kreivės ir 2 variantai 16 bitų tikslumu | 68/68 |
| Share Settings su tikrais nustatymų moduliais | 62/62 |
| Naujų meniu tekstų pločiai | 277/277 (Arial ir Segoe UI, žaidimo šriftas gali skirtis) |
| Valdymo centras (`Regression.ps1`) | 10 rinkinių, visi praėjo |
| `ModuleTests`, `CheckWorld.ps1`, kompiuterio įrankis | 175, 73, 15/15 |
| GI šešėliuokliai, etalonas, scenos, `Diagnose` | 28/28, 153/153, 130/130, 23/23; DXBC identiškas 0.3.13 |

| Matavimas (offline, RTX 4090) | Reikšmė |
| --- | --- |
| Natural Vision GPU laikas | vienas spalvų lentelės perskaičiavimas 2,5–13 µs, tik kol keičiasi prisitaikymas. Naujo vaizdo žingsnio nėra |
| Natural Vision atmintis | dvi 128 taškų tekstūros (kartu 512 B) ir 512 B nuskaitymas |
| Share Settings | GPU nenaudoja |

## Gyvos patikros

Nėra nė vienos. Žaidimas šiai versijai nebuvo paleistas.

## Diegimas ir grįžimas

1. Uždarykite žaidimą. Pasidarykite aplanko `%USERPROFILE%\AppData\LocalLow\ProjectorGames\FortressCraftPhoenix\PhoenixUltraGI` kopiją (nustatymai).
2. Įdiekite `Phoenix-Graphics-GI-0.3.17.zip` taip pat, kaip diegėte 0.3.16. Esami nustatymai lieka.
3. **Grįžimas:** uždarykite žaidimą ir įdiekite `releases/testing/v0.3.16/Phoenix-Graphics-GI-0.3.16.zip`. Nauji nustatymai laikomi atskirame faile `vision-v1.cfg`, kurio 0.3.16 neskaito.

## Bandymas žaidime

Žaidimą paleidžia ir žaidėją valdo tik savininkas. Skubus sustabdymas: NUM /.

1. Žurnale turi būti `Control Center 0.3.17 experimental registered` ir neturi būti `natural vision unavailable` arba `share settings unavailable`.
2. Natural Vision OFF: vaizdas turi būti toks pat kaip 0.3.16.
3. Eye Adaptation ON, Natural Vision ON (40 / 10 / 20 %). Pastovėkite dienos šviesoje: spalvos neturi pasikeisti.
4. Įeikite į tamsą, palaukite 10 s, išeikite į šviesą. Pakartokite bėgdami.
5. Tamsoje pažiūrėkite į švytinčius kristalus, spalvotas lempas ir roboto šviesą.
6. Tamsoje išjunkite ir įjunkite Natural Vision: matysite tik jo poveikį.
7. Apačioje spauskite „Share Settings“. „All graphics settings“ → Copy, pakeiskite kelis slankiklius, tada Paste → Validate → Preview → Apply → Undo.
8. Įklijuokite bet kokį kitą tekstą: turi būti raudonas įspėjimas, „Apply“ neaktyvus.

| Kas | Priimtina, kai |
| --- | --- |
| Įėjimas į tamsą | spalvos blėsta pamažu, per ≈ 3 s, detalės ir šešėliai matomi |
| Grįžimas į šviesą | trumpai blankiau, po ≈ 1–2,5 s spalvos ir kontrastas įprasti, neakina |
| Šviesios vietos ir kristalai | spalvos tokios pat kaip išjungus |
| Kodo importas | keičiasi tik tai, kas buvo rodoma peržiūroje, Undo viską grąžina |

## Žinomos ribos ir nežinomi dalykai

- Žaidime nepatikrinta: viskas, kas nauja 0.3.17, ir dauguma 0.3.16 ekspozicijos pakeitimų.
- **Tamsaus blyksnio pirminė priežastis vis dar nenustatyta.** 0.3.16 apsauga ir žurnalo eilutės (`eye adaptation …`) paliktos nepakeistos.
- Natural Vision veikia tik kartu su Eye Adaptation, nes naudoja jos matavimus.
- Šviečiantys daiktai atpažįstami tik pagal ryškumą ekrane. Labai blausus spalvotas švytėjimas tamsoje dalį spalvos praranda, labiausiai mėlynas.
- Jei žaidimo zona pati naudoja spalvų kreives arba šešėlių spalvinimą, Natural Vision ten nesiūlomas.
- Kodai, kuriuose yra GI, taikomi tik vietiniame vieno žaidėjo žaidime.
- „Share Settings“ atidaromas mygtuku lango apačioje: abi kortelių eilutės jau pilnos.
- Prie Live Tuning leidžiamų parametrų pridėtos keturios Natural Vision eilutės. Live Tuning kaip ir anksčiau OFF ir neįsijungia importuojant.
