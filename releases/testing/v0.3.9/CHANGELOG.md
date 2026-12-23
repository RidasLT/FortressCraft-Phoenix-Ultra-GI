# Advanced Graphics Control Center 0.3.9 · eksperimentinė GI versija (apšvietimo kokybė ir stabilumas)

Pakeitimai, palyginti su 0.3.8 (išbandyta bazinė versija). Visa ataskaita: `docs/GI_0_3_9_QUALITY_STABILITY.md`.

## Patikrinti pataisymai (patikrinta offline RTX 4090, gyvai nepatikrinta)

- **Šviesa prie pat paviršiaus (P2, raudonos apvalios dėmės).**
  - 0.3.8 taškinės ir prožektorinės šviesos apšvietą skaičiavo tik paviršiaus centre (I·cos/d²) ir tą reikšmę priskirdavo visam 1 m² paviršiui.
  - Šviesai esant arti, tai padaugindavo energiją: 2,4× ties 0,4 m, 9,3× ties 0,2 m (roboto raudona šviesa, siekis 0,5 m), iki 75× ties 5 cm.
  - Karštas paviršius atspindžiu išsiliedavo į dideles apvalias dėmes.
  - 0.3.9 apskaičiuoja tikrą vidutinę apšvietą per paviršių: I × Σ Ω × window² × spot² × matomumas / 1 m².
    - Paviršius skaidomas į 8 × 8 langelius, tolygius kampu, matomu iš šviesos. Kiekvieno langelio erdvinis kampas tikslus.
    - Šešėlis tikrinamas vienu spinduliu kiekvienam paviršiaus ketvirčiui.
  - Tarp 2 ir 3 m vertė tolygiai pereina į 0.3.8 centro vertę. Toliau nei 3 m rezultatas bitų tikslumu toks pat kaip 0.3.8.
  - Paklaida, palyginti su tiesioginiu skaitiniu integravimu: taškinė šviesa ≤ 2,1 %, prožektorius ≤ 1,5 %.
- **Atkūrimas ekrane (P2, P3).**
  - Paviršių apšvieta ekrane interpoliuojama kubiniu B-splainu per 4 × 4 vienos plokštumos paviršius. 0.3.8 naudojo bilinijinę interpoliaciją per 2 × 2.
  - Naudojami tik paviršiai, sujungti su pikselio paviršiumi per egzistuojančius gaunančius paviršius. Todėl vieno bloko siena nepraleidžia šviesos, ir L formos kampas taip pat.
  - Tiesinis apšvietos gradientas atkuriamas tiksliai.
- **Kraštiniai pikseliai.**
  - Sienos, matomos labai įstrižai, dalyje pikselių negaudavo GI (0,74 % bandomojoje scenoje, taškuotos linijos).
  - Atsarginis žingsnis naudoja tos pačios plokštumos taškus iki 0,9 bloko. Neapdorotų pikselių liko 0.
- **Šviesų pasirinkimas (P3).**
  - Naudojama iki 64 šviesų vietoj 32. Tiek pat leidžia žaidimo `PointLightPool` Default biudžetas.
  - Jau pasirinkta šviesa išlaiko vietą, kol naujoji nėra daugiau kaip 2× stipresnė (histerezė).
  - Panašaus stiprumo šviesos ties riba nebesikeičia kas kadrą: per 200 kadrų 489 keitimai virto 0.
  - Žurnale `lights` eilutėje atskirai rodoma `overCap=` ir `kept=`. `culled=` dabar reiškia tik šviesas už lango ribų.

## Patikrinta be pakeitimų (P1, P4, P5)

Patikrinta GPU per gamybinę kompoziciją ir palyginimo branduolį.

- **GI Intensity.**
  - 0× vaizdas bitų tikslumu lygus natyviam.
  - 1/2/4/8× GI priedas tiksliai tiesinis: 2,000×, 4,000× ir 8,000×. Kiekvienam pikseliui jis monotoniškas (0 pažeidimų).
  - Palyginimo branduolio santykis 0,9996, neatitikimų 0.
- **Diagnostiniai režimai.**
  - Delta lygi Normal priedui (0 skirtingų pikselių) ir lygi albedas × Indirect.
  - Albedo lygus GBuffer0.
  - Direct rodo E_d per tą patį atkūrimą (GPU 0,1908, CPU 0,1903).
  - Po visų režimų Normal vaizdas bitų tikslumu tas pats.
- **Saulė prie durų.**
  - Saulės daugiklis veikia: 924 iš 924 saulėtų grindų tekselių, vidurkis 0,5996 = cos.
  - Galinėje kambario dalyje daugiklis lygus 0.
  - Gyvame 0.3.8 žurnale `sunPx=0` buvo teisingas: visi įrašai daryti urve 39 m gylyje (`globalDepth=-39`).

## Našumas (RTX 4090, D3D11 bandymų programa, 0.3.8 ir 0.3.9 kaitaliojant)

- Tankus urvo langas su 64 šviesomis (pusė 0,3 m nuo paviršiaus) ir saule:
  - Direct 0,205 → 0,631 ms (0.3.8 naudojo daugiausia 32 šviesas);
  - Gather 1,117 → 1,114 ms.
- 4K atkūrimas (1920 × 1080 tekselių): 0,065 → 0,200 ms.

## Nepakeista

- GI architektūra, meniu, nustatymų failas (`gi-034.cfg`), Control Center valdikliai.
- Natyvus tiesioginis apšvietimas, ambientas ir ekspozicija.
- Sienų užstojimas.
- Stabili 0.3.3 ir testinė 0.3.8 nepakeistos.
