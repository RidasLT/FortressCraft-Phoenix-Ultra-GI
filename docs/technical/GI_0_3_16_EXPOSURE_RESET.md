# 0.3.16 · Ekspozicijos šuoliai, tamsus blyksnis ir grįžimas į šviesą · 2026-12-23

Šaltiniai: `AstraF11/Cave0316`. Žurnalai: `logs/2026-12-23-gi0316`. Gyvi įrašai: 0.3.15 seansas `session-20261223-203550`. Visi 0.3.16 rezultatai yra offline.

## 1. Šuoliai einant: patalpos riba

- Žaidimas (`CamDetail.ApplyGameplayCameraClear`) keičia kameros `clearColorMode`, kai pasikeičia `CurrentRoomID`: lauke `Sky`, patalpoje `None`, juodame urve `Color`.
- HDRP 17.2 (`HDCamera.UpdateAntialiasing`) tokį pakeitimą laiko istorijos atstatymu (`resetPostProcessingHistory`). Tą kadrą prisitaikymas yra `Fixed`, todėl ekspozicija peršoka tiesiai į tikslą.
- Įrašuose patalpa keitėsi 6 kartus. Šuolis matomas iškart po pokyčio, kai tikslas skiriasi nuo esamos reikšmės (−0,32 → −1,35; −2,79 → −3,72; −0,15 → −1,61 EV), ir mažas arba nematomas, kai vaizdas jau prisitaikęs.
- Tas pats vyksta ir su žaidimo ekspozicija (OFF). Su 4 EV šuolis galėtų būti daug didesnis.

## 2. Tamsus blyksnis: ekspozicija 0 EV

t = 420,81 s, kadras ≈ 22494, žaidėjas stovi, žaidimas fone, komandų nėra: −5,472 → −0,271 EV, tada pamažu atgal.

- Tai **ne** HDRP atstatymas: jis iš karto peršoktų į tikslą (−5,47), o įraše matomas laipsniškas grįžimas.
- Ankstesnė prielaida apie tuščią HDRP tekstūrą (−0,263 EV) **atmesta**. Pagal grįžimo kreivę nuo −0,263 EV pradžia būtų 24 ms vėliau nei pirmas jau užfiksuotas matavimas. Nuo 0 EV pradžia yra 40 ms anksčiau, tai tinka.
- Tikri Unity branduoliai, pradėti nuo 0 EV toje pačioje scenoje, iki 0,5 EV nuo tikslo grįžta per 3,0 s. Žaidime 3,05 s.
- 0 EV be atstatymo gali atsirasti dviem būdais: istorijos tekstūra išvaloma nuliais arba vieną kadrą galioja `Fixed` ekspozicija su 0 EV. Įrašas jų neatskiria.
- **Kas tai sukėlė, nežinoma.** Atmesta: dinaminė raiška (visame seanse vienas kadro dydis), lango perjungimas (artimiausi 385,8 s ir 430,0 s), patalpos riba, Live Tuning komanda (paskutinė 297 s).

## 3. Sprendimas

| Dalis | Kaip veikia |
| --- | --- |
| `EyeGuard` | Kas kadrą nuskaito 1×1 ekspozicijos tekstūrą (rezultatas po 2–3 kadrų). HDRP atstatymą mato prieš kadrą, dingusią istoriją atpažįsta iš pokyčio, kurio prisitaikymas negalėtų pasiekti. Tada vienam kadrui įrašoma paskutinė gera reikšmė |
| Ribos | Ne daugiau kaip 3 kartai per 2 s, tada paliekama HDRP. Po 0,5 s pertraukos (krovimas) sena reikšmė nenaudojama |
| `EyeModel.Lag` = 2 EV | Apatinė riba seka sceną: vaizdas gali būti per šviesus ne daugiau kaip 2 EV |
| Žurnalas | `eye adaptation HDRP history reset / lost exposure history / frame without automatic exposure`, kadras ir reikšmės, iki 40 eilučių |

Ekspozicija lieka vienas daugiklis visam vaizdui, todėl paviršių šviesumo santykiai ir šviesos slopimas nesikeičia. Naujo vaizdo apdorojimo žingsnio nėra. OFF nieko nerašo ir nenuskaito.

2 EV pasirinkta išmatavus: su 3 EV riba įprastas išėjimas per 1,5 s liktų toks pat kaip 0.3.15 (pikas 2,7–2,9 EV).

## 4. Liko

- Patikrinti žaidime: grįžimas į šviesą su 100 % / 4 EV, patalpos riba, lempos.
- Jei blyksnis pasikartos, žurnalo eilutė atskirs `frame without automatic exposure` nuo `lost exposure history` ir duos tikslų kadrą.
