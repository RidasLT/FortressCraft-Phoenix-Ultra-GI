# Advanced Graphics Control Center 0.3.17 · eksperimentinė versija (Natural Vision ir Share Settings)

Patikrinta tik offline. Žaidime dar nepatikrinta.

## Nauja: „Natural Vision“ (kategorijoje „Eye Adaptation“)

| Valdiklis | Ribos | Numatyta |
| --- | --- | --- |
| Natural Vision | OFF / ON | OFF |
| Dark Desaturation | 0–100 % | 40 % |
| Dark Color Shift | 0–100 % | 10 % |
| Light Recovery Glare | 0–100 % | 20 % |

- Tamsoje tamsūs paviršiai pamažu praranda dalį spalvos ir tampa truputį vėsesni. Šviesiai apšviesti paviršiai, švytintys kristalai ir lempos spalvas išlaiko.
- Grįžus į šviesą vaizdas trumpam pablanksta, tada spalvos ir kontrastas atsigauna.
- Sprendžiama pagal išmatuotą vaizdo šviesumą ir akių prisitaikymą, ne pagal gylį ar patalpą.
- Įprastoje šviesoje arba išjungus vaizdas lieka toks pat kaip 0.3.16. GI, ekspozicija, Bloom ir jūsų spalvų slankikliai nekeičiami.
- Reikia įjungtos Eye Adaptation. Išjungus Natural Vision, Eye Adaptation veikia toliau.

## Nauja: „Share Settings“ (mygtukas lango apačioje)

- **Eksportas:** nukopijuoja kodą su visais grafikos nustatymais, tik GI arba tik Eye Adaptation ir Natural Vision.
- **Importas:** Paste → Validate → Preview → Apply. „Undo Last Import“ grąžina ankstesnius nustatymus, net iš naujo paleidus žaidimą.
- Netinkamas, sugadintas ar nesuderinamas kodas: raudonas įspėjimas su priežastimi, „Apply“ neaktyvus, niekas nepakeičiama.
- Importas taikomas visas arba visai netaikomas. Nepavykus grąžinama visa ankstesnė konfigūracija.
- Kode nėra Live Tuning, diagnostinių vaizdų, kelių, vardų ar kitų asmeninių duomenų. Internetas nenaudojamas.

## Kiti pakeitimai

- Kategorijoje „Eye Adaptation“ atsirado dvi antraštės: „Exposure Adaptation“ ir „Natural Vision Simulation“.
- Live Tuning gali keisti ir keturis Natural Vision parametrus. Jo saugos taisyklės ir STOP nepakeisti.
- GI algoritmas, šešėliuokliai ir 0.3.16 ekspozicijos apsauga nepakeisti.

# 0.3.16 (sklandi ekspozicija)

## Pakeitimai, palyginti su 0.3.15

Keičiasi tik Eye Adaptation, kai ji įjungta (ON). Numatytosios reikšmės tos pačios: 50 %, 2 EV, 3 s, 1 s, OFF.

- **Grįžimas iš tamsos į dienos šviesą švelnesnis.** Vaizdas gali būti ne daugiau kaip 2 EV per šviesus. Anksčiau, staiga išėjus su 100 % / 4 EV, buvo iki 8,7 EV, tai yra balta. Likusi dalis blėsta pagal „Dark to Light Time“, kuris dabar reiškia ilgiausią trukmę.
- **Nebešokinėja ekspozicija ties patalpų ribomis.** Žaidimas ten perjungia kameros fono valymą, ir HDRP tuo metu numeta prisitaikymą. Dabar ekspozicija išlaikoma, o prisitaikymas tęsiasi sklandžiai.
- **Tamsus blyksnis sutrumpintas nuo maždaug 3–5 s iki maždaug 0,1 s.** Jei žaidimo ekspozicijos istorija dingsta, grąžinama paskutinė gera reikšmė. Kas ją ištrina, dar nežinoma, todėl kiekvienas atvejis įrašomas į žurnalą (`eye adaptation …`).
- Prisitaikymas prie tamsos, lempų įtaka (iki 2 EV), kontrastas ir šviesos slopimas nepakeisti.
- GI, šešėliuokliai, Live Tuning ir kiti valdikliai nepakeisti. Eye Adaptation OFF vis dar nieko nekeičia.

# 0.3.15 (Live Tuning ir langų perjungimas)

Pakeitimai, palyginti su 0.3.14:

- **Pataisyta: perjungus langą Live Tuning išsijungdavo dar neprasidėjęs.** Kai žaidimas praranda fokusą, meniu užsidaro. 0.3.14 tai laikė atšaukimu. Dabar jūsų įjungtas Live Tuning prasideda ir tada.
- Jau veikiantis seansas perjungiant langus nesustoja. Perjungimai tik pažymimi `trace.csv` faile (`window left`, `window back`).
- **NUM / sustabdo patikimiau:** veikia ir tada, kai atidarytas kitas žaidimo langas arba ką tik grįžote į žaidimą. Reikšmės grąžinamos kaip ir anksčiau.
- Atidarius meniu po seanso, eilutė rodo „Session ended“, kad būtų aišku, jog seansą sustabdė meniu atidarymas.
- Live Tuning vis dar OFF pagal nutylėjimą, neišsaugomas ir pats neįsijungia. Leidžiami parametrai ir ribos nepakeisti.
- Eye Adaptation, GI ir šešėliuokliai nepakeisti.

# 0.3.14 (akių prisitaikymas ir derinimas žaidimo metu)

Pakeitimai, palyginti su 0.3.13. Visa ataskaita: `docs/GI_0_3_14_EYE_ADAPTATION.md`.

Patikrinta tik offline. Žaidime dar nepatikrinta.

## Nauja: kategorija „Eye Adaptation“

| Valdiklis | Ribos | Numatyta |
| --- | --- | --- |
| Eye Adaptation | OFF / ON | OFF |
| Adaptation Strength | 0–100 % | 50 % |
| Maximum Dark Boost | 0–4 EV | 2 EV |
| Light to Dark Time | 0,5–10 s | 3 s |
| Dark to Light Time | 0,1–5 s | 1 s |

- Naudojama paties žaidimo HDRP automatinė ekspozicija (histogramos režimas). Naujo vaizdo apdorojimo žingsnio nėra.
- Laikas reiškia, per kiek įvyksta 90 % pokyčio.
- Eilutė „Current exposure“ rodo tikrą dabartinę kameros ekspoziciją.
- OFF nieko nekeičia: lieka tiksliai žaidimo ekspozicija.
- Kiekvienas slankiklis turi savo grąžinimo rodyklę. Veikia Restore Defaults, nustatymai išsaugomi.
- Nustatymai laikomi atskirame faile `eye-v1.cfg`, todėl grįžus į 0.3.13 senieji nustatymai lieka tinkami.

## Nauja: „Live Tuning“ (Diagnostics)

- Skirta tik bandymams. Pagal nutylėjimą OFF, įjungimas neišsaugomas.
- Įjungus ir uždarius meniu, žaidimas skaito komandas iš vieno vietinio aplanko. Leidžiama keisti tik 14 išvardytų grafikos parametrų ir daryti paties žaidimo kadro nuotraukas.
- NUM / iš karto sustabdo ir grąžina visas pradines reikšmes. Taip pat stabdo failas `STOP`, komanda `stop`, 10 min be komandų ir išėjimas iš pasaulio.
- Seanso metu nustatymų failai nerašomi.

## Nepakeista

- GI algoritmas, šešėliuokliai ir jų rinkinys: tie patys kaip 0.3.13 (`CBA7B912…99A1`). Šviesos slopimas su atstumu toks pats.
- Visi 0.3.13 valdikliai ir jų nustatymų failai.
- Meniu kortelių plotis suvienodintas (112), kad tilptų šešta grafikos kortelė.
