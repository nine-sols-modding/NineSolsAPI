# NineSolsAPI

Generic utilities for writing Nine Sols Mods.

## Features
- `ToastManager` - show text messages on screen
- `KeybindManager` - keyboard shortcut registration
- `VersionCompatExtensions` - extension methods useful for supporting multiple game versions simultaneously
- `Preloader` - helps you get references to objects from other scenes by preloading them at runtime. Use [unity-scene-repacker](https://github.com/jakobhellermann/unity-scene-repacker) to avoid incurring the runtime cost.
- `CustomFlagManager` - Utility for storing custom modded data in game saves. Saves containing modded data will be annotated in the main menu. Example usage: https://github.com/SierraFrey/NineSolsAPI-CustomFlagManager-ExampleMod

Additionally, NineSolsAPI disables steam achievements, to prevent you from accidentally getting achievements when messing around with mods.
