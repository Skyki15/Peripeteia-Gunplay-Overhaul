Gunplay Overhaul 1.1.0 (Peripeteia)
===================================

Makes aiming down sights accurate and gives it real, controllable recoil.
Leaning tilts your view, whatever you hold. Firing from the hip shakes
the view instead of kicking it up.

- Aimed shots go exactly where your sights point. In the base game an
  aimed shot follows the gun model, and the model jumps up and drifts
  sideways with every shot, so aimed shots kept landing off the sights.
  That's why aiming felt worse than hip fire.
- Each aimed shot kicks your view up, plus a little left or right. The
  view stays where the kick leaves it: pull the mouse down to stay on
  target, like in most modern shooters. Nothing pulls it back for you.
- Pistols jump in her hands instead: each aimed shot punches
  the gun back toward you and tips the muzzle up, and the sights are back
  on target in about a quarter of a second. The view climbs only a little.
  Revolvers keep their hard kick.
- Each gun's own recoil decides how hard it kicks, so a heavy rifle kicks
  more than a light gun. Shotguns count their pellets (up to
  MaxKick). Recoil grips, muzzle devices and the strength implant still
  help.
- While aiming, the gun jumps less in your hands, and the game's own
  camera tilt from recoil (which sprang back by itself) is gone.
- While aiming, the gun stays centred when you turn. In the base game
  the gun (and her body) trail behind the camera in a turn, so the
  sights swing far off the centre of the screen.
- Firing from the hip shakes your view instead of kicking it up: each
  shot rattles the view a little, and it settles when you stop. The gun
  keeps its place on the screen. Guns with a higher rate of fire shake
  it more. Looks only: your shots
  aren't moved by it, and the spread of hip fire is the game's.
  In third person every shot does this, aimed or not.
- Crouched with a gun and not aiming, the gun sinks lower on the screen
  in first person and comes back up when she stands. Shots still go to
  the crosshair.
- Leaning (Q/E) tilts your view and slides it to the side, and what she
  holds and her arms keep their place on the screen: a gun (hip fire or
  aiming), a melee weapon or empty hands. Only her upper body leans out
  with the view; her legs stay where they are. In the base game the gun
  tilts up to 45 degrees in a lean and swings across the screen.
- Leaning in eases in and out, like leaning back already does, instead
  of starting and stopping sharply.
- Optional: lean with a press of Q or E instead of holding the key
  (LeanToggle).
- In third person she leans at the waist by the same tilt (by default
  30 degrees standing and 40 crouched) instead of bending over by about
  60 degrees, with what she holds in her hands. The camera still peeks
  to the side as in the base game.

Works with Gunsmith, the Weapon HUD Editor, Melee Overhaul (the gun in
her left hand shakes the view too) and Enhanced Combat AI
(enemies are not changed).
Nothing is written into your save.


REQUIREMENTS
------------
- Peripeteia (Steam, PC).
- BepInEx 6 bleeding edge, build 793, Unity IL2CPP x64 (the version the
  mod was tested with). The file is
      BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip
  from https://builds.bepinex.dev/projects/bepinex_be
  BepInEx 5 and the "Unity.Mono" versions do NOT work: the game is IL2CPP.


INSTALLATION
------------
1. Open the game folder: in Steam, right-click Peripeteia > Manage >
   Browse local files (the folder with Peripeteia.exe in it).
2. Extract the BepInEx zip into that folder. Next to Peripeteia.exe there
   is now a BepInEx folder, a dotnet folder, winhttp.dll and
   doorstop_config.ini.
3. Start the game once, wait for the main menu, then quit. The first start
   takes a few minutes and needs an internet connection: BepInEx downloads
   Unity's engine libraries once and builds the files mods need from them.
   After that it works offline. A black console window with BepInEx's log
   opens together with the game; that is normal.
4. Extract this mod's zip into the game folder too, so the mod ends up at
       Peripeteia\BepInEx\plugins\GunplayOverhaul\GunplayOverhaul.dll
5. Start the game. The console (and BepInEx\LogOutput.log) now shows
       Gunplay Overhaul 1.1.0 loaded - aimed shots follow the sights,
       recoil climbs the view, the gun stays centred when turning,
       leaning tilts the view, hip fire shakes the view,
       crouching lowers the gun.

Steam Deck / Linux (Proton): BepInEx only loads with this in the game's
launch options (Steam > right-click Peripeteia > Properties > General >
Launch options):
    WINEDLLOVERRIDES="winhttp=n,b" %command%


SETTINGS
--------
File: BepInEx\config\community.peripeteia.recoiloverhaul.cfg (written at
the first start).

[Aim Down Sights]
- Enabled             On/off for the whole mod. Default on.
- ClimbStrength       How far each shot kicks your view up. It scales each
                      gun's own recoil (about 0.8 degrees a shot for the
                      AK Clone at the default). 0 = no kick. Default 0.16.
- Sideways            Random left or right kick on each shot, as a part of
                      the upward kick. 0 = straight up only. Default 0.3.
- MaxKick             The most one shot can kick your view up (degrees).
                      Keeps shotguns and very heavy guns in check.
                      Default 5.
- KickTime            How quickly a kick lands (seconds). Smaller is
                      snappier, bigger is smoother. Default 0.04.
- GunKick             How much the gun still jumps in your hands while
                      aiming. Looks only: shots go where the sights point
                      anyway. 1 = the game's full jump, 0 = still.
                      Default 0.3.
- PistolKick          How hard pistols (not revolvers) jump in your hands
                      with each aimed shot. Looks only. 0 = they kick
                      like the other guns (the view climbs). Default 1.
- SteadyAim           Keeps the gun centred while you turn when aiming.
                      1 = no trailing behind the camera, 0 = the game's
                      trailing. Default 1.

[Hip Fire]
- ShakeStrength       How much your view shakes when firing from the hip.
                      Guns with a higher rate of fire shake it more.
                      0 = no shake, 1 = half as much, 2 = full.
                      Default 2.
- CameraRecoil        The game's camera recoil when firing from the hip:
                      each shot tilts your view up and it sinks back by
                      itself. Default off.
- CrouchGun           How far the gun sinks on the screen when you crouch
                      without aiming (first person). 1 = normal, 2 =
                      twice as far, 0 = off. Default 1.

[Lean]
- SteadyLean          Keeps what she holds and her arms in place on the
                      screen when you lean (Q/E), with a gun, a melee
                      weapon or empty hands: in first person her upper
                      body leans with your view and her legs stay where
                      they are, in third person she leans at the waist
                      by the same tilt. 1 = on, 0 = the game's lean.
                      Default 1.
- LeanTilt            How far you tilt at a full lean standing
                      (degrees): your view in first person (what she
                      holds and her arms tilt with it), her body in
                      third person. 0 = no tilt. Needs SteadyLean.
                      Default 30.
- LeanTiltCrouched    The same when crouched (degrees): crouched she can
                      lean further, since her hips tilt too. In between,
                      it blends as she crouches. Needs SteadyLean.
                      Default 40.
- LeanSmoothing       How softly you lean in (seconds). The game moves
                      you into a lean at one speed that starts and stops
                      sharply; this eases the start and the end. Leaning
                      back stays as in the game (it is already smooth).
                      Higher = softer and slower, 0 = the game's
                      lean-in. Needs SteadyLean. Default 0.1.
- LeanToggle          Lean (Q/E) with a press instead of holding the
                      key: Q or E leans, the same key again stops
                      leaning, the other key leans the other way.
                      Holding Left Alt (fluid lean) also stops it.
                      Off = hold to lean, as in the game. Default off.

With the Peripeteia Mod Configurator (1.0.3 or later) installed,
LeanToggle and ShakeStrength are in its menu (F9) and can be changed
in-game. The other settings are only in the settings file.


UNINSTALL
---------
Delete the folder BepInEx\plugins\GunplayOverhaul (and, if you like, the
file BepInEx\config\community.peripeteia.recoiloverhaul.cfg).


CHANGELOG
---------
1.1.0  Crouched with a gun and not aiming, the gun sinks lower on the
       screen and comes back up when she stands (CrouchGun).
1.0.0  Firing from the hip shakes your view a little instead of kicking
       it up, more for guns with a higher rate of fire (ShakeStrength,
       in the Mod Configurator menu; CameraRecoil brings the game's
       kick back). In third person every shot does this, aimed or not.
       New recoil for pistols while aiming: the gun punches back in her
       hands and comes straight back on target, and the view climbs only
       a little (PistolKick). Revolvers keep their hard kick.
0.5.5  Only LeanToggle is shown in the Mod Configurator menu (F9); the
       other settings stay in the settings file.
0.5.4  Leaning tilts 30 degrees standing and 40 crouched by default
       (LeanTilt, new LeanTiltCrouched), up from 10.
0.5.3  New setting LeanToggle: lean with a press of Q or E instead of
       holding the key.
0.5.2  Leaning in eases in and out (LeanSmoothing) instead of starting
       and stopping sharply. Leaning back is unchanged.
0.5.1  In first person her legs stay where they are when you lean. Only
       her upper body leans out with the view; before, her whole body
       slid out, legs too.
0.5.0  Renamed from Recoil Overhaul to Gunplay Overhaul. If you had
       Recoil Overhaul, delete BepInEx\plugins\RecoilOverhaul. Your
       settings file keeps its name and carries over.
0.4.3  The lean works with empty hands and melee weapons too.
0.4.2  In third person she leans by the same tilt as the first-person
       view (LeanTilt) instead of about 60 degrees.
0.4.1  Leaning tilts your view in hip fire too. The lean settings have
       their own section, [Lean].
0.4.0  Leaning while aiming tilts your view (LeanTilt); the gun and her
       arms stay in place on the screen.
0.3.0  While aiming, the gun stays upright when you lean (SteadyLean).
0.2.0  While aiming, the gun stays centred when you turn (SteadyAim).
0.1.0  First version.
