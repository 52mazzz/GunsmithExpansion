# Gunsmith Expansion

Source code of Gunsmith Expansion, a mod for [Probably Stolen](https://store.steampowered.com/app/4348910/).

- 11 new guns, 2 less-lethal guns with a lethal conversion kit, 14 attachments drawn on the gun
- 3D printing for the new guns, a refurbishing bench, a gun locker, ammo cases and crates
- Vex's Night Armory: stock that follows your gun permits or your black market reputation, contracts,
  an order book, events and a phone line
- A Clandestine Gunsmith start and 6 perks

Players: get it from the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3834619049).
This repository is for modders who want to read the code or make their mod work alongside it.

Current version: **2.0.1** (game 0.46 / 0.46D). `main` follows development, so it can be a little
ahead of the Workshop release; see `CHANGELOG.txt`.

## Building

Requirements: the game, and the .NET SDK 8 or later (the mod targets netstandard2.1).

```
dotnet build -c Release
```

The build references the game's assemblies from the default Steam folder and installs the mod into
`<game>/Mods/GunsmithExpansion`. If the game is somewhere else:

```
dotnet build -c Release -p:GameDir="D:\Games\Probably Stolen"
```

Don't keep a local build and the Workshop subscription active at the same time: the game loads both.

## Layout

| Path | Contents |
|---|---|
| `src/` | All the code, one file per feature (`ModEntry.cs` is the entry point) |
| `Localization/` | Texts, one CSV per language (en, es, fr, ja, ru, zh), one entry per line |
| `Textures/` | Sprites loaded through the game's mod API |
| `Recipes/` | Sprites rebuilt at load time from the player's own game files (the mod ships no game art) |
| `Sounds/` | Ambience and UI sounds |

## For mod authors

- Mod ID: `gunsmith_expansion`. Item identifiers start with `gsx_`; per-save data goes through
  `ModHelper.SetModData*` under the mod ID.
- State the mod keeps on items lives in `GameItem.state` tags, saved with the item:
  `GSX_AMMO_BATCH_MODULE_TAG`, `GSX_AUTOLOADER_BOOL`, `GSX_AUTOLOADER_OFF_BOOL`, `GSX_CALIBER_10_TAG`, `GSX_FRAME_BATCH_MODULE_TAG`, `GSX_LETHAL_CONVERTED_TAG`, `GSX_PLASTIC_QUALITY_MODULE_TAG`, `GSX_POUCH_ACTIVE_TAG`, `GSX_POUCH_CRAFTABLE_BOOL`, `GSX_VEX_CONTRACT_*`, `GSX_WAITING_FRAMES_INT`.
- Most features use the game's own API (`ModHook` events, `ModHelper`, the item/client directories).
  Harmony is used only where no hook exists. Patched methods:

  - `DialogUIManager.SetClientBubbleColor` (`VexBubble.cs`)
  - `DialoguePhoneUIManager.SetClientBubbleColor` (`VexBubble.cs`)
  - `GameItem.DisplayManufacturer` (`Makers.cs`)
  - `GameItem.OnAddedToClientArea` (`Fries.cs`)
  - `GameItem.OnAddedToShowcaseArea` (`Fries.cs`)
  - `GunHelper.DisassembleWeapon` (`Workshop.cs`)
  - `GunOrderData.CreateServiceGun` (`LessLethal.cs`)
  - `GunOrderData.CreateServiceOrder` (`LessLethal.cs`)
  - `GunOrderData.GetTotalReward` (`Progression.cs`)
  - `GunOrderData.IsAccepted` (`LessLethal.cs`)
  - `GunOrderData.OnOrderAccepted` (`Progression.cs`)
  - `GunOrderData.PlayerHasGunOfTier` (`Progression.cs`)
  - `IconProvider.Awake` (`SpriteRecipes.cs`)
  - `ItemMouseDragHandler.EndDrag` (`Fries.cs`)
  - `ItemMouseDragHandler.StartDrag` (`Fries.cs`)
  - `LocHelper.GetLocalizedClientName` (`VexPhone.cs`)
  - `MachinePrinter.FinishPrinting` (`Production.cs`)
  - `MachinePrinter.HandlePrintedItemQuality` (`Production.cs`)
  - `ModUIManager.ShowMod` (`ModDescription.cs`)
  - `MultiPageUIManager.OpenUI` (`Guide.cs`)
  - `NegociationUIManager.BuildGunOrder` (`ShadyBuyerUI.cs`)
  - `RunStats.OnItemSold` (`Fries.cs`)
  - `SaveManager.DecodeNodes` (`SavedShapes.cs`, `SavedTexts.cs`)
  - `ShowcaseHelper.GetDisplayCasePrediction` (`VexCats.cs`, `Workshop.cs`)
  - `StartingPerkIconLoader.Start` (`SpriteRecipes.cs`)
  - `StoreClientListDict.CreateStoreClient` (`Workshop.cs`)
  - `StoreClientListDict.GetClientDisplayName` (`Workshop.cs`)
  - `StoreClientListGun.CreateLLGunSeller` (`Workshop.cs`)
  - `StoreClientListGun.CreateMercGunSeller` (`Workshop.cs`)
  - `StoreClientListGun.CreateULGunSeller` (`Workshop.cs`)
  - `StoreClientListGun.GetRandomBasicOrder` (`Workshop.cs`)
  - `StoreClientListGun.GetRandomHighOrder` (`Workshop.cs`)
  - `StoreClientListGun.GetRandomMidOrder` (`Workshop.cs`)
  - `ToolDirectory.CreateScrewdriver` (`Salvage.cs`)

- If your mod touches the same methods or items and something conflicts, open an issue.
- A broken patch target is skipped and logged instead of stopping the mod (`PatchGuard.cs`).

## License

The code (`src/` and the project files) is MIT licensed, see `LICENSE`.

The art, sounds, recipes and texts (`Textures/`, `Sounds/`, `Recipes/`, `Localization/`, `preview.png`) are not
covered by it: all rights reserved. Ask before reusing them.
