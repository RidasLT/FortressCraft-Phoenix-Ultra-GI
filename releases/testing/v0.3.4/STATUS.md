# 0.3.4 · TESTING · laukia savininko bandymo

Phoenix 1.00d, Unity 6000.2.7f2, HDRP 17.2.0, tikslas D3D11. Šaltiniai AstraF11/Cave034, rinkinys build/Cave034Builder/Build/StandaloneWindows64/out, patikros logs/2026-12-23-gi034. Stabili kopija backups/2026-12-23-cc033-cave-02.

## Patikra žaidime savininkui

1. Bandymui naudoti tik vieną aktyvią InferSSD.PhoenixReflections kopiją. Saugoti 0.3.3 atskirai, neperrašyti Workshop katalogo ir kartu nenaudoti InferSSD.PhoenixUltraGI. ZIP viduje yra visa vietinio modo struktūra. Ankstesnio GI argumento nereikia.
2. Vietiniame pasaulyje paspausti NumPad / ir pasirinkti Global Illumination. Pirmą kartą GI OFF. Patikrinti ankstesnius atspindžius, prožektorius, šešėlius ir grafikos parametrus. Užfiksuoti 4K kadrų laiką. Aparatinis dinaminis mastelis turi būti 1×1, viena kamera be MSAA ir XR.
3. Prie parodytos iškyšos atsukti kamerą į apšviestą angą ir gretimą sieną. Įjungti GI, palaukti stabilios kameros, vokselių įkėlimo ir GPU būsenos. Įprastu vaizdu toje pačioje vietoje palyginti OFF / ON / OFF nekeičiant ekspozicijos. Nufotografuoti abu variantus. Patikrinti Indirect ir Delta, tada grąžinti Normal. Palyginti 0× ir 1×, 4 ir 32 vokselius, visus kokybės lygius bei atskirą atkūrimą.
4. Žengti po blokais ir atgal. Slinkti GI sąrašu iki diagnostikos. Pažymėti kambario ID, gylio koeficientą, saulės intensyvumą, HDRP ekspozicijos daugiklį ir Composite būseną abiejose vietose. Kai CurrentRoomID nėra -1, SunControl gali nustatyti tikslinį saulės intensyvumą į nulį. Jei visi stebimi paviršiai juodi, šviesos šaltinio nelieka. Centre: GI added patvirtina RGB prieaugį centrinėje srityje prieš tolesnius HDRP etapus. Matomumą tikrinti galutiniame vaizde.
5. Patikrinti tamsią uždarą ertmę ir vieno bloko sieną, šviesos likučius po kasimo, mirgėjimą bei vaizdą judant. Pamatuoti bent po 60 s OFF ir ON tuo pačiu maršrutu. 60 FPS biudžetas 16,67 ms visam kadrui. Patikrinti nustatymus po paleidimo iš naujo. Sutrikus išjungti GI ir grįžti prie išsaugotos 0.3.3.
 
## Įrodymai ir ribos

DLL 0 įspėjimų ir 0 klaidų. 10 ankstesnių grafikos testų rinkinių, 29 adapterio ir matomumo patikros su imitacijomis. FXC ir DXC po 7 GI branduolius, keturi atominiai mainai išliko. Du vienodi galutinio rinkinio generavimai. Unity žurnale 34 Vulkan įspėjimų eilutės apie galimai neinicializuotas reikšmes. Taip pat užfiksuoti licencijos kliento ir TLS pranešimai, rinkinio generavimas baigtas kodu 0. Vulkan neišbandytas.

Sintetinis 8 spindulių modelis, 256 pasukimai. Atvira 0,065918, dalinė kliūtis 0,032715, pilna siena 0. GPU vykdymas, realus vaizdas, stabilumas, pasaulių keitimas ir RTX 4090 4K našumas nematuoti. Nematytų paviršių šviesa nežinoma. Gretimi paviršiai gali dalytis ta pačia oro ląstele. Galimi kampų artefaktai, triukšmas ir uždelstas atsinaujinimas. Po pirmo įjungimo išjungtas GI neįrašo GI komandų, tačiau laiko išteklius pakartotiniam įjungimui iki atsiejimo.
