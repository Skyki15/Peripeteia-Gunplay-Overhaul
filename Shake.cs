using System;
using UnityEngine;

namespace GunplayOverhaul;

/// <summary>
/// The camera shake of hip fire (0.7.0, in place of the game's upward camera recoil): a light rattle (0.7.2, the user's
/// pick from the demo). Every shot throws the view to another small roll, up to about 0.6 degrees either way, reached
/// within 2 or 3 frames, with a little jitter up, down and sideways, and pulls it back by a percent or two; the gun
/// keeps its place on the screen. How much goes by the gun's rate of fire (Size). (0.7.0 and 0.7.1 copied the user's
/// STALKER Anomaly video: RollSide 1.2, RollJitter 1.15, jitter 0.42, PullBack 0.06, PullJitter 0.03, by recoil. They
/// didn't like how it looked.)
/// Each shot picks new targets, a spring per axis runs after them, and when no shot follows they go back
/// to 0. The roll goes through the lean's tilt (Lean.cs), so the gun and her arms roll with the view; the pull-back is a
/// wider field of view, with the gun and her arms drawn as before (they have a field of view of their own).
/// Only looks: the camera gets the game's values back before the game's next update, so shots go where they did.
/// </summary>
internal static class Shake
{
    private const float PullBack = 0.015f;                     // how much smaller the world gets while firing
    private const float PullJitter = 0.012f;
    private const float RollJitter = 0.6f;                     // degrees
    private const float PitchUp = 0.05f, PitchJitter = 0.3f, YawJitter = 0.3f;
    private const float NormalRate = 600f, RatePower = 0.6f;   // rounds a minute that shake it by 1 (most rifles); how much more faster guns do
    private const float LeastSize = 0.4f, MostSize = 2f;
    private const float HeatPerShot = 0.35f, HeatLoss = 7f;    // how fast the shake builds up (a shot) and go (a second)

    /// <summary>One axis: a damped spring running after its target.</summary>
    private struct Axis
    {
        public float X, V, To;

        public void Step(float w, float damp, float dt)
        {
            V += (w * w * (To - X) - 2f * damp * w * V) * dt;
            X += V * dt;
        }
    }

    private static Axis _roll, _pitch, _yaw, _pull;
    private static float _heat, _hold;   // how long she has been firing (0..1); time left until the shake lets go
    private static int _stepFrame = -1;
    private static readonly System.Collections.Generic.HashSet<int> Logged = new(); // rates of fire

    private static bool Moving =>
        _hold > 0f || Math.Abs(_roll.X) > 1e-3f || Math.Abs(_pitch.X) > 1e-3f || Math.Abs(_yaw.X) > 1e-3f || Math.Abs(_pull.X) > 1e-5f ||
        Math.Abs(_roll.V) > 1e-2f || Math.Abs(_pitch.V) > 1e-2f || Math.Abs(_yaw.V) > 1e-2f || Math.Abs(_pull.V) > 1e-4f;

    private static void Reset()
    {
        _roll = _pitch = _yaw = _pull = default;
        _heat = _hold = 0f;
    }

    /// <summary>One shot from the hip went off.</summary>
    public static void Shot(Shoot shoot)
    {
        if (Plugin.ShakeStrength.Value <= 0f) return;
        float size = Size(shoot, out float rate);
        _heat += (1f - _heat) * HeatPerShot;
        float part = size * (0.6f + 0.4f * _heat);
        _roll.To = part * RollJitter * Rnd();
        _pitch.To = part * (PitchUp + PitchJitter * Rnd());
        _yaw.To = part * YawJitter * Rnd();
        _pull.To = size * PullBack * _heat + part * PullJitter * Rnd();
        // Held until the next shot of a gun that fires on; a single shot lets go soon after.
        _hold = Mathf.Clamp(shoot.TimeToCycle * 1.3f, 0.07f, 0.16f);
        if (!Logged.Add((int)rate)) return;
        Plugin.L.LogInfo($"Hip fire shake: size {size:0.00} ({rate:0} rounds a minute).");
    }

    /// <summary>
    /// How much a gun shakes the view: by its rate of fire in the mode it is set to. 600 rounds a minute is 1; 300 is
    /// 0.66, 1200 is 1.5. The game's guns go from 40 to 2100.
    /// </summary>
    private static float Size(Shoot shoot, out float rate)
    {
        float cycle = shoot.TimeToCycle;
        rate = cycle > 0.001f ? 60f / cycle : shoot.RateofFire;
        return Mathf.Clamp(Mathf.Pow(Mathf.Max(rate, 1f) / NormalRate, RatePower), LeastSize, MostSize);
    }

    private static float Rnd() => UnityEngine.Random.Range(-1f, 1f);

    /// <summary>Once a frame, before anything is placed with it.</summary>
    private static void Step()
    {
        if (_stepFrame == Time.frameCount) return;
        _stepFrame = Time.frameCount;
        float dt = Time.deltaTime;
        if (dt <= 0f) return; // paused: it stands still
        if (!Moving)
        {
            Reset();
            return;
        }
        dt = Math.Min(dt, 0.1f);
        int n = Math.Max(1, (int)Math.Ceiling(dt / 0.004f));
        float h = dt / n;
        for (int i = 0; i < n; i++)
        {
            bool firing = _hold > 0f;
            _hold -= h;
            if (!firing)
            {
                _roll.To = _pitch.To = _yaw.To = _pull.To = 0f;
                _heat = Math.Max(0f, _heat - HeatLoss * h);
            }
            float fast = firing ? 55f : 24f;
            _roll.Step(firing ? 70f : 24f, firing ? 0.5f : 0.7f, h);
            _pitch.Step(fast, 0.8f, h);
            _yaw.Step(fast, 0.8f, h);
            _pull.Step(firing ? 38f : 20f, firing ? 0.9f : 0.6f, h);
        }
    }

    /// <summary>How much of it shows: the setting, and none when aiming down sights.</summary>
    private static float Weight(PlayerMovement pm)
    {
        if (!Lean.OwnView(pm)) return 0f;
        float w = Plugin.ShakeStrength.Value;
        var cp = pm.camPivot;
        return cp.isInFirstPerson ? w * (1f - Mathf.Clamp01(cp.aimPercent)) : w;
    }

    /// <summary>This frame's roll (degrees), for the lean's tilt: first person, so the gun and her arms roll along.</summary>
    public static float Roll(PlayerMovement pm)
    {
        Step();
        return _roll.X * Weight(pm);
    }

    // ------------------------------------------------------------------ on the camera

    private static Camera _cam;
    private static Transform _camT;
    private static bool _set;
    private static Quaternion _rotWas, _rotSet;
    private static float _fovWas, _fovSet;
    private static CameraPivot _drawPivot;
    private static bool _drawSet;
    private static double _calcWas, _calcSet;

    /// <summary>
    /// CameraPivot.LateUpdate postfix, right after the lean: the rest of the shake goes on the camera (the roll too,
    /// when the lean didn't take it: third person, or SteadyLean off).
    /// </summary>
    public static void Late(CameraPivot cp, bool rolled)
    {
        var pm = Recoil.Player();
        if (pm is null || !Util.Alive(pm.camPivot) || pm.camPivot.Pointer != cp.Pointer) return;
        Step();
        Restore();
        if (!Lean.OwnView(pm)) { Reset(); return; }
        float w = Weight(pm);
        if (w <= 0f || !Moving) return;
        var cam = cp.AttachedCam;
        if (!Util.Alive(cam)) return;
        var t = cam.transform;
        _cam = cam;
        _camT = t;
        _rotWas = t.localRotation;
        _fovWas = cam.fieldOfView;

        // Up is negative about the camera's own x; the roll is the same way round as the lean's.
        t.localRotation = _rotWas * Quaternion.Euler(-_pitch.X * w, _yaw.X * w, rolled ? 0f : _roll.X * w);
        float k = 1f - Mathf.Clamp(_pull.X * w, -0.15f, 0.3f);
        float half = Mathf.Tan(_fovWas * 0.5f * Mathf.Deg2Rad) / k;
        cam.fieldOfView = Mathf.Clamp(2f * Mathf.Atan(half) * Mathf.Rad2Deg, 1f, 150f);

        _rotSet = t.localRotation;
        _fovSet = cam.fieldOfView;
        _set = true;
        if (cp.isInFirstPerson && Math.Abs(_fovSet - _fovWas) > 1e-3f) Redraw(cp);
    }

    /// <summary>
    /// The gun and her arms are drawn with their own field of view, scaled for the camera's, which the game worked out
    /// before the view was widened: worked out again, so they keep their size (as Sliding does for its wider view).
    /// </summary>
    private static void Redraw(CameraPivot cp)
    {
        double was = cp.calculatedFPVFoV;
        float fov = cp.FovValue, scale = cp.obstacleDistance;
        cp.setMarieHandFov(fov);
        double calc = cp.calculatedFPVFoV;
        _drawPivot = cp;
        _calcWas = was;
        _calcSet = calc;
        _drawSet = true;
        var shoot = cp.shootScript;
        if (!Util.Alive(shoot)) return;
        InHand(shoot.AttachedGun, fov, scale, calc);
        InHand(shoot.AkimboGun, fov, scale, calc);
    }

    private static void InHand(Shoot gun, float fov, float scale, double calc)
    {
        if (!Util.Alive(gun)) return;
        var info = gun.itemInfo;
        if (Util.Alive(info)) info.setInHandFov(fov, scale, calc);
    }

    /// <summary>
    /// Before each of the game's updates that use the camera, ahead of other mods' own clean-up (Sliding's, the lean's:
    /// they went on before this): the camera as it was, where it still holds the shake.
    /// </summary>
    public static void Restore()
    {
        if (_set)
        {
            _set = false;
            if (Util.Alive(_cam) && Util.Alive(_camT))
            {
                var r = _camT.localRotation;
                if (r.x == _rotSet.x && r.y == _rotSet.y && r.z == _rotSet.z && r.w == _rotSet.w) _camT.localRotation = _rotWas;
                if (Math.Abs(_cam.fieldOfView - _fovSet) < 1e-3f) _cam.fieldOfView = _fovWas;
            }
        }
        if (!_drawSet) return;
        _drawSet = false;
        if (Util.Alive(_drawPivot) && _drawPivot.calculatedFPVFoV == _calcSet) _drawPivot.calculatedFPVFoV = _calcWas;
    }
}
