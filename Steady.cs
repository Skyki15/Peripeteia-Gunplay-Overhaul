using System;
using UnityEngine;

namespace GunplayOverhaul;

/// <summary>
/// The gun trailing behind the view (read from the game's code, 2026-12-04):
///  - PlayerMovement.Update turns the gun's holder (PlayerMovement.WeaponSlotPivot, under her upper body; the gun's
///    slot hangs from it) toward the camera with Quaternion.Slerp(rot, camera rotation, deltaTime x 15 x k), where
///    rot is the holder's turn from the last frame and k = clamp(FovValue x 0.017 + 0.57, 0.9, 1.4) while aiming.
///  - Her body (the PlayerMovement's own transform) turns toward the camera's heading the same way.
///  So in a turn the gun lags about 1/18 of a second behind the view: at a normal turning speed that is 10 degrees or
///  more, and the sights swing far off the centre of the screen. The camera itself follows her at once.
/// What this changes, while aiming down sights only: both turns land on the camera's at once (weighted by SteadyAim and
/// the aim blend). The game doesn't fix which of her movement script and the camera updates first in a frame, so the
/// prefix lines the turns up with the camera as it is then, and if the camera turns later in the same frame, its
/// postfix adds that turn too. Both happen before the animation puts her hands on the gun.
/// </summary>
internal static class Steady
{
    private static readonly Quaternion Ident = new(0f, 0f, 0f, 1f);

    private static int _moveFrame = -1, _camFrame = -1;
    private static float _w;            // how firmly the holder was lined up this frame (0 = not at all)
    private static Quaternion _camUsed; // the camera's turn it was lined up with
    private static float _yawUsed;      // the camera's heading her body was lined up with
    private static bool _loggedOrder, _loggedLag;

    /// <summary>How firmly to line up (0..1): aiming a gun, in her normal state, faded in with the aim.</summary>
    private static float Weight(PlayerMovement pm, out Transform cam, out Transform holder)
    {
        cam = holder = null;
        if (!Plugin.Enabled.Value) return 0f;
        float s = Plugin.SteadyAim.Value;
        if (s <= 0f) return 0f;
        var cp = pm.camPivot;
        if (!Util.Alive(cp) || !cp.aiming) return 0f;
        if (cp.droneMode || cp.possessMode || cp.photoMode || cp.convo || cp.CinematicCamera || pm.LedgeGrab) return 0f;
        var ps = pm.playerShoot;
        if (!Util.Alive(ps) || !Util.Alive(ps.AttachedGun)) return 0f;
        cam = pm.cameraTransform;
        holder = pm.WeaponSlotPivot;
        if (!Util.Alive(cam) || !Util.Alive(holder)) return 0f;
        return s * Mathf.Clamp01(cp.aimPercent);
    }

    private static bool IsHer(PlayerMovement pm)
    {
        var me = Recoil.Player();
        return me is not null && me.Pointer == pm.Pointer;
    }

    /// <summary>
    /// PlayerMovement.Update prefix: the turns the game smooths from (her body's, and the holder's from last frame)
    /// are moved onto the camera's, so the game's own smoothing lands exactly there.
    /// </summary>
    public static void BeforeMove(PlayerMovement pm)
    {
        if (!IsHer(pm)) return;
        _w = 0f;
        float w = Weight(pm, out var cam, out var holder);
        if (w <= 0f) return;
        var camRot = cam.rotation;
        float yaw = cam.eulerAngles.y;
        var body = pm.transform;
        var rot = pm.rot;

        if (!_loggedOrder && _camFrame == Time.frameCount)
        {
            _loggedOrder = true;
            Plugin.L.LogInfo("Steady aim: the camera turns before her movement in a frame (the gun is lined up there).");
        }
        if (!_loggedLag)
        {
            float lag = Angle(rot, camRot);
            if (lag > 3f)
            {
                _loggedLag = true;
                var off = holder.position - body.position;
                Plugin.L.LogInfo($"Steady aim: the gun was {lag:0.0} deg behind the view in a turn; while aiming it now " +
                                 $"follows the camera ('{cam.name}') at once (holder '{holder.name}', " +
                                 $"{new Vector2(off.x, off.z).magnitude:0.00} m off her turning axis).");
            }
        }

        body.rotation = Quaternion.Slerp(body.rotation, Yaw(yaw), w);
        pm.rot = Quaternion.Slerp(rot, camRot, w);
        _w = w;
        _camUsed = camRot;
        _yawUsed = yaw;
    }

    /// <summary>PlayerMovement.Update postfix: notes that her movement (and the game's turning of the gun) ran.</summary>
    public static void AfterMove(PlayerMovement pm)
    {
        if (IsHer(pm)) _moveFrame = Time.frameCount;
    }

    /// <summary>
    /// CameraPivot.Update postfix: if her movement already ran this frame, the camera has turned since; that turn is
    /// added to the holder (and her heading to her body), so the gun stays lined up with the view.
    /// </summary>
    public static void AfterCamera(CameraPivot cp)
    {
        var pm = Recoil.Player();
        if (pm is null || !Util.Alive(pm.camPivot) || pm.camPivot.Pointer != cp.Pointer) return;
        int frame = Time.frameCount;
        _camFrame = frame;
        if (_w <= 0f || _moveFrame != frame) return;
        var cam = pm.cameraTransform;
        var holder = pm.WeaponSlotPivot;
        if (!Util.Alive(cam) || !Util.Alive(holder)) return;

        if (!_loggedOrder)
        {
            _loggedOrder = true;
            Plugin.L.LogInfo("Steady aim: her movement runs before the camera turns in a frame (the gun is lined up after it).");
        }

        var now = cam.rotation;
        var turn = Conj(_camUsed) * now; // the camera's turn since, in its own frame
        if (Math.Abs(turn.w) > 0.9999999f) return;
        var part = Quaternion.Slerp(Ident, turn, _w);
        var holderRot = holder.rotation * part; // worked out before her body turns (the holder turns with it)
        float yaw = cam.eulerAngles.y;
        float dyaw = Wrap(yaw - _yawUsed) * _w;
        if (Math.Abs(dyaw) > 1e-4f)
        {
            var body = pm.transform;
            body.rotation = Yaw(dyaw) * body.rotation;
        }
        holder.rotation = holderRot;
        pm.rot = pm.rot * part;
        _camUsed = now;
        _yawUsed = yaw;
    }

    // Plain maths, so nothing here depends on Unity methods this game build may have left out.

    private static Quaternion Yaw(float deg)
    {
        float h = deg * (MathF.PI / 360f);
        return new Quaternion(0f, MathF.Sin(h), 0f, MathF.Cos(h));
    }

    private static Quaternion Conj(Quaternion q) => new(-q.x, -q.y, -q.z, q.w);

    private static float Wrap(float deg)
    {
        deg %= 360f;
        if (deg > 180f) deg -= 360f;
        else if (deg < -180f) deg += 360f;
        return deg;
    }

    /// <summary>The angle between two turns, in degrees.</summary>
    private static float Angle(Quaternion a, Quaternion b)
    {
        float d = Math.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w);
        return d >= 1f ? 0f : 2f * MathF.Acos(d) * (180f / MathF.PI);
    }
}
