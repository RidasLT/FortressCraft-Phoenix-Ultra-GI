# 0.3.11 · TESTING · laukiama savininko patikros

Šaltiniai AstraF11/Cave0311. Ataskaita docs/GI_0_3_11_LT.md. Patikros logs/2026-12-23-gi0311/{baseline,final}.
DLL 0 įspėjimų ir klaidų. 10 regresijos rinkinių, 25 shaderių patikros, 140 etaloninių, 73 pasaulio, 123 modulio patikros. GPU Acceptance tik 13 skyrius, 12/12.
Neįdiegta. Žaidimo veikimas, HDRP dinaminės raiškos perėjimai, meniu dingimas ir 4K60 dar nepatvirtinti.

1. Patikrinti Control Center 0.3.11 ir paliktą shaderių contract=0.3.10-gi. NumPad / atveria tą patį meniu.
2. Toje pačioje vietoje fiksuota kamera stebėti GI OFF, Normal 1× ir Normal 8× po 30 s. Palyginti be roboto ir jam priartėjus. Fiksuoti kristalus ir šešėlius. Galutinį vaizdą vertinti tik Normal.
3. Su įjungta žaidimo dinamine raiška išbandyti 128 spindulius ir 100 %. Žurnale ieškoti GI viewport, gi paused ir mismatch. Patikrinti Albedo per 100 → 95 → 100 % perėjimą. Jei raiška nesikeitė, bandymas nepatvirtina pataisos.
4. Dingus meniu pažymėti laiką, ar dingo visas HUD, ar tik kortelė, ar buvo menu closed reason ir naujas Control Center open. Patikrinti NumPad /, individualų atkūrimą ir išsaugojimą.
5. Patikrinti sieną, uždarą olą, kasimą, 50/75/100 % bei 8/64/128 spindulių kadro laiką ir faktinę raišką. Atsiradus poslinkiui ar mirgėjimui išjungti GI ir išsaugoti susijusius įrašus.
