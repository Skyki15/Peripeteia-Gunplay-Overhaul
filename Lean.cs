using System;
using UnityEngine;

namespace GunplayOverhaul;

/// <summary>
/// Leaning (Q/E), whatever she holds (a gun, hip fire or aimed, a melee weapon or nothing), like in STALKER: in first person the view tilts and
/// slides, and the gun and her arms keep their place on the screen; in third person she leans at the waist by the
/// same tilt (LeanThirdPerson) instead of the game's ~60 degrees.
/// The game's lean (read from its code, 2026-12-04), PlayerMovement.Update:
///  - leanAmount runs to +-0.5 (less next to a wall); negative is to the right;
///  - her upper body's pivot (upperPivot, which carries the gun's holder) is moved sideways by lean x 0.8 m, with the
///    lean from the start of the frame. The camera follows the holder, so the view slides;
///  - her spine is rolled in the animation's IK pass (IKControl.LeanTwist = lean / 0.4 x 50 degrees, over the spine);
///  - the gun's mount (WeaponLocation) is rolled by lean x 90 degrees and shifted a little. CameraPivot.Update turns
///    it about its sights to line them up, so the gun swung across the screen; with the gun kept upright (0.3.0) her
///    rolled shoulders pulled her arms in from the side.
/// What this does, weighted by SteadyLean (eased in and out when she draws or puts away a gun):
///  1. after her movement script: the mount's roll and shift are taken out (the sights line up as without a lean), and
///     so is her spine's roll; her upper body's slide follows the lean eased in (LeanSmoothing, 0.5.2), since the
///     game's lean starts and stops sharply (leaning back is already soft and stays the game's);
///  2. in her IK pass her upper body's pivot is put back by the slide for a moment, so her hands are placed on the gun
///     where it would be without a lean, by her upright body: the pose of aiming without a lean;
///  3. after everything is placed (CameraPivot.LateUpdate): her upper body from the chest up (shoulders, arms, head)
///     is moved by that slide, then it, the gun and the camera are turned together about the camera's view axis by the
///     tilt (LeanTilt at a full lean standing, LeanTiltCrouched crouched, blended by the game's crouchTimer). Her
///     hips and legs stay where the animation put them (0.5.1; before, her whole
///     body moved, so her legs came out from cover too); the bones of her waist between take a share each.
/// The game writes the camera's and the mount's turns again every update; for safety they get the game's values back
/// before its next update when they still hold ours (her body too, when the animation didn't pose it again).
/// </summary>
internal static class Lean
{
    private const float SlidePerLean = 0.8f; // the game moves her upper body by lean x this (m)
    private const float FullLean = 0.5f;
    private const float FadeRate = 4f;       // how fast it eases in and out (per second)

    private struct Saved
    {
        public Transform T;
        public Vector3 Pos, SetPos;
        public Quaternion Rot, SetRot;
    }

    private static readonly Quaternion Ident = new(0f, 0f, 0f, 1f);

    /// <summary>The IK and LateUpdate hooks are in, so her body can lean with the view.</summary>
    internal static bool BodyHooked;

    private static float _w;           // this frame's weight (0..1)
    private static float _fade;        // the eased weight, kept between frames
    private static IntPtr _player;     // whose _fade it is
    private static float _raw;         // the game's lean at the start of this frame (its slide uses that one)
    private static float _smooth;      // that lean eased in (LeanSmoothing)
    private static float _lean;        // the lean her upper body is slid by this frame (eased in, weighted)
    private static float _spine;       // her spine's roll as the game set it (degrees)
    private static int _frame = -1;    // the frame _w is for
    private static bool _body;         // her body leans with the view this frame
    private static IntPtr _ik;         // her IKControl
    private static Transform _upper;   // her upper body's pivot

    private static bool _inIk;
    private static Vector3 _upperLocal, _slide;
    private static int _slideFrame = -1, _lateFrame = -1;

    private static Saved _mount, _cam, _hips, _spineBone, _upperSaved;
    private static bool _tp;           // third person this frame
    private static bool _tookShake;    // hip fire's shake rolled with the lean this frame
    private static float _crouch;      // how far she is crouched: 0 standing .. 1 crouched (the game's crouchTimer)

    private static IntPtr _anim;
    private static Transform _hipsT, _spineT, _rHand, _lHand;

    // First person: the bones from her hips (not included) up to the one that carries her arms, lowest first.
    private const int MaxChain = 8;
    private static readonly Transform[] Chain = new Transform[MaxChain];
    private static readonly Saved[] ChainSaved = new Saved[MaxChain];
    private static readonly Vector3[] ChainPos = new Vector3[MaxChain];
    private static readonly Quaternion[] ChainRot = new Quaternion[MaxChain];
    private static readonly float[] ChainUp = new float[MaxChain];
    private static int _chainN;
    private static float _chestMove;   // how far her chest moved (for the report)

    private static readonly bool[] Logged = new bool[3], HaveBase = new bool[3];
    private static readonly Vector3[] BaseR = new Vector3[3], BaseL = new Vector3[3];
    private static readonly string[] ModeName = { "hip fire", "aiming", "third person" };
    private static bool _loggedMissed;
    private static int _missed;

    /// <summary>
    /// How much of this to do (0..1): SteadyLean (AfterMove eases toward it, e.g. when it's changed). cut: stop
    /// at once (the mod off, or a view that isn't hers).
    /// </summary>
    private static float Target(PlayerMovement pm, out bool cut)
    {
        cut = !OwnView(pm);
        return cut ? 0f : Mathf.Clamp01(Plugin.SteadyLean.Value);
    }

    /// <summary>The mod is on and the camera is hers (not a drone's, a talk's, photo mode's...).</summary>
    internal static bool OwnView(PlayerMovement pm)
    {
        if (!Plugin.Enabled.Value) return false;
        var cp = pm.camPivot;
        if (!Util.Alive(cp)) return false;
        return !(cp.droneMode || cp.possessMode || cp.photoMode || cp.convo || cp.CinematicCamera);
    }

    /// <summary>
    /// PlayerMovement.Update prefix: notes the game's lean (this frame's slide uses it). The camera, the gun's mount and
    /// her upper body's pivot get the game's values back if they still hold last frame's tilt or eased slide.
    /// </summary>
    public static void BeforeMove(PlayerMovement pm)
    {
        var me = Recoil.Player();
        if (me is null || me.Pointer != pm.Pointer) return;
        Restore(ref _mount);
        Restore(ref _cam);
        Restore(ref _upperSaved);
        _raw = pm.leanAmount;
    }

    /// <summary>
    /// PlayerMovement.Update postfix: her movement script has just slid her upper body and rolled the gun's mount and
    /// her spine.
    /// </summary>
    public static void AfterMove(PlayerMovement pm)
    {
        var me = Recoil.Player();
        if (me is null || me.Pointer != pm.Pointer) return;
        if (_player != pm.Pointer)
        {
            _player = pm.Pointer;
            _fade = 0f;
            _smooth = _raw;
        }
        _w = 0f;
        _body = false;
        float target = Target(pm, out bool cut);
        if (cut) _fade = 0f;
        else
        {
            float step = Time.deltaTime * FadeRate;
            _fade = Math.Abs(target - _fade) <= step ? target : _fade + Math.Sign(target - _fade) * step;
        }
        float w = _fade;
        float raw = _raw;
        _lean = raw + w * (Smooth(raw) - raw);
        if (w <= 0f) return;
        var upper = pm.upperPivot;
        if (Util.Alive(upper) && _lean != raw)
        {
            // The game slid her upper body (with the gun's holder and the camera) by its own lean: by the eased one.
            Remember(ref _upperSaved, upper);
            var lp = upper.localPosition;
            upper.localPosition = new Vector3(lp.x + SlidePerLean * (raw - _lean), lp.y, lp.z);
            Seal(ref _upperSaved);
        }
        var mount = pm.WeaponLocation;
        if (!Util.Alive(mount)) return;
        if (w >= 0.999f)
        {
            mount.localRotation = Ident;
            mount.localPosition = Vector3.zero;
        }
        else
        {
            mount.localRotation = Quaternion.Slerp(mount.localRotation, Ident, w);
            mount.localPosition = mount.localPosition * (1f - w);
        }
        var ik = pm.IK;
        if (BodyHooked && Util.Alive(ik) && Util.Alive(upper))
        {
            _spine = ik.LeanTwist;
            ik.LeanTwist = _spine * (1f - w);
            _ik = ik.Pointer;
            _upper = upper;
            _body = true;
        }
        _tp = !pm.camPivot.isInFirstPerson;
        _crouch = Mathf.Clamp01(pm.crouchTimer);
        _w = w;
        _frame = Time.frameCount;
    }

    /// <summary>
    /// The game's lean eased in (LeanSmoothing). The game moves into a lean at one speed (3 a second, to 0.5) that starts
    /// and stops at once, and back out softly (a tenth of the way every 1/30 s): this follows it with a delay that
    /// eases the start and the end while she leans out, and never goes further out than it (the game keeps the camera
    /// out of walls with it), so leaning back stays the game's.
    /// </summary>
    private static float Smooth(float raw)
    {
        float tau = Plugin.LeanSmoothing.Value;
        float s = _smooth;
        if (tau > 0.001f) s += (raw - s) * (1f - (float)Math.Exp(-Time.deltaTime / tau));
        else s = raw;
        s = raw >= 0f ? Mathf.Clamp(s, 0f, raw) : Mathf.Clamp(s, raw, 0f);
        _smooth = s;
        return s;
    }

    /// <summary>
    /// IKControl.OnAnimatorIK prefix (every body's IK pass; only hers is changed): her upper body's pivot, and with it
    /// the gun and its grips, is put back by the lean's slide while the game places her hands.
    /// </summary>
    public static void BeforeIk(IKControl ik)
    {
        if (!_body || _inIk || ik.Pointer != _ik || _frame != Time.frameCount) return;
        var up = _upper;
        if (!Util.Alive(up)) return;
        var before = up.position;
        _upperLocal = up.localPosition;
        _inIk = true;
        up.localPosition = new Vector3(_upperLocal.x + _w * SlidePerLean * _lean, _upperLocal.y, _upperLocal.z);
        _slide = before - up.position;
        _slideFrame = Time.frameCount;
    }

    /// <summary>IKControl.OnAnimatorIK postfix: the pivot back where the game put it.</summary>
    public static void AfterIk(IKControl ik)
    {
        if (_inIk && ik.Pointer == _ik) PutBack();
    }

    private static void PutBack()
    {
        _inIk = false;
        if (Util.Alive(_upper)) _upper.localPosition = _upperLocal;
    }

    /// <summary>
    /// CameraPivot.LateUpdate postfix (after Dodge's and Sliding's poses, before other mods' hand work): her body takes
    /// the slide her IK pass left out, then her body, the gun and the camera tilt together about the view axis. In
    /// first person hip fire's shake rolls them the same way (Shake.cs); true if it did.
    /// </summary>
    public static bool Late(CameraPivot cp)
    {
        if (_lateFrame == Time.frameCount) return _tookShake;
        _tookShake = false;
        var pm = Recoil.Player();
        if (pm is null || !Util.Alive(pm.camPivot) || pm.camPivot.Pointer != cp.Pointer) return false;
        _lateFrame = Time.frameCount;
        if (_inIk) PutBack(); // her IK pass didn't finish
        // The animation didn't pose her again: back to how her IK pass left her.
        bool stale = Restore(ref _hips);
        stale |= Restore(ref _spineBone);
        for (int i = 0; i < MaxChain; i++) stale |= Restore(ref ChainSaved[i]);
        if (!_body || _w <= 0f || _frame != Time.frameCount)
        {
            Restore(ref _mount);
            Restore(ref _cam);
            return false;
        }
        var ik = pm.IK;
        var anim = Util.Alive(ik) ? ik.animator : null;
        if (!Bones(anim)) return false;
        var cam = cp.AttachedCam;
        if (!Util.Alive(cam)) return false;
        var camT = cam.transform;

        // The slide her IK pass left out: this frame's, or last frame's when her pose is still last frame's.
        bool fresh = _slideFrame == Time.frameCount;
        var slide = fresh || stale ? _slide : Vector3.zero;
        if (!fresh && !stale) Missed();
        float stand = Plugin.LeanTilt.Value;
        float tilt = stand + (Plugin.LeanTiltCrouched.Value - stand) * _crouch;
        float roll = _w * tilt * Mathf.Clamp(_lean / FullLean, -1f, 1f);
        bool turn = Math.Abs(roll) > 0.001f;
        if (_tp)
        {
            LeanThirdPerson(pm, roll, turn, slide);
            return false;
        }
        float leaned = roll;
        roll += Shake.Roll(pm);
        turn = Math.Abs(roll) > 0.001f;
        _tookShake = true;
        var p = camT.position;
        var axis = camT.forward;
        var q = turn ? Quaternion.AngleAxis(roll, axis) : Ident;
        if (turn || slide.sqrMagnitude > 1e-8f)
        {
            if (!LeanUpperBody(p, axis, roll, slide))
            {
                // Her chest wasn't found: her whole body moves (as before 0.5.1).
                Remember(ref _hips, _hipsT);
                _hipsT.position = p + q * (_hipsT.position + slide - p);
                if (turn) _hipsT.rotation = q * _hipsT.rotation;
                Seal(ref _hips);
            }
        }
        if (turn)
        {
            var mount = pm.WeaponLocation;
            if (Util.Alive(mount))
            {
                Remember(ref _mount, mount);
                mount.position = p + q * (mount.position - p);
                mount.rotation = q * mount.rotation;
                Seal(ref _mount);
            }
            Remember(ref _cam, camT);
            camT.rotation = q * camT.rotation;
            Seal(ref _cam);
        }
        Report(pm, leaned, slide);
        return true;
    }

    /// <summary>
    /// Third person: the camera keeps the game's sideways peek, and she leans by the same tilt as the first-person view:
    /// her upper body turns about her waist (the spine bone, her legs stay), and the gun goes with her hands (back by
    /// the slide her IK pass left out, then turned the same way).
    /// </summary>
    private static void LeanThirdPerson(PlayerMovement pm, float roll, bool turn, Vector3 slide)
    {
        var spine = Util.Alive(_spineT) ? _spineT : _hipsT;
        var pivot = spine.position;
        var body = pm.transform;
        var q = turn ? Quaternion.AngleAxis(roll, body.forward) : Ident;
        if (turn)
        {
            Remember(ref _spineBone, spine);
            spine.rotation = q * spine.rotation;
            Seal(ref _spineBone);
        }
        var mount = pm.WeaponLocation;
        if (Util.Alive(mount) && (turn || slide.sqrMagnitude > 1e-8f))
        {
            Remember(ref _mount, mount);
            mount.position = pivot + q * (mount.position - slide - pivot);
            mount.rotation = q * mount.rotation;
            Seal(ref _mount);
        }
        Report(pm, roll, slide);
    }

    /// <summary>
    /// First person: her hips and legs stay where the animation put them. Her upper body from the bone that carries
    /// her arms up (chest, shoulders, arms, head) takes the slide and the tilt in full, so her arms keep their place on
    /// the gun and on the screen; the bones of her waist between take a share each, by how far up they are. False if
    /// her chest wasn't found.
    /// </summary>
    private static bool LeanUpperBody(Vector3 p, Vector3 axis, float roll, Vector3 slide)
    {
        int n = _chainN;
        if (n == 0) return false;
        var prev = _hipsT.position;
        float total = 0f;
        for (int i = 0; i < n; i++)
        {
            var t = Chain[i];
            if (!Util.Alive(t)) return false;
            ChainPos[i] = t.position;
            ChainRot[i] = t.rotation;
            total += (ChainPos[i] - prev).magnitude;
            ChainUp[i] = total;
            prev = ChainPos[i];
        }
        var q = Quaternion.AngleAxis(roll, axis);
        for (int i = 0; i < n; i++)
        {
            float f = i == n - 1 || total < 1e-4f ? 1f : ChainUp[i] / total;
            var t = Chain[i];
            var from = ChainPos[i];
            var to = p + q * (from + slide - p);
            Remember(ref ChainSaved[i], t);
            t.position = from + (to - from) * f;
            t.rotation = Quaternion.AngleAxis(roll * f, axis) * ChainRot[i];
            Seal(ref ChainSaved[i]);
        }
        _chestMove = (Chain[n - 1].position - ChainPos[n - 1]).magnitude;
        return true;
    }

    private static bool Bones(Animator anim)
    {
        if (!Util.Alive(anim)) return false;
        if (_anim == anim.Pointer && Util.Alive(_hipsT)) return true;
        _anim = IntPtr.Zero;
        _chainN = 0;
        if (!anim.isHuman) return false;
        _hipsT = anim.GetBoneTransform(HumanBodyBones.Hips);
        _spineT = anim.GetBoneTransform(HumanBodyBones.Spine);
        _rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        _lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        if (!Util.Alive(_hipsT)) return false;
        FindChain(anim);
        _anim = anim.Pointer;
        return true;
    }

    /// <summary>
    /// The bones from her hips up to the highest of upper chest, chest or spine that still carries both her arms (the
    /// one whose move takes her arms, shoulders and head along), lowest first.
    /// </summary>
    private static void FindChain(Animator anim)
    {
        var la = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        var ra = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        if (!Util.Alive(la) || !Util.Alive(ra)) return;
        foreach (var bone in new[] { HumanBodyBones.UpperChest, HumanBodyBones.Chest, HumanBodyBones.Spine })
        {
            var top = anim.GetBoneTransform(bone);
            if (!Util.Alive(top) || !Under(la, top) || !Under(ra, top)) continue;
            var up = new Transform[MaxChain];
            int n = 0;
            for (var t = top; Util.Alive(t); t = t.parent)
            {
                if (t.Pointer == _hipsT.Pointer)
                {
                    for (int i = 0; i < n; i++) Chain[i] = up[n - 1 - i];
                    _chainN = n;
                    return;
                }
                if (n == MaxChain) break;
                up[n++] = t;
            }
        }
        Plugin.L.LogWarning("Lean: her chest bones weren't found, so in first person her whole body moves with the view.");
    }

    /// <summary>True if t is below root in the hierarchy.</summary>
    private static bool Under(Transform t, Transform root)
    {
        int guard = 0;
        for (var a = t.parent; Util.Alive(a) && guard++ < 64; a = a.parent)
            if (a.Pointer == root.Pointer) return true;
        return false;
    }

    private static void Remember(ref Saved s, Transform t)
    {
        s.T = t;
        s.Pos = t.localPosition;
        s.Rot = t.localRotation;
    }

    private static void Seal(ref Saved s)
    {
        s.SetPos = s.T.localPosition;
        s.SetRot = s.T.localRotation;
    }

    /// <summary>Puts back how the transform was before our change if it still holds exactly that change; true if so.</summary>
    private static bool Restore(ref Saved s)
    {
        var t = s.T;
        s.T = null;
        if (t is null || !Util.Alive(t)) return false;
        var lp = t.localPosition;
        var lr = t.localRotation;
        if (lp.x != s.SetPos.x || lp.y != s.SetPos.y || lp.z != s.SetPos.z) return false;
        if (lr.x != s.SetRot.x || lr.y != s.SetRot.y || lr.z != s.SetRot.z || lr.w != s.SetRot.w) return false;
        t.localPosition = s.Pos;
        t.localRotation = s.Rot;
        return true;
    }

    private static void Missed()
    {
        if (_loggedMissed || ++_missed < 30) return;
        _loggedMissed = true;
        Plugin.L.LogWarning("Lean: her IK pass didn't run while she leaned (30 frames), so her hands may come off the gun.");
    }

    /// <summary>
    /// Logs once in hip fire and once aiming, at a full lean: the tilt and the slide, and how far her hands moved on
    /// the gun compared to holding it the same way without a lean (a check that her arms stay in place).
    /// </summary>
    private static void Report(PlayerMovement pm, float roll, Vector3 slide)
    {
        if (_w < 0.99f || _rHand is null || _lHand is null) return;
        int mode = 2;
        if (!_tp)
        {
            float aim = Mathf.Clamp01(pm.camPivot.aimPercent);
            if (aim > 0.01f && aim < 0.99f) return; // halfway between
            mode = aim >= 0.99f ? 1 : 0;
        }
        if (Logged[mode]) return;
        var ps = pm.playerShoot;
        var gun = Util.Alive(ps) ? ps.AttachedGun : null;
        if (!Util.Alive(gun) || !Util.Alive(_rHand) || !Util.Alive(_lHand)) return;
        var g = gun.transform;
        var inv = Quaternion.Inverse(g.rotation);
        var r = inv * (_rHand.position - g.position);
        var l = inv * (_lHand.position - g.position);
        float lean = Math.Abs(_lean) / FullLean;
        if (lean < 0.02f)
        {
            BaseR[mode] = r;
            BaseL[mode] = l;
            HaveBase[mode] = true;
            return;
        }
        if (lean < 0.9f || !HaveBase[mode]) return;
        Logged[mode] = true;
        string how = _tp
            ? $"she leans {Math.Abs(roll):0.0} deg at the waist (the camera keeps its {slide.magnitude:0.00} m peek)"
            : _chainN > 0
                ? $"the view tilts {Math.Abs(roll):0.0} deg and her upper body slides {slide.magnitude:0.00} m with it " +
                  $"(her chest moved {_chestMove:0.00} m over {_chainN} bones, her hips and legs stay)"
                : $"the view tilts {Math.Abs(roll):0.0} deg and her whole body slides {slide.magnitude:0.00} m with it";
        Plugin.L.LogInfo($"Lean ({ModeName[mode]}): at a full lean {how} (her spine's own {Math.Abs(_spine):0} deg roll " +
                         $"taken out). Her hands are {(r - BaseR[mode]).magnitude * 100f:0.0} cm (right) and " +
                         $"{(l - BaseL[mode]).magnitude * 100f:0.0} cm (left) from where they hold the gun without a lean.");
    }
}
