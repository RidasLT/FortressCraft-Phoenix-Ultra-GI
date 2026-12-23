# Phoenix Ultra GI Control Center 0.3.2

## Atmosfera

- Fog density keičia aktyvios žaidėjo kameros HDRP rūko tankį nuo 0 iki 200 %. 100 % palieka žaidimo reikšmę. 50 % padvigubina vidutinį laisvąjį kelią. 200 % jį sumažina perpus iki HDRP nustatytos mažiausios 1 m ribos. Slankiklis kas kadrą remiasi naujai sumaišytos zonos reikšme.
- Ankstesnis Fog jungiklis pakeistas 0 % padėtimi. Ji išjungia visą kameros rūką. Grąžinus teigiamą tankį vėl taikoma žaidimo būsena. Volumetric fog išjungia tik tūrinę dalį. Jis rodomas, kai HDRP ją jau naudoja. Zonose be rūko efektas neįjungiamas.
- Fog color RGB valdo pastovią spalvą, Sky fog tint RGB keičia dangaus spalvos atspalvį. Rodoma aktyvaus režimo grupė su spalvos peržiūra. Vietiniai rūko tūriai, jų tankis ir bendras šviesumas nekeičiami.
- Trikampis žymi pradinę reikšmę. Rodyklė atkuria vieną parametrą. Pakeisti nustatymai lieka oranžiniai.

## Pašalinta ir perkelta

Pašalinta Color filter RGB, Shadow brightness, Shadows RGB, Shadow zone start ir end, Micro shadows ir Micro opacity, Motion blur ir Blur intensity. Jų reikšmės paliekamos žaidimui. Pirmą kartą sukuriant graphics-v3.cfg iš graphics-v2.cfg arba graphics-v1.cfg perkeliami likę pasirinkimai. Senas Fog OFF tampa 0 %, Fog ON palieka gimtąjį zonos tankį. Seni failai išsaugomi. Atspindžių ir prožektorių valdymas nepakeistas.

## Rankinis bandymas

Uždarius žaidimą išskleisti ZIP į %USERPROFILE%\AppData\Local\ProjectorGames\FortressCraftPhoenix\Mods\ . Keisti tik InferSSD.PhoenixReflections\1. GI05-Test pasaulyje spausti NumPad / ir pasirinkti Graphics > Atmosphere. Lauke palyginti 100, 50, 0 ir 200 %, tada atkurti 100 %. Palyginti tūrinio rūko jungiklio poveikį, patikrinti RGB ir perėjimą į patalpą. Player.log įrašai Atmosphere/Fog density rodo prašytą santykį ir nuskaitytą parametrą. Vaizdas žaidime dar nepatikrintas.
