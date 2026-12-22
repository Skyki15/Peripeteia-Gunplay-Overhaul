using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace GunplayOverhaul;

/// <summary>
/// Gunplay Overhaul (Recoil Overhaul before 0.5.0; the GUID and settings file keep the old name): aiming down sights is accurate and its recoil is a real climb of the view that the player pulls
/// back down. Hip fire shakes the view (Shake.cs) instead of the game's upward camera recoil; its spread stays. Crouching lowers the gun on the screen (Crouch.cs). Leaning (Lean.cs) tilts the view whatever she holds.
/// </summary>
[BepInPlugin(Guid, Name, Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "community.peripeteia.recoiloverhaul"; // kept: the settings file keeps its name
    public const string Name = "Gunplay Overhaul";
    public const string Version = "1.1.0";

    internal static ManualLogSource L;

    internal static ConfigEntry<bool> Enabled, LeanToggle, HipCamera;
    internal static ConfigEntry<float> Climb, Sideways, MaxKick, KickTime, GunKick, SteadyAim, SteadyLean, LeanTilt, LeanTiltCrouched,
        LeanSmoothing, ShakeStrength, PistolKick, CrouchGun;

    public override void Load()
    {
        L = Log;
        // Only LeanToggle and ShakeStrength are shown in the Mod Configurator (F9, 1.0.3 or later); the rest stay in the settings file.
        const string Hidden = "Hidden";
        const string s = "Aim Down Sights";
        Enabled = Config.Bind(s, "Enabled", true, new ConfigDescription(
            "Turns the whole mod on or off. While aiming down sights, shots go exactly where the sights point, each " +
            "shot kicks your view up (the view stays there: pull the mouse down to stay on target), and the gun stays " +
            "centred when you turn. Leaning tilts your view (with a gun, a melee weapon or empty hands) while what she " +
            "holds and her arms stay in place on the screen. Firing from the hip shakes your view instead of kicking it up.", null, Hidden));
        Climb = Config.Bind(s, "ClimbStrength", 0.16f, new ConfigDescription(
            "How far each shot kicks your view up. It scales each gun's own recoil, so heavy guns still kick more than " +
            "light ones (about 0.8 degrees a shot for the AK Clone at 0.16). 0 = no kick.",
            new AcceptableValueRange<float>(0f, 1f), Hidden));
        Sideways = Config.Bind(s, "Sideways", 0.3f, new ConfigDescription(
            "Random left or right kick on each shot, as a part of the upward kick. 0 = straight up only.",
            new AcceptableValueRange<float>(0f, 1f), Hidden));
        MaxKick = Config.Bind(s, "MaxKick", 5f, new ConfigDescription(
            "The most one shot can kick your view up (degrees). Keeps shotguns and very heavy guns in check.",
            new AcceptableValueRange<float>(0.5f, 20f), Hidden));
        KickTime = Config.Bind(s, "KickTime", 0.04f, new ConfigDescription(
            "How quickly a kick lands (seconds). Smaller is snappier, bigger is smoother.",
            new AcceptableValueRange<float>(0.01f, 0.2f), Hidden));
        GunKick = Config.Bind(s, "GunKick", 0.3f, new ConfigDescription(
            "How much the gun still jumps in your hands while aiming. Looks only: shots go where the sights point anyway. " +
            "1 = the game's full jump, 0 = the gun stays still.",
            new AcceptableValueRange<float>(0f, 1f), Hidden));
        PistolKick = Config.Bind(s, "PistolKick", 1f, new ConfigDescription(
            "Pistols while aiming (not revolvers): how hard the gun jumps in your hands with each shot (back toward you, " +
            "muzzle up, and straight back on target). The view climbs only a little. Looks only: shots go where the " +
            "sights point. 0 = pistols kick like the other guns (the view climbs).",
            new AcceptableValueRange<float>(0f, 2f), Hidden));
        SteadyAim = Config.Bind(s, "SteadyAim", 1f, new ConfigDescription(
            "Keeps the gun centred while you turn when aiming down sights. The game lets the gun (and her body) trail " +
            "behind the camera when you turn, which swings the sights off the centre of the screen. " +
            "1 = no trailing, 0 = the game's trailing.",
            new AcceptableValueRange<float>(0f, 1f), Hidden));
        ShakeStrength = Config.Bind("Hip Fire", "ShakeStrength", 2f, new ConfigDescription(
            "How much your view shakes when firing from the hip, and with every shot in third person: each shot rattles it a little, and it settles " +
            "when you stop. Guns with a higher rate of fire shake it more. Looks only: your " +
            "shots aren't moved by it. 0 = no shake, 1 = half as much, 2 = full.",
            new AcceptableValueRange<float>(0f, 2f)));
        HipCamera = Config.Bind("Hip Fire", "CameraRecoil", false, new ConfigDescription(
            "The game's camera recoil when firing from the hip, and with every shot in third person: each shot tilts your view up and it sinks back by " +
            "itself. Off = it doesn't. The spread of hip fire is the game's either way.", null, Hidden));
        CrouchGun = Config.Bind("Hip Fire", "CrouchGun", 1f, new ConfigDescription(
            "Crouched with a gun and not aiming, the gun sinks lower on the screen in first person, and comes back up when " +
            "she stands. 1 = normal, 2 = twice as far, 0 = off (in the base game the gun comes up a little when crouched).",
            new AcceptableValueRange<float>(0f, 2f), Hidden));
        const string ln = "Lean";
        SteadyLean = Config.Bind(ln, "SteadyLean", 1f, new ConfigDescription(
            "Keeps what she holds and her arms in place on the screen when you lean (Q/E), with a gun (hip fire or " +
            "aiming), a melee weapon or empty hands: in first person her upper body leans with your view and her " +
            "legs stay where they are, in third person she leans at the " +
            "waist by the same tilt. In the base game the gun tilts up to 45 degrees in a lean and swings across the " +
            "screen, and she bends over by about 60 degrees. 1 = on, 0 = the game's lean.",
            new AcceptableValueRange<float>(0f, 1f), Hidden));
        LeanTilt = Config.Bind(ln, "LeanTilt", 30f, new ConfigDescription(
            "How far you tilt at a full lean (Q/E) standing (degrees): your view in first person (what she holds and " +
            "her arms tilt with it, so they keep their place on the screen), her body in third person. 0 = no " +
            "tilt, the view only slides sideways. Needs SteadyLean.",
            new AcceptableValueRange<float>(0f, 60f), Hidden));
        LeanTiltCrouched = Config.Bind(ln, "LeanTiltCrouched", 40f, new ConfigDescription(
            "The same when crouched (degrees): crouched she can lean further, since her hips tilt too. In between, " +
            "it blends as she crouches. Needs SteadyLean.",
            new AcceptableValueRange<float>(0f, 60f), Hidden));
        LeanSmoothing = Config.Bind(ln, "LeanSmoothing", 0.1f, new ConfigDescription(
            "How softly you lean in (Q/E) (seconds). The game moves you into a lean at one speed that starts and " +
            "stops sharply; this eases the start and the end. Leaning back stays as in the game (it is already " +
            "smooth). Higher = softer and slower, 0 = the game's lean-in. Needs SteadyLean.",
            new AcceptableValueRange<float>(0f, 0.5f), Hidden));
        LeanToggle = Config.Bind(ln, "LeanToggle", false,
            "Lean (Q/E) with a press instead of holding the key: Q or E leans, the same key again stops leaning, the " +
            "other key leans the other way. Holding Left Alt (fluid lean) also stops it. Off = hold to lean, as in " +
            "the game.");

        Patches.Apply();
        Log.LogInfo($"{Name} {Version} loaded - aimed shots follow the sights, recoil climbs the view, the gun stays " +
                    "centred when turning, leaning tilts the view, hip fire shakes the view, crouching lowers the gun.");
    }
}

internal static class Patches
{
    private static Harmony _harmony;

    public static void Apply()
    {
        _harmony = new Harmony(Plugin.Guid);
        int ok = 0;
        // The shot: aimed shots leave along the sight line, and each one adds a kick.
        if (TryPatch(AccessTools.Method(typeof(Shoot), nameof(Shoot.Fire),
                new[] { typeof(Vector3), typeof(LayerMask), typeof(int), typeof(bool) }),
            new HarmonyMethod(typeof(Patches), nameof(FirePrefix)), new HarmonyMethod(typeof(Patches), nameof(FirePostfix)))) ok++;
        // The game's camera tilt from recoil (it springs back by itself) is taken out, aiming and in hip fire. After
        // Melee Overhaul's postfix (the left gun's share of the tilt), before Third Person's (Last, reads the camera).
        if (TryPatch(AccessTools.Method(typeof(PlayerShootScript), nameof(PlayerShootScript.Update)),
            null, new HarmonyMethod(typeof(Patches), nameof(ShooterPostfix)) { priority = Priority.Low })) ok++;
        // The kick is added to the mouse look before the camera uses it; after the camera has turned, the gun's holder
        // turns with it while aiming.
        if (TryPatch(AccessTools.Method(typeof(CameraPivot), nameof(CameraPivot.Update)),
            new HarmonyMethod(typeof(Patches), nameof(CameraPrefix)), new HarmonyMethod(typeof(Patches), nameof(CameraPostfix)))) ok++;
        // Her movement script turns the gun's holder and her body toward the camera with a delay: while aiming, they
        // land on the camera's turn at once. It also rolls the gun and her spine in a lean: taken out again (her upper
        // body leans with the view instead).
        if (TryPatch(AccessTools.Method(typeof(PlayerMovement), nameof(PlayerMovement.Update)),
            new HarmonyMethod(typeof(Patches), nameof(MovePrefix)), new HarmonyMethod(typeof(Patches), nameof(MovePostfix)))) ok++;
        // The gun's own jump in the hands, made smaller while aiming. First among the postfixes, so the Weapon HUD
        // Editor and Gunsmith (which also change the gun's pose after the game) build on the smaller jump.
        if (TryPatch(AccessTools.Method(typeof(Shoot), nameof(Shoot.gunUpdate), Type.EmptyTypes),
            new HarmonyMethod(typeof(Patches), nameof(GunUpdatePrefix)),
            new HarmonyMethod(typeof(Patches), nameof(GunUpdatePostfix)) { priority = Priority.First })) ok++;
        // Her IK pass: in a lean, her hands are put on what she holds as if she stood upright.
        bool ik = TryPatch(AccessTools.Method(typeof(IKControl), nameof(IKControl.OnAnimatorIK)),
            new HarmonyMethod(typeof(Patches), nameof(IkPrefix)), new HarmonyMethod(typeof(Patches), nameof(IkPostfix)));
        // After everything is placed: the lean's slide and tilt for her body, the gun and the view. After Dodge's and
        // Sliding's poses (they go first), before other mods' hand and finger work.
        bool late = TryPatch(AccessTools.Method(typeof(CameraPivot), nameof(CameraPivot.LateUpdate)),
            null, new HarmonyMethod(typeof(Patches), nameof(LatePostfix)) { priority = Priority.High });
        if (ik) ok++;
        if (late) ok++;
        Lean.BodyHooked = ik && late;
        // LeanToggle: the game reads the lean keys (Q/E) here; a press keeps the lean until the key is pressed again.
        if (TryPatch(AccessTools.Method(typeof(Axisbind), nameof(Axisbind.getValue)),
            null, new HarmonyMethod(typeof(Patches), nameof(LeanKeyPostfix)))) ok++;
        // Hip fire's shake is taken off the camera before the game's updates look at it; first of all prefixes, since it
        // went on after Sliding's and the lean's changes.
        foreach (var m in new[] { AccessTools.Method(typeof(PlayerMovement), nameof(PlayerMovement.Update)),
                     AccessTools.Method(typeof(CameraPivot), nameof(CameraPivot.Update)),
                     AccessTools.Method(typeof(CameraPivot), nameof(CameraPivot.LateUpdate)),
                     AccessTools.Method(typeof(PlayerShootScript), nameof(PlayerShootScript.Update)) })
            if (TryPatch(m, new HarmonyMethod(typeof(Patches), nameof(ShakeOffPrefix)) { priority = Priority.First })) ok++;
        Plugin.L.LogInfo($"Hooks: {ok}/12");
    }

    private static bool TryPatch(MethodBase method, HarmonyMethod prefix, HarmonyMethod postfix = null)
    {
        if (method == null)
        {
            Plugin.L.LogWarning($"A game method to hook wasn't found ({prefix?.methodName ?? postfix?.methodName}).");
            return false;
        }
        try
        {
            _harmony.Patch(method, prefix, postfix);
            return true;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Could not hook {method.DeclaringType?.Name}.{method.Name}: {e.Message}");
            return false;
        }
    }

    private static void FirePrefix(Shoot __instance, Vector3 target, out Recoil.Shot __state)
    {
        __state = default;
        try { Recoil.BeforeFire(__instance, target, ref __state); }
        catch (Exception e) { Util.Warn("fire-pre", e); }
    }

    private static void FirePostfix(Shoot __instance, Recoil.Shot __state)
    {
        try { Recoil.AfterFire(__instance, __state); }
        catch (Exception e) { Util.Warn("fire-post", e); }
    }

    private static void ShooterPostfix(PlayerShootScript __instance)
    {
        try { Recoil.AfterShooter(__instance); }
        catch (Exception e) { Util.Warn("camera-tilt", e); }
    }

    private static void CameraPrefix(CameraPivot __instance)
    {
        try { Recoil.ApplyKick(__instance); }
        catch (Exception e) { Util.Warn("kick", e); }
        try { Pistol.Step(__instance); }
        catch (Exception e) { Util.Warn("pistol", e); }
    }

    private static void CameraPostfix(CameraPivot __instance)
    {
        try { Steady.AfterCamera(__instance); }
        catch (Exception e) { Util.Warn("steady-camera", e); }
        try { Crouch.Place(__instance); }
        catch (Exception e) { Util.Warn("crouch", e); }
        try { Pistol.Place(__instance); }
        catch (Exception e) { Util.Warn("pistol-place", e); }
    }

    private static void LeanKeyPostfix(Axisbind __instance, ref float __result)
    {
        try { __result = LeanToggle.Value(__instance, __result); }
        catch (Exception e) { Util.Warn("lean-toggle", e); }
    }

    private static void LatePostfix(CameraPivot __instance)
    {
        bool rolled = false;
        try { Pistol.Hold(); }
        catch (Exception e) { Util.Warn("pistol-hold", e); }
        try { rolled = Lean.Late(__instance); }
        catch (Exception e) { Util.Warn("lean-late", e); }
        try { Shake.Late(__instance, rolled); }
        catch (Exception e) { Util.Warn("shake", e); }
    }

    private static void ShakeOffPrefix()
    {
        try { Shake.Restore(); }
        catch (Exception e) { Util.Warn("shake-off", e); }
    }

    private static void IkPrefix(IKControl __instance)
    {
        try { Pistol.BeforeIk(__instance); }
        catch (Exception e) { Util.Warn("pistol-ik", e); }
        try { Lean.BeforeIk(__instance); }
        catch (Exception e) { Util.Warn("lean-ik", e); }
    }

    private static void IkPostfix(IKControl __instance)
    {
        try { Lean.AfterIk(__instance); }
        catch (Exception e) { Util.Warn("lean-ik-post", e); }
    }

    private static void MovePrefix(PlayerMovement __instance)
    {
        try { Steady.BeforeMove(__instance); }
        catch (Exception e) { Util.Warn("steady-move", e); }
        try { Lean.BeforeMove(__instance); }
        catch (Exception e) { Util.Warn("lean-pre", e); }
        try { Pistol.Restore(); }
        catch (Exception e) { Util.Warn("pistol-back", e); }
        try { Crouch.BeforeMove(__instance); }
        catch (Exception e) { Util.Warn("crouch-back", e); }
    }

    private static void MovePostfix(PlayerMovement __instance)
    {
        try { Steady.AfterMove(__instance); }
        catch (Exception e) { Util.Warn("steady-move-post", e); }
        try { Lean.AfterMove(__instance); }
        catch (Exception e) { Util.Warn("lean", e); }
    }

    private static void GunUpdatePrefix(Shoot __instance, out bool __state)
    {
        __state = false;
        try { __state = Recoil.KickPlaying(__instance); }
        catch (Exception e) { Util.Warn("gun-pre", e); }
    }

    private static void GunUpdatePostfix(Shoot __instance, bool __state)
    {
        try { Recoil.SoftenGunKick(__instance, __state); }
        catch (Exception e) { Util.Warn("gun-kick", e); }
    }
}
