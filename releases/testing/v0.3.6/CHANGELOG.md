# Advanced Graphics Control Center 0.3.6 · eksperimentinė GI versija

- Tamsių paviršių RGB įrašomi didesniu tikslumu su stochastiniu apvalinimu. 16 384 mėginių ir 64 kanalo riba išlieka, atominės sumos telpa į uint32.
- Stabiliai stebėtos šviesos istorija laikoma pasaulio koordinatėse iki 2,5 s už kadro. Nepastovios šviesos istorija ribojama 0,45 s. Naujas tamsus stebėjimas turi pirmenybę.
- Atskiras PhxGiBounce branduolys skaičiuoja papildomą difuzinį atspindį ant artimų paviršių. Jis naudoja tik tiesioginių stebėjimų istoriją. Papildomas indėlis į istoriją negrąžinamas.
- Paletė naudoja faktinę bloko mValue reikšmę skirtingoms tekstūroms ir stadijoms. Originalios tekstūros neliečiamos.
- Tikrinama artima 13×13×13 blokų sritis kiekvieno aktyvaus atnaujinimo metu. Geometrijos pokytis išvalo šviesos istoriją. Platesnis tūris atnaujinamas dalimis.
- Delta rodo tik pridedamą RGB, be spalvinių atmetimo žymų. GPU eilutėje Lit yra pirminio lauko ląstelės, new yra papildomos ląstelės, kurias pasiekė antrasis etapas. Žurnale pridėti kambario, saulės ir gylio duomenys.
- Paliktas tas pats integruotas NumPad / meniu, 8× maksimali riba ir gi-034.cfg nustatymai. Ekspozicija, aplinkos šviesa ir kitų grafikos valdiklių logika nepakeista.
