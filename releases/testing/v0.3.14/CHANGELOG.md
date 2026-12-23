# Advanced Graphics Control Center 0.3.14 · eksperimentinė versija (akių prisitaikymas ir derinimas žaidimo metu)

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
