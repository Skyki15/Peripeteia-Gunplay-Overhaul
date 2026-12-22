using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GunplayOverhaul;

/// <summary>
/// How the game does it (read from its code, 2026-12-04):
///  - Every shot adds to Shoot.recoilAmount (Random(0.5, 1) x RecoilGain x dampers, per pellet), which springs back
///    to MinRecoil at RecoilRecovery per second. That one number drives everything:
///  - hip fire: a random cone of tan(recoil + cone) around the crosshair point (left alone here);
///  - aimed fire (Shoot.ADS): no cone; the shot goes from the camera along the gun model's forward, and the model is
///    turned up by recoilAmount degrees and sideways by horRecoil (Shoot.gunUpdate), so shots land wherever the kick
///    and the random sideways drift point, not where the sights are;
///  - the camera: tilted up by recoilAmount (PlayerShootScript.cameraAngleModifier), springing back by itself; the
///    mouse look (CameraPivot.pitch) never moves, so pulling the mouse down does nothing against it. The next shot's
///    aim ray starts from the tilted camera, so in hip fire the tilt lifts the shots too.
/// What this changes in hip fire: the camera's tilt is taken out (CameraRecoil) and each shot shakes the view instead
/// (Shake.cs); the spread and the gun's jump stay the game's.
/// What this changes while aiming down sights:
///  - the gun is turned to the crosshair point for the moment of the shot (the game's own aimed-shot code then fires
///    exactly there), and turned back right after;
///  - each shot adds a kick to the mouse look itself (CameraPivot.pitch / yaw), landing over a few hundredths of a
///    second and staying there: the player pulls it back down;
///  - the game's own camera tilt is faded out, and the gun's jump in the hands is made smaller.
/// </summary>
internal static class Recoil
{
    /// <summary>What a shot's prefix noted, for its postfix.</summary>
    public struct Shot
    {
        public bool Active, Ads, Turned;
        public Transform T;
        public Quaternion Rot;
        public float Smoke;
        public int Ammo;
        public float Correction;
    }

    private const float TiltFade = 12f; // how fast a camera tilt that is already there fades out (per second)

    private static PlayerMovement _player;
    private static float _nextFind;
    private static float _pitch, _yaw;   // kick still to land on the mouse look (degrees, up / right)
    private static bool _tiltOwned;      // the camera tilt is ours, fading out
    private static Vector3 _tilt;
    private static bool _loggedAim, _loggedHip;
    private static readonly HashSet<string> LoggedGuns = new();

    /// <summary>Her movement script (shooting, camera pivot), found again at most once a second while missing.</summary>
    internal static PlayerMovement Player()
    {
        if (Util.Alive(_player)) return _player;
        _player = null;
        if (Time.unscaledTime < _nextFind) return null;
        _nextFind = Time.unscaledTime + 1f;
        foreach (var pm in Object.FindObjectsOfType<PlayerMovement>())
            if (Util.Alive(pm) && !pm.onMainMenu) { _player = pm; break; }
        _pitch = _yaw = 0f;
        _tiltOwned = false;
        return _player;
    }

    private static PlayerShootScript Shooter()
    {
        var pm = Player();
        if (pm is null) return null;
        var ps = pm.playerShoot;
        return Util.Alive(ps) ? ps : null;
    }

    /// <summary>The gun in her hands (the right hand's; Melee Overhaul's second pistol is another Shoot).</summary>
    private static bool IsHeld(Shoot shoot, out PlayerShootScript ps)
    {
        ps = Shooter();
        if (ps is null || !Util.Alive(shoot)) return false;
        var gun = ps.AttachedGun;
        return Util.Alive(gun) && gun.Pointer == shoot.Pointer;
    }

    /// <summary>The gun in her left hand (Melee Overhaul's, AkimboGun while it fires).</summary>
    private static bool IsLeft(Shoot shoot, PlayerShootScript ps)
    {
        if (ps is null || !Util.Alive(shoot)) return false;
        var gun = ps.AkimboGun;
        return Util.Alive(gun) && gun.Pointer == shoot.Pointer;
    }

    // ------------------------------------------------------------------ the shot

    /// <summary>
    /// Shoot.Fire prefix (the overload every shot goes through). For an aimed shot of her gun: the gun is turned so
    /// its forward runs from the camera to the crosshair point. The game's aimed-shot code fires from the camera along
    /// the gun's forward, so the bullet goes exactly where she aims. Turned back in the postfix.
    /// </summary>
    public static void BeforeFire(Shoot shoot, Vector3 target, ref Shot s)
    {
        if (!Plugin.Enabled.Value) return;
        bool held = IsHeld(shoot, out var ps);
        if (!held && !IsLeft(shoot, ps)) return;
        s.Ads = held && shoot.ADS;
        s.Active = true;
        s.Smoke = shoot.smoketimer;
        s.Ammo = shoot.CurrentAmmoCount;
        if (!s.Ads) return;

        var go = GameObjects.Instance;
        var eye = Util.Alive(go) ? go.mainCameraTransform : null;
        if (!Util.Alive(eye)) return;
        var dir = target - eye.position;
        if (dir.sqrMagnitude < 1e-6f) return;
        dir.Normalize();
        var t = shoot.transform;
        var fwd = t.forward;
        s.T = t;
        s.Rot = t.localRotation;
        s.Turned = true;
        s.Correction = Vector3.Angle(fwd, dir);
        t.rotation = Quaternion.FromToRotation(fwd, dir) * t.rotation;
    }

    /// <summary>Shoot.Fire postfix: the gun gets its own turn back, and a shot that went off adds its kick, or from the hip its shake.</summary>
    public static void AfterFire(Shoot shoot, Shot s)
    {
        if (!s.Active) return;
        if (s.Turned && Util.Alive(s.T)) s.T.localRotation = s.Rot;
        // The game's shot path always moves the smoke timer, and takes a round; a refused shot does neither.
        bool fired = shoot.smoketimer != s.Smoke || shoot.CurrentAmmoCount < s.Ammo;
        if (!fired) return;
        Pistol.Fired(shoot);
        if (s.Ads) AddKick(shoot, s.Correction);
        else Shake.Shot(shoot);
    }

    /// <summary>
    /// One shot's kick, from the gun's own recoil: the game adds Random(0.5, 1) x RecoilGain x dampers to its recoil
    /// on each pellet, and its strength implant halves the camera's share. Same inputs here, scaled by ClimbStrength.
    /// </summary>
    private static void AddKick(Shoot shoot, float correction)
    {
        float gain = Mathf.Abs(shoot.RecoilGain * shoot.recoilDampen * shoot.augDampen);
        int pellets = Math.Max(1, shoot.ShotNumber);
        var ps = Shooter();
        float aug = ps is not null && ps.strengthAug ? 0.5f : 1f;
        float full = Plugin.Climb.Value * gain * pellets * aug;
        bool pistol = Plugin.PistolKick.Value > 0f && Pistol.Is(shoot);
        if (pistol)
        {
            // Pistols jump in her hands instead (Pistol.cs); the view climbs only a little.
            full *= Pistol.ClimbPart;
            Pistol.Shot(gain * pellets * aug);
        }
        float up = Mathf.Min(full * UnityEngine.Random.Range(0.85f, 1f), Plugin.MaxKick.Value);
        float side = up * Plugin.Sideways.Value * UnityEngine.Random.Range(-1f, 1f);
        _pitch += up;
        _yaw += side;

        string name = GunName(shoot);
        if (LoggedGuns.Add(name))
            Plugin.L.LogInfo($"'{name}' aimed{(pistol ? " (pistol)" : "")}: kick {Mathf.Min(full, Plugin.MaxKick.Value):0.00} deg up a shot " +
                             $"(recoil {shoot.RecoilGain:0.##} x dampers {shoot.recoilDampen:0.##} x {shoot.augDampen:0.##}" +
                             $"{(pellets > 1 ? $" x {pellets} pellets" : "")}{(aug < 1f ? ", strength implant" : "")}), " +
                             $"sideways up to {Mathf.Min(full, Plugin.MaxKick.Value) * Plugin.Sideways.Value:0.00} deg; " +
                             $"the gun pointed {correction:0.0} deg off the crosshair at this shot.");
        if (!_loggedAim && ps is not null)
        {
            _loggedAim = true;
            Plugin.L.LogInfo($"Crosshair: camMod {ps.camMod:0.###}, aim point {ps.ScreenPosition.x:0}, {ps.ScreenPosition.y:0} " +
                             $"on a {Screen.width}x{Screen.height} screen (aimed shots go there).");
        }
    }

    private static string GunName(Shoot shoot)
    {
        try
        {
            var info = shoot.itemInfo;
            if (Util.Alive(info) && !string.IsNullOrEmpty(info.ItemName)) return info.ItemName;
        }
        catch { }
        return shoot.gameObject.name;
    }

    /// <summary>
    /// CameraPivot.Update prefix: the kick lands on the mouse look (pitch up is positive, as the game has it), before
    /// the game clamps it and turns the camera. It eases in over KickTime and then stays.
    /// </summary>
    public static void ApplyKick(CameraPivot cp)
    {
        if (_pitch == 0f && _yaw == 0f) return;
        var pm = Player();
        if (pm is null || !Util.Alive(pm.camPivot) || pm.camPivot.Pointer != cp.Pointer) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return; // paused
        float a = 1f - Mathf.Exp(-dt / Mathf.Max(0.005f, Plugin.KickTime.Value));
        float p = _pitch * a, y = _yaw * a;
        if (Mathf.Abs(_pitch - p) < 0.002f && Mathf.Abs(_yaw - y) < 0.002f) { p = _pitch; y = _yaw; }
        cp.pitch += p;
        cp.yaw += y;
        _pitch -= p;
        _yaw -= y;
    }

    // ------------------------------------------------------------------ the camera's own tilt

    /// <summary>
    /// PlayerShootScript.Update postfix: the game's recoil tilt of the camera (which springs back by itself) is taken
    /// out: while aiming down sights (the real kick is in the mouse look) and, unless CameraRecoil is on, in hip fire
    /// (no kick at all). In third person ads is never set, so every shot there counts as hip fire, aimed or not. The game works out the aim ray before it tilts the camera, so
    /// a tilt taken out here doesn't lift the next shot either. The game set the camera to tilt + its fixed angle this
    /// update; only the tilt part is swapped, and the tilt field is kept equal to what the camera shows, so the game's
    /// next update carries on from it (and takes over smoothly when aiming stops).
    /// </summary>
    public static void AfterShooter(PlayerShootScript ps)
    {
        var mine = Shooter();
        if (mine is null || mine.Pointer != ps.Pointer) return;
        // Hip fire also without a gun in the right hand: Melee Overhaul's left gun tilts the camera the same way.
        bool take = Plugin.Enabled.Value && (ps.ads ? Util.Alive(ps.AttachedGun) : !Plugin.HipCamera.Value);
        if (!take) { _tiltOwned = false; return; }
        var cam = ps.attachedCam;
        if (!Util.Alive(cam)) return;
        var game = ps.cameraAngleModifier;
        if (!_tiltOwned) { _tilt = game; _tiltOwned = true; }
        _tilt = Vector3.Lerp(_tilt, Vector3.zero, Mathf.Clamp01(Time.deltaTime * TiltFade));
        if (_tilt.sqrMagnitude < 1e-6f) _tilt = Vector3.zero;
        var off = _tilt - game;
        if (off.sqrMagnitude < 1e-10f) return; // nothing to take out
        var t = cam.transform;
        t.localEulerAngles = t.localEulerAngles + off;
        ps.cameraAngleModifier = _tilt;
        if (!ps.ads && !_loggedHip)
        {
            _loggedHip = true;
            Plugin.L.LogInfo($"Hip fire: the game's camera recoil is taken out (it began with {-game.x:0.00} deg up, now {-_tilt.x:0.00}).");
        }
    }

    // ------------------------------------------------------------------ the gun's jump in the hands

    /// <summary>Shoot.gunUpdate prefix: her gun's recoil is playing, so the game will set its pose this update.</summary>
    public static bool KickPlaying(Shoot shoot)
    {
        if (!Plugin.Enabled.Value || !IsHeld(shoot, out _)) return false;
        return shoot.recoilAmount > shoot.MinRecoil + shoot.recoilMod;
    }

    /// <summary>
    /// Shoot.gunUpdate postfix (first among the postfixes): when the game has just set the gun's recoil pose in its
    /// holder (back and up from rest, which is no offset and no turn), that pose is made smaller while aiming, faded in
    /// with the aim. Looks only: aimed shots go to the crosshair point whatever the gun shows.
    /// </summary>
    public static void SoftenGunKick(Shoot shoot, bool playingBefore)
    {
        if (!Plugin.Enabled.Value || !IsHeld(shoot, out var ps)) return;
        // Set this update: the recoil played when it began, or a shot during the update (a burst) started it.
        if (!playingBefore && !(shoot.recoilAmount > shoot.MinRecoil + shoot.recoilMod)) return;
        var cp = ps.cameraScript;
        float aim = Util.Alive(cp) ? Mathf.Clamp01(cp.aimPercent) : (shoot.ADS ? 1f : 0f);
        if (aim <= 0f) return;
        // A pistol's jump while aiming is ours (Pistol.cs).
        float f = Mathf.Lerp(1f, Plugin.PistolKick.Value > 0f && Pistol.Is(shoot) ? 0f : Plugin.GunKick.Value, aim);
        if (f > 0.999f) return;
        var t = shoot.transform;
        t.localPosition *= f;
        t.localRotation = Quaternion.SlerpUnclamped(Quaternion.identity, t.localRotation, f);
    }
}
