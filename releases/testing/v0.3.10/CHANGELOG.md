# Advanced Graphics Control Center 0.3.10 · eksperimentinė GI versija (Ultra kokybė, erdvinis tikslumas, natyvi HDRP diagnostika)

Pakeitimai, palyginti su 0.3.9 (savininko išbandyta bazinė versija). Visa ataskaita: `docs/GI_0_3_10_ULTRA_QUALITY.md`.

Visa tai patikrinta tik offline, RTX 4090. Gyvai nepatikrinta.

## Nauja

- **GI Quality: 8 / 12 / 24 / 48 / 64 / 128 spindulių.**
  - Anksčiau buvo 4 / 8 / 12. Shader riba pakelta nuo 16 iki 128 (`PHX_GI_MAX_RAYS`).
  - Numatyta reikšmė lieka 8. Matavimai nepateisina kito numatytojo lygio (žr. lentelę žemiau).
  - 48, 64 ir 128 yra eksperimentiniai lygiai. Jie gali būti lėtesni nei 60 FPS.
- **GI Resolution: 50 / 75 / 100 %.**
  - Nauja eilutė GI meniu, iškart po GI Quality. Numatyta 50 % (tai 0.3.9 raiška).
  - Keičiasi tik GI trace ir saulės trace dydis. Natyvi žaidimo raiška nekeičiama.
  - Tekstūros perkuriamos Update metu, ne piešimo metu. Nauja pora sukuriama prieš atlaisvinant senąją. Nepavykus lieka senoji raiška.
  - Jei dydis viršija atminties biudžetą, perjungimo atsisakoma ir tai įrašoma žurnale.
  - Kadras visada naudoja tos pačios raiškos trace ir dalijimo kodą. Dvi raiškos viename kadre nesimaišo.
- **Trumpi patarimai (tooltips).** Rodomi būsenos eilutėje visoms GI eilutėms ir kiekvienam GI View režimui:
  - Normal: „Final image: native + GI“;
  - Indirect: „Bounce light reaching surfaces, no albedo“;
  - Delta: „Exactly what GI adds in Normal“;
  - Direct: „GI light model direct light, no albedo“;
  - Albedo: „Surface colour GI multiplies (GBuffer)“.
- **Naujos žurnalo eilutės** (tik skaitymas, nieko nekeičia):
  - `lights groups [...]`: naudojamos šviesos, sugrupuotos pagal pavadinimą ir tipą;
  - `native fog ...`: žaidimo Developer > Fog puslapio laukai;
  - `gi resolution ...`: raiškos perjungimas;
  - `res=` ir `rays=` eilutėje `owned`;
  - `motion=` ir `motionFS=` pirmame kadre;
  - šviesos modelio suderinamumas palyginimo eilutėje (`modelPx`, `nativeLuma`, `modelDirect`, `modelToNative`, `modelOver`);
  - atlaso eilutėje `binding=`, `id=` ir `mips=`.
- **Atminties biudžetas** pakeltas nuo 192 iki 256 MiB. Prie 4K: 50 % užima 131,0 MiB, 75 % – 155,7 MiB, 100 % – 190,3 MiB.
- **Nustatymų failas** `gi-034.cfg` turi 6 laukus: `1|en|power|range|rays|pct`.
  - 0.3.9 failai su 5 laukais skaitomi. Jų spindulių skaičius pakeičiamas artimiausiu lygiu (4 tampa 8).
  - Grąžinus 0.3.9, jis 6 laukų failo nepriims ir naudos numatytuosius nustatymus.

## Išmatuota (offline, RTX 4090)

Spinduliai. Matuota roboto urvo kambaryje (778 paviršiai) ir tankiame sintetiniame urvo lange (298 575 paviršiai, 64 šviesos ir saulė).

| Spinduliai | Triukšmas (RMS per 37 kadrus) | Paklaida nuo etalono | Gather tankiame lange |
| --- | --- | --- | --- |
| 8 (numatyta) | 15,55 % | 10,54 % | 1,116 ms |
| 12 | 11,14 % | 7,93 % | 1,626 ms |
| 24 | 6,48 % | 4,36 % | 3,144 ms |
| 48 | 4,06 % | 3,00 % | 6,190 ms |
| 64 | 3,19 % | 2,29 % | 8,187 ms |
| 128 | 2,20 % | 1,47 % | 16,250 ms |

Raiška prie 4K. Atminčiai naudotas `GiOwnedBytes`. Natyvaus GPU Memory puslapio skaičiai nesumuoti.

| Raiška | Trace | PhxGiTrace | GI atmintis | Paklaida nuo vieno pikselio idealo |
| --- | --- | --- | --- | --- |
| 50 % (numatyta) | 1920 × 1080 | 0,197 ms | 131,0 MiB | 0,078 % |
| 75 % | 2880 × 1620 | 0,436 ms | 155,7 MiB | 0,097 % |
| 100 % | 3840 × 2160 | 0,763 ms | 190,3 MiB | 0,072 % |

- 50 % raiška bitų tikslumu sutampa su 0.3.9: E_d, trace ir Direct bei Albedo vaizdai.
- Didesnė raiška tikslumo praktiškai nepagerina. Visos trys raiškos atkuria vaizdą iki FP16 tikslumo.
- Apvalių dėmių nepašalina nei spindulių skaičius, nei raiška:
  - raudonos atspindžio dėmės spindulys su visais lygiais lieka 6,1–6,6 m, etalone 6,5 m;
  - dėmės dydį nustato vokselio paviršius ir 4 × 4 atkūrimas.
- Vokselio dydžio eksperimentas su roboto raudona šviesa ant sienos:

  | Langelis | Rodomos dėmės pusės srauto spindulys | Didžiausia vertė |
  | --- | --- | --- |
  | 1 m | 0,73 m | 54 lx |
  | 0,5 m | 0,52 m | 112 lx |
  | 0,25 m | 0,33 m | 386 lx |
  | Tikra | 0,27 m | 1078 lx |

  - Srautas visur išlieka (121–122 lx·m²).
  - 0,5 m langelis tam pačiam 128 m langui reikalautų 768 MiB vietoj 96 MiB. Todėl gamyboje nekeista.

## Nekeista

- GI architektūra, τ 0,12 s, numatyti 8 spinduliai, injekcijos taškas `AfterOpaqueAndSky`.
- Natyvi atmosfera, ekspozicija ir rūkas. GI juos tik skaito.
- Visi Valdymo centro 0.3.3 nustatymai, išsaugojimas, numatytųjų žymos ir atskiri atstatymo mygtukai. Regresija identiška.
