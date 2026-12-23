# 0.3.15 · TESTING · eksperimentinė versija · neįdiegta, žaidime nepatikrinta

**Aplinka:** Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2, D3D12, RTX 4090.

**Bazinė versija:** 0.3.14, kurią savininkas įdiegė ir paleido. Žurnale: modifikacija užsikrovė, klaidų nėra, vienas 2 s Live Tuning seansas prasidėjo ir NUM / jį sustabdė, reikšmės grąžintos.

| Kas | Kur |
| --- | --- |
| Šaltiniai | `AstraF11/Cave0315` (kopija iš `AstraF11/Cave0314`, ji nepakeista) |
| GI šešėliuoklių rinkinys | tas pats kaip 0.3.13, SHA-256 `CBA7B912E6B96BFF7F063EAF2141A61E3CA87529589E27A66E3D1C08474999A1` |
| Kompiuterio įrankis bandymui | `tools/PhoenixLive/Live.ps1` (į ZIP neįeina) |
| Patikrų žurnalai | `logs/2026-12-23-gi0315`; GPU patikros `logs/2026-12-23-gi0314` |
| Visa ataskaita | `docs/GI_0_3_14_EYE_ADAPTATION.md` |

## Patikros (visos offline)

| Patikra | 0.3.14 | 0.3.15 |
| --- | --- | --- |
| DLL build | 0 įspėjimų, 0 klaidų | 0 įspėjimų, 0 klaidų |
| Eye Adaptation ir Live Tuning, CPU dalis | 66 | 85 (19 naujų: langų perjungimas, STOP) |
| Kompiuterio įrankis | 15/15 | 15/15 |
| Valdymo centras (`Regression.ps1`) | 10 rinkinių | 10 rinkinių, išvestis identiška |
| `ModuleTests`, `CheckWorld.ps1` | 163, 73 | 163, 73 |
| Ekspozicijos GPU dalis | 15/15 | nekartota |
| GI šešėliuokliai, scenos, `Diagnose` | 28/28, 153/153, 130/130, 23/23 | nekartota |

GPU patikros nekartotos, nes tuo metu veikė žaidimas, o visi jų įvesties failai baitų tikslumu sutampa su 0.3.14 (tikrina `Package.py`). Pats langų perjungimas žaidime dar nepatikrintas.

## Diegimas ir grįžimas

1. Uždarykite žaidimą. Pasidarykite aplanko `%USERPROFILE%\AppData\LocalLow\ProjectorGames\FortressCraftPhoenix\PhoenixUltraGI` kopiją (nustatymai).
2. Įdiekite `Phoenix-Graphics-GI-0.3.15.zip` taip pat, kaip diegėte 0.3.14.
3. **Grįžimas:** uždarykite žaidimą ir įdiekite `releases/testing/v0.3.14/Phoenix-Graphics-GI-0.3.14.zip` arba `releases/testing/v0.3.13/Phoenix-Graphics-GI-0.3.13.zip`. Failas `eye-v1.cfg` 0.3.13 versijai netrukdo.

## Bandymas žaidime

Žaidimą paleidžia ir žaidėją valdo tik savininkas. Komandas kompiuteryje vykdo savininkas arba Claude, kai savininkas pasako, kad pasiruošė. Komandos vykdomos PowerShell 7 lange projekto aplanke.

**Skubus sustabdymas bet kada: NUM / žaidimo lange** (visos pradinės reikšmės grąžinamos iš karto) arba `./tools/PhoenixLive/Live.ps1 stop`.

### 0. Pasiruošimas

1. Išjunkite kitas programas, kurios naudoja GPU.
2. Paleiskite žaidimą, įeikite į pasaulį. Žurnale turi būti `Control Center 0.3.15 experimental registered`.
3. Paspauskite NUM /. Išsaugoti grafikos nustatymai įsijungia tik pirmą kartą atidarius meniu (taip buvo ir 0.3.13).
4. Patikrinkite, ar yra kortelė „Eye Adaptation“, ar visos kortelės telpa ir skaitomos.
5. Diagnostics → Live Tuning → ON. Tada uždarykite meniu su NUM / arba tiesiog pereikite į Claude langą. Seansas prasideda.
   - Langus galite perjunginėti, seansas nesustoja.
   - **Neatidarykite meniu patikrinti, ar seansas veikia:** meniu atidarymas (NUM /) yra STOP. Ar veikia, rodo `Live.ps1 status`.
   - Kad žaidimas dirbtų fone, reikia jūsų turimos modifikacijos „PhoenixQoL.WindowAndBackground“ su `run_in_background=true`. Be jos žaidimas, netekęs fokuso, sustoja, o seansas laukia, kol grįšite.
6. `./tools/PhoenixLive/Live.ps1 status` turi rodyti `active=1` ir visas reikšmes.
7. Vienodos sąlygos visam bandymui:

```
./tools/PhoenixLive/Live.ps1 set gi.enabled=1 gi.intensity=15 exposure.comp=0 gi.view=0
./tools/PhoenixLive/Live.ps1 set eye.enabled=0
```

GI Intensity sesijoje buvo 8,0x. Šviesos slopimui vertinti reikia 1–2x: su 8x atšokusi šviesa užgožia tiesioginę ir vaizdas atrodo plokščias.

Jei komanda atmetama, įrankis parašo priežastį ir nieko nepakeičia.

### 1. Be prisitaikymo (Eye Adaptation OFF)

| Vieta | Savininkas | Komanda |
| --- | --- | --- |
| A, apšviesta šachta | Stovi, kamera nejuda, žiūri išilgai šachtos | `Live.ps1 shot A-off` |
| Kelias į B | Eina į tamsią vietą | prieš einant `Live.ps1 mark A-to-B-off` |
| B, šešėlis | Stovi **40 s**: žaidimo ekspozicija į tamsą prisitaiko lėtai, 90 % per ≈ 33 s | `Live.ps1 shot B-off` |
| Kelias į C | Grįžta į šviesą | prieš einant `Live.ps1 mark B-to-C-off` |
| C, šviesa | Stovi 5 s | `Live.ps1 shot C-off` |

### 2. Su prisitaikymu

```
./tools/PhoenixLive/Live.ps1 set eye.enabled=1 eye.strength=50 eye.boost=20 eye.dark=30 eye.light=10
```

Pakartokite tą patį kelią su pavadinimais `A-on`, `A-to-B-on`, `B-on` (stovėti 10 s), `B-to-C-on`, `C-on`. Tada:

```
./tools/PhoenixLive/Live.ps1 trace
```

Rodo kiekvienos atkarpos ekspoziciją (EV), pokyčio trukmę ir GPU laiką.

### 3. Derinimas vietoje B, kamera nejuda

```
./tools/PhoenixLive/Live.ps1 compare eye.enabled=0 -Label B-off -Wait 5 -Undo -Line 0.2,0.5,0.8,0.5
./tools/PhoenixLive/Live.ps1 compare eye.strength=100 -Label B-s100 -Wait 8 -Undo
./tools/PhoenixLive/Live.ps1 compare eye.boost=30 -Label B-b30 -Wait 8 -Undo
```

`-Line` pasirinkite taip, kad linija eitų nuo šviesios vietos į tamsią (0–1 nuo kairiojo viršutinio kampo). Po `-Undo` prieš kitą palyginimą palaukite 10 s.

### 4. Ką patikrinti

| Kas | Priimtina, kai |
| --- | --- |
| Įėjimas į tamsą | pamažu šviesėja, `trace` rodo ≈ 3 s; po to nebekinta |
| Grįžimas į šviesą | trumpai šviesu, per ≈ 1 s normalu |
| Vieta A ir C | `A-on` ir `A-off`, `C-on` ir `C-off` beveik vienodi |
| Šviesos slopimas | `-Line` tvarka lieka: šviesu prie angos, tamsiau gilyn |
| Visai neapšviestos vietos | lieka juodos arba beveik juodos, be pilko rūko |
| Lempos ir fakelas | įjungus, išjungus ar praeinant pro šalį vaizdas nepulsuoja |
| Našumas | GPU ms skirtumas tarp OFF ir ON atkarpų `trace` lentelėje |
| OFF | iš karto grįžta žaidimo ekspozicija |

### 5. Pabaiga

1. Paspauskite NUM /. Visos bandymo reikšmės grąžinamos, seansas baigiamas.
2. Jei kuri nors reikšmė patiko, nustatykite ją meniu ranka: seanso reikšmės neišsaugomos.
3. Nuotraukos, reikšmės ir `trace.csv` lieka `…\PhoenixUltraGI\live\session-<laikas>`.

## Žinomos ribos ir nežinomi dalykai

- Žaidime nepatikrinta: vaizdas, histogramos kaina GPU, ekspozicijos skaitymas, nuotraukų darymas ir galimas trumpas trūktelėjimas, meniu su šešiomis kortelėmis, ar OFF ekspoziciją grąžina iš karto.
- Prisitaikymas šviesina visą vaizdą vienodai. Jis neprideda šviesos ir nekeičia GI, bet labai tamsiose vietose gali išryškėti esamas triukšmas ar rūkas.
- Lempa, užimanti mažiau nei 10 % vaizdo, ekspozicijos nekeičia. Didesnė keičia, bet palaipsniui.
- „Exposure comp.“ ir „Maximum Dark Boost“ sumuojasi tik po žaidimo ribos (−5 EV): kompensacija pati šios ribos neperžengia.
- Nuotraukos matuojamos po ekspozicijos ir tonų suvedimo, todėl santykiai šviesiose vietose suspausti.
