# Installation and rollback

**Install only one copy.** The Workshop version and every Control Center package use the same mod ID, `InferSSD.PhoenixReflections`.

## Stable 0.3.3

Subscribe on [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3861377380), or install the ZIP by hand as described below.

## Experimental 0.3.17, or any ZIP

1. Close the game.
2. If you are subscribed on Workshop, unsubscribe first.
3. Back up your settings folder: `%USERPROFILE%\AppData\LocalLow\ProjectorGames\FortressCraftPhoenix\PhoenixUltraGI`.
4. If `%LOCALAPPDATA%\ProjectorGames\FortressCraftPhoenix\Mods\InferSSD.PhoenixReflections` exists, move it to a place outside `Mods`.
5. Extract the ZIP into `%LOCALAPPDATA%\ProjectorGames\FortressCraftPhoenix\Mods\`. The result must be `Mods\InferSSD.PhoenixReflections\1\mod.config` with the DLL next to it.
6. Start the game, enable the mod if asked, enter a world and press **NumPad /**.

## Check the download

In PowerShell: `Get-FileHash .\Phoenix-Graphics-GI-0.3.17.zip`. Compare the result with `SHA256SUMS.txt`.

## Rollback

1. Close the game.
2. Delete `Mods\InferSSD.PhoenixReflections`.
3. Install the older ZIP, or subscribe on Workshop again.
4. If the menu does not accept the settings, restore the backup from step 3 above.

Settings of newer features are in their own files (`eye-v1.cfg`, `vision-v1.cfg`), which older versions ignore. GI settings saved by 0.3.12 or later are reset to defaults by 0.3.11 and older.

## Remove the mod

Delete the mod folder. The `PhoenixUltraGI` settings folder can be deleted too. The mod does not change game files.
