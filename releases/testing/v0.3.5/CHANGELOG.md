# 0.3.5 · eksperimentinė GI vaizdo kokybės pataisa

- Keičiamas tik netiesioginės šviesos skaičiavimas ir jo diagnostika. Meniu, atspindžių, žibintų ir grafikos valdiklių veikimas išlaikytas. Naudojamas tas pats gi-034.cfg.
- Atkuriant pilnos raiškos apšvietimą naudojama iki 16 tos pačios krypties ir plokštumos mėginių. Originalios tekstūros nefiltruojamos.
- Nebenaudojama gavėjo startinė oro ląstelė ir gretimas paviršius už tikrosios kliūties kaip atsarginis šviesos šaltinis. Trūkstamos ir GI nepriimančios reljefo tekstūros nepapildo šviesos lauko.
- Priimamas tik žaidime patvirtintas TB_diffuse sRGB atlasas. Nepridėta jokia ekspozicijos, sodrumo, spalvos ar intensyvumo kompensacija.
- Už kadro likusios šviesos atminties pusėjimo laikas sutrumpintas iki 0,20 s, kad judančių šaltinių pėdsakai mažiau užsiliktų. Tai gali sumažinti indėlį nusisukant nuo angos.
- Atskirti diagnostinių vaizdų matavimai. Papildyti to paties kadro RGB ir roboto žibintų duomenys.
