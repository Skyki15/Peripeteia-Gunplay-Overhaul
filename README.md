# Gunplay Overhaul

BepInEx mod for the game Peripeteia. Accurate aiming down sights, controllable recoil, leaning and hip-fire shake.

**Download:** [Gunplay Overhaul on ModDB](https://www.moddb.com/games/peripeteia/addons/gunplay-overhaul)

See [README.txt](README.txt) for the full guide, settings and changelog.

## Install

Requires BepInEx 6 bleeding edge build 793 (`BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip` from https://builds.bepinex.dev/projects/bepinex_be). BepInEx 5 and the Mono versions don't work: the game is IL2CPP.

Put `GunplayOverhaul.dll` into `Peripeteia\BepInEx\plugins\GunplayOverhaul\`.

## Building

```
dotnet build -c Release -p:GameDir="C:\path\to\Peripeteia"
```

The game folder must have BepInEx installed and started once (for the `BepInEx\interop` assemblies). The build copies the mod into `BepInEx\plugins\GunplayOverhaul`.

## License

MIT
