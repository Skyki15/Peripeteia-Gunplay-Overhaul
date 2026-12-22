using System;
using System.Collections.Generic;
using UnityEngine;

namespace GunplayOverhaul;

/// <summary>
/// Pistols while aiming down sights (0.8.0), after the user's STALKER Anomaly video of 2026-12-15 (about 20 shots of two
/// pistols, measured frame by frame). Before, the view climbed 2.4 degrees a shot, and the game's own jump carried the
/// gun up and sideways for half a second. In the video each shot does this, the same every time, and is over in a
/// quarter of a second:
///  - the gun jumps toward the eye (8% of its distance) within 2 frames (1/60 s) and is back after 8;
///  - the muzzle tips up 2 degrees, so the front sight stands over the rear one, then a little below level, then level;
///  - the sights drop by a hair, then rise by about 1.7% of the screen's height, and sink back;
///  - it rocks a little to the side and about its length;
///  - the view jolts by a quarter of a degree and comes back, and climbs only about that much for good.
/// The same curves here, on the gun's mount (WeaponLocation) after CameraPivot.Update has lined the sights up and before
/// her IK pass, so her hands go with the gun. The game's own jump is taken out meanwhile (Recoil.SoftenGunKick). Looks
/// only: aimed shots go to the crosshair point whatever the gun shows.
///
/// 0.8.1 (the user's video of 0.8.0 showed the gun still floating far up and sideways for a third of a second): that was
/// the gun's own animation of a shot. The game's "pistolshot" clip tips the whole pistol ("Receiver", with the sight
/// point in it) up by 9.5 degrees, turns it 3 to the side and rolls it, over 0.37 s; "revolverfire" does much the same
/// with each part of a revolver (left alone since 0.8.2). While aiming, everything right under the gun is held where it was before the shot
/// (Hold); parts further in (a hammer, the slide) keep moving. The Makarov's slide, the only one the clip moves, took
/// 0.27 s to go home, right in front of the eye: now 0.1 s, as in the video. The kick is sized by where the back of
/// the gun is, no longer by the sight point, which is the place for the eye.
///
/// 0.8.2: not for revolvers (the user's wish): they keep the view's full climb and the game's own jump and animation.
/// </summary>
internal static class Pistol
{
    /// <summary>The kept part of the view's climb, as a part of what other guns with that recoil get.</summary>
    public const float ClimbPart = 0.1f;
    private const float NormalRecoil = 15f; // the Makarov's and most pistols' RecoilGain: kicks by 1
    private const float Length = 0.3f;      // seconds

    // Time after the shot (s), value.
    private static readonly float[] Push =  // part of the gun's distance from the eye
        { 0f, 0f, 0.017f, 0.045f, 0.033f, 0.06f, 0.05f, 0.058f, 0.067f, 0.048f, 0.1f, 0.028f, 0.133f, 0.017f, 0.167f, 0.008f, 0.2f, 0f };
    private static readonly float[] Rise =  // degrees on a 55 degrees high screen, up
        { 0f, 0f, 0.017f, -0.1f, 0.033f, -0.1f, 0.05f, 0.35f, 0.067f, 0.75f, 0.1f, 0.92f, 0.133f, 0.88f, 0.167f, 0.65f, 0.2f, 0.4f, 0.25f, 0.1f, 0.3f, 0f };
    private static readonly float[] Tip =   // degrees, muzzle up
        { 0f, 0f, 0.017f, 0.8f, 0.033f, 1.8f, 0.05f, 2.2f, 0.067f, 2f, 0.083f, 1.1f, 0.1f, -0.6f, 0.117f, -1.2f, 0.15f, -1.1f, 0.2f, -0.4f, 0.25f, 0f };
    private static readonly float[] Side =  // degrees, to the right
        { 0f, 0f, 0.033f, 0.35f, 0.06f, 0.15f, 0.083f, -0.28f, 0.117f, -0.2f, 0.17f, 0f };
    private static readonly float[] Rock =  // degrees about its length, clockwise on the screen
        { 0f, 0f, 0.033f, 1f, 0.06f, 0.6f, 0.09f, -1.5f, 0.125f, -0.9f, 0.17f, 0f };
    private static readonly float[] Jolt =  // the view, 1 = JoltUp up and up to JoltSide sideways
        { 0f, 0f, 0.017f, 1f, 0.033f, 0.8f, 0.07f, 0f };
    private const float TipOnScreen = 0.3f; // degrees the front sight stands above the rear one on the screen, a degree of Tip
    private const float JoltUp = 0.25f, JoltSide = 0.35f;
    private const float SlideBack = 0.06f, SlideHome = 0.1f; // seconds: the slide starts home, is home

    private const int Channels = 5;
    private static readonly float[][] Curves = { Push, Rise, Tip, Side, Rock };
    private static readonly float[] Amp = new float[Channels], Left = new float[Channels], Now = new float[Channels];
    private static float _t = 10f;               // since the last shot
    private static float _up, _side, _wasUp, _wasSide; // the view's jolt: this shot's size, and what the mouse look holds of it

    private static readonly Dictionary<IntPtr, bool> Known = new();

    /// <summary>A pistol: held with the game's pistol or one-handed animations, and not a revolver.</summary>
    public static bool Is(Shoot shoot)
    {
        if (Known.TryGetValue(shoot.Pointer, out bool known)) return known;
        weaponforceanim anim = null;
        try { anim = shoot.snakeWeaponAnim; }
        catch { }
        if (!Util.Alive(anim)) anim = shoot.GetComponentInChildren<weaponforceanim>(true);
        bool pistol = shoot.oneHanded || Util.Alive(anim) && (anim.pistol || anim.oneHanded);
        if (pistol && IsRevolver(shoot)) pistol = false;
        if (Known.Count > 200) Known.Clear();
        Known[shoot.Pointer] = pistol;
        return pistol;
    }

    /// <summary>A gun with one of the game's revolver animation sets: Matever 6 and TOZ-36 ("revolver"), 4,2 Lin. Model 3 ("toprevolver").</summary>
    private static bool IsRevolver(Shoot shoot)
    {
        var anim = shoot.attachedAnimator;
        if (!Util.Alive(anim)) anim = shoot.GetComponentInChildren<Animator>(true);
        var set = Util.Alive(anim) ? anim.runtimeAnimatorController : null;
        return Util.Alive(set) && set.name.Contains("revolver", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>One aimed shot of a pistol.</summary>
    public static void Shot(float recoil)
    {
        float size = Plugin.PistolKick.Value * Mathf.Clamp(Mathf.Pow(recoil / NormalRecoil, 0.35f), 0.7f, 1.5f);
        // What is left of the last shot's kick eases out under the new one.
        for (int i = 0; i < Channels; i++)
        {
            Left[i] = Now[i];
            Amp[i] = size * UnityEngine.Random.Range(0.85f, 1.15f);
        }
        Amp[3] *= UnityEngine.Random.Range(0.4f, 1.2f);
        Amp[4] *= UnityEngine.Random.Range(0.4f, 1.2f);
        _up = size * JoltUp;
        _side = size * JoltSide * UnityEngine.Random.Range(-1f, 1f);
        _t = 0f;
    }

    private static float At(float[] c, float t)
    {
        int n = c.Length;
        if (t >= c[n - 2]) return c[n - 1];
        for (int i = 2; i < n; i += 2)
            if (t < c[i])
            {
                float a = c[i - 2], f = (t - a) / (c[i] - a);
                return c[i - 1] + (c[i + 1] - c[i - 1]) * (f * f * (3f - 2f * f));
            }
        return 0f;
    }

    /// <summary>CameraPivot.Update prefix: the kick moves on, and the view's jolt goes on the mouse look and off again.</summary>
    public static void Step(CameraPivot cp)
    {
        var pm = Recoil.Player();
        if (pm is null || !Util.Alive(pm.camPivot) || pm.camPivot.Pointer != cp.Pointer) return;
        var held = Util.Alive(pm.playerShoot) ? pm.playerShoot.AttachedGun : null;
        if (Util.Alive(held) && held.reloading) _reloadAt = Time.time;
        if (_t > Length && _wasUp == 0f && _wasSide == 0f) return;
        _t += Time.deltaTime;
        bool over = _t > Length;
        float left = Mathf.Clamp01(1f - _t / 0.05f);
        for (int i = 0; i < Channels; i++) Now[i] = over ? 0f : At(Curves[i], _t) * Amp[i] + Left[i] * left;
        float j = over ? 0f : At(Jolt, _t), up = j * _up, side = j * _side;
        cp.pitch += up - _wasUp;
        cp.yaw += side - _wasSide;
        _wasUp = up;
        _wasSide = side;
    }

    // ------------------------------------------------------------------ on the gun

    private static Transform _mount;
    private static Vector3 _posWas, _posSet;
    private static Quaternion _rotWas, _rotSet;
    private static bool _logged;

    /// <summary>CameraPivot.Update postfix, once the sights are lined up: the kick goes on the gun's mount.</summary>
    public static void Place(CameraPivot cp)
    {
        var pm = Recoil.Player();
        if (pm is null || !Util.Alive(pm.camPivot) || pm.camPivot.Pointer != cp.Pointer) return;
        Restore();
        _hold = null;
        if (!Plugin.Enabled.Value || Plugin.PistolKick.Value <= 0f || !cp.isInFirstPerson) return;
        float w = Mathf.Clamp01(cp.aimPercent);
        var ps = pm.playerShoot;
        var gun = Util.Alive(ps) ? ps.AttachedGun : null;
        if (w <= 0f || !Util.Alive(gun) || !Is(gun)) return;
        if (Rests.TryGetValue(gun.Pointer, out var rest) && rest.Have && !gun.reloading && Time.time - rest.ShotAt < ClipTime)
        {
            _hold = rest;
            _holdW = w;
        }
        if (_t > Length) return;

        var mount = pm.WeaponLocation;
        var cam = cp.AttachedCam;
        var sights = gun.AimPosition;
        var wrist = gun.RightGrab;
        var muzzle = gun.muzzle;
        if (!Util.Alive(mount) || !Util.Alive(cam) || !Util.Alive(sights) || !Util.Alive(wrist) || !Util.Alive(muzzle)) return;

        var eye = cam.transform;
        Vector3 fwd = eye.forward, up = eye.up, right = eye.right, from = eye.position, at = sights.position;
        // The rear sight: on the line of sight, a little ahead of her wrist. The sight point itself is where the eye goes.
        float far = Mathf.Clamp(Vector3.Dot(wrist.position - from, fwd) + 0.03f, 0.1f, 1f);
        at += fwd * (far - Vector3.Dot(at - from, fwd));
        float length = Mathf.Clamp(Vector3.Dot(muzzle.position - from, fwd) - far, 0.05f, 0.6f);
        // The same on the screen at any field of view: a degree of the 55 degrees in the video. Guns in her hands are
        // drawn with FovValue.
        float lens = Mathf.Tan(Mathf.Clamp(cp.FovValue, 10f, 120f) * 0.5f * Mathf.Deg2Rad) / 0.5206f;
        float degree = far * Mathf.Deg2Rad * lens;
        // A gun held close to the eye shows more of the same tip: as far as the front sight goes on the screen.
        float tip = Now[2] * Mathf.Clamp(TipOnScreen * lens * (far + length) / length, 0.3f, 1.2f);
        var move = fwd * (-far * Now[0] * w) + up * (degree * Now[1] * w) + right * (degree * Now[3] * w);
        var turn = Quaternion.AngleAxis(-tip * w, right) * Quaternion.AngleAxis(-Now[4] * w, fwd);

        _mount = mount;
        _posWas = mount.localPosition;
        _rotWas = mount.localRotation;
        var place = mount.position;
        mount.rotation = turn * mount.rotation;
        mount.position = at + turn * (place - at) + move;
        _posSet = mount.localPosition;
        _rotSet = mount.localRotation;

        if (_logged || _t < 0.03f || _t > 0.09f) return;
        _logged = true;
        Plugin.L.LogInfo($"Pistol kick: {_t * 1000f:0} ms after the shot the gun is {far * Now[0] * w * 100f:0.0} cm closer (its back is {far * 100f:0} cm from the eye, " +
                         $"the muzzle {length * 100f:0} cm further), muzzle {tip * w:0.0} deg up.");
    }

    // ------------------------------------------------------------------ the gun's own animation of a shot

    /// <summary>Where the parts right under a gun are at rest.</summary>
    private sealed class Rest
    {
        public float ShotAt = -100f;
        public bool Have;
        public Transform[] Parts;
        public Vector3[] Pos;
        public Quaternion[] Rot;
        public Transform Slide;
        public Vector3 SlidePos;
    }

    private const float ClipTime = 0.8f; // the shot's animation and its way back to idle are over by then
    private static readonly Dictionary<IntPtr, Rest> Rests = new();
    private static Rest _hold;
    private static float _holdW, _reloadAt = -100f;
    private static int _loggedHold;

    /// <summary>Every shot of the gun in her hand, right after it and before its animation starts: the gun as it is at rest.</summary>
    public static void Fired(Shoot shoot)
    {
        if (!Is(shoot)) return;
        float now = Time.time;
        if (!Rests.TryGetValue(shoot.Pointer, out var r))
        {
            if (Rests.Count > 50) Rests.Clear();
            Rests[shoot.Pointer] = r = new Rest();
        }
        bool still = now - r.ShotAt > ClipTime && now - _reloadAt > 1.2f;
        r.ShotAt = now;
        if (!still) return; // in the middle of an animation: what is known from before stays
        var root = shoot.transform;
        int n = root.childCount;
        r.Parts = new Transform[n];
        r.Pos = new Vector3[n];
        r.Rot = new Quaternion[n];
        for (int i = 0; i < n; i++)
        {
            var t = root.GetChild(i);
            // (The copies are where her hands go: the game's and the Weapon HUD Editor's, not the animation's.)
            r.Parts[i] = t.name.EndsWith("(Clone)", StringComparison.Ordinal) ? null : t;
            r.Pos[i] = t.localPosition;
            r.Rot[i] = t.localRotation;
        }
        var slide = root.Find("Receiver/Slide");
        r.Slide = Util.Alive(slide) ? slide : null;
        if (r.Slide is not null) r.SlidePos = slide.localPosition;
        r.Have = true;
    }

    /// <summary>After the animators (her IK pass, and again in CameraPivot.LateUpdate): the gun's body back at rest.</summary>
    public static void Hold()
    {
        var r = _hold;
        if (r is null) return;
        float since = Time.time - r.ShotAt, most = 0f;
        for (int i = 0; i < r.Parts.Length; i++)
        {
            var t = r.Parts[i];
            if (t is null || !Util.Alive(t)) continue;
            var rot = t.localRotation;
            if (_loggedHold < 2) most = Mathf.Max(most, Quaternion.Angle(rot, r.Rot[i]));
            t.localPosition = Vector3.Lerp(t.localPosition, r.Pos[i], _holdW);
            t.localRotation = Quaternion.Slerp(rot, r.Rot[i], _holdW);
        }
        if (r.Slide is not null && Util.Alive(r.Slide) && since > SlideBack)
        {
            float home = Mathf.Clamp01((since - SlideBack) / (SlideHome - SlideBack)) * _holdW;
            r.Slide.localPosition = Vector3.Lerp(r.Slide.localPosition, r.SlidePos, home);
        }
        if (most < 4f || _loggedHold >= 2) return;
        _loggedHold++;
        Plugin.L.LogInfo($"Pistol kick: {since * 1000f:0} ms after the shot the game's animation had the gun {most:0.0} deg off; held still.");
    }

    /// <summary>Her IK pass, before her hands are put on the gun.</summary>
    public static void BeforeIk(IKControl ik)
    {
        if (_hold is null) return;
        var pm = Recoil.Player();
        if (pm is not null && Util.Alive(pm.IK) && pm.IK.Pointer == ik.Pointer) Hold();
    }

    /// <summary>PlayerMovement.Update prefix, after the lean's own clean-up (it went on later): the mount as it was.</summary>
    public static void Restore()
    {
        var t = _mount;
        _mount = null;
        if (t is null || !Util.Alive(t)) return;
        var p = t.localPosition;
        var r = t.localRotation;
        if (p.x != _posSet.x || p.y != _posSet.y || p.z != _posSet.z) return;
        if (r.x != _rotSet.x || r.y != _rotSet.y || r.z != _rotSet.z || r.w != _rotSet.w) return;
        t.localPosition = _posWas;
        t.localRotation = _rotWas;
    }
}
