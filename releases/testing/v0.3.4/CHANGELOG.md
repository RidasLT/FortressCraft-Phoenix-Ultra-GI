# Advanced Graphics Control Center 0.3.4 · eksperimentinė versija

- Vienas Phoenix modas pagal 0.3.3. NumPad / → Global Illumination.
- GI pagal nutylėjimą išjungtas. Intensity 0–8× (1×), Trace Distance 4–32 vokseliai (32), Quality 4/8/12 spindulių (8). Didesnis nei 1× intensyvumas skirtas diagnostikai. Tik GI indėlis dauginamas iš jo.
- Normal rodo įprastą vaizdą, Indirect rodo surinktą šviesą, Delta rodo tik pridedamą GI. Rodyklės atkuria pavienius parametrus. GI būsena ir parametrai saugomi PhoenixUltraGI/gi-034.cfg. Vaizdo režimas po paleidimo visada Normal.
- Vienas difuzinis atspindys iš matytų paviršių. Pusės raiškos spinduliai kerta vokselius iki pirmos kliūties. Nenaudojamas kūgių mip filtravimas. Faktinė geometrija ir blokų užimtumas tikrinami įrašant šviesą, sekant spindulius ir jungiant rezultatą.
- Vietiniai vieno žaidėjo pasauliai. Nereikia papildomo paleidimo argumento ar atskiro GI modo. Fono tamsinimas urvuose leidžiamas. Žaidimo saulė, ekspozicija ir bendras aplinkos apšvietimas nekeičiami.
