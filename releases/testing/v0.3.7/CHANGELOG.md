# Advanced Graphics Control Center 0.3.7 · eksperimentinė GI versija · GI posistemis pakeistas

- **GI šviesa nebeimama iš kameros vaizdo.** Tiesioginė apšvieta skaičiuojama pasaulio erdvėje iš žaidimo `Light` komponentų: saulės, ARTHER robotų, mašinų ir žaidėjo šviesų. Laikomasi HDRP 17.2 taisyklių:
  - vienetai: kandela taškinėms ir prožektorių šviesoms, liuksai kryptinėms;
  - spalva `color.linear × intensity` ir spalvos temperatūra;
  - `lightDimmer`, `affectDiffuse`;
  - atstumo lango, prožektoriaus kampo ir išnykimo atstumu slopinimas.

  Kiekvienam paviršiui šešėlis tikrinamas vokselių DDA spinduliu.
- **Apšvieta saugoma paviršiams.** 128³ lange kiekvienam bloko paviršiui saugomos dvi apšvietos RGB9E5 formatu: tiesioginė E_d ir netiesioginė E_i.
  - E_i renkama kosinusu svertais pusrutulio spinduliais iš kitų paviršių spinduliuotės ρ/π·(E_d + E_i).
  - Taip gaunami keli atspindžiai, šviesa už kampo ir šviesa nuo ekrane nematomų paviršių.
  - Kaupimo laiko konstanta 0,12 s.
- **Mėlynos spalvos priežastis ištaisyta.** 0.3.4–0.3.6 paletė atlaso eilutes skaičiavo nuo apačios, todėl beveik visi blokai gavo mėlyną albedą (0,13 / 0,09 / 0,86).
  - Dabar eilutės skaičiuojamos nuo viršaus, kaip žaidimo `TerrainUVCoord`.
  - Pavyzdžiai iš žaidimo atlaso: uola (0,054 / 0,044 / 0,035), smėlis (0,40 / 0,26 / 0,087), sniegas (0,78 / 0,87 / 0,92).
- **Užstojimas tikslus.** Vieno bloko siena ir visiškai uždara ertmė praleidžia lygiai 0. Saulė apšviečia paviršių tik tada, kai spindulys palieka langą per orą.
- **Požeminė saulė.** Žaidimo saulės slopinimas po žeme (`SunControl`) išlaikomas, nes kiekvieną kadrą skaitomas esamas šviesos intensyvumas.
- **Lango poslinkis.** Pasislinkus langui, naujai įėjusių ląstelių senoji netiesioginė apšvieta nenaudojama.
- **Nepakeista:** kompozicija, ekspozicija, 8× riba, meniu ir kiti grafikos valdikliai. GPU eilutėje vietoj „new“ rodoma „bounce“: tai paviršiai, apšviesti tik netiesiogiai. Žurnale yra eilutė `lights used=… found=…` su naudojamų šviesų sąrašu.
