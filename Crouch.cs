using System;
using UnityEngine;

namespace GunplayOverhaul;

/// <summary>
/// Crouching with a gun, not aiming, first person (1.1.0, after the user's STALKER Anomaly video of 2026-12-21): the gun
/// sinks on the screen and comes a little toward the middle, and rises again when she stands up. Measured in the video
/// (AK, front and rear sight): the gun is moved without being turned, about 6 cm down and 2.5 cm to the left; it starts at
/// once and eases out, half of the way after 0.12 s going down and 0.15 s going up.
/// The game does the opposite: crouched, CameraPivot.Update puts the camera 6 cm lower (camCrouchPosMod) and only the
/// aiming pose follows it, so the gun held at the hip stood 6 cm higher on the screen. That is taken out too.
/// It goes on the gun's mount (WeaponLocation) like the pistols' kick: after CameraPivot.Update has placed the gun and
/// before her IK pass, so her hands go with it, and off again before the game's next update.
/// </summary>
internal static class Crouch
{
    // Metres, at the 60 degrees field of view the game draws a gun with at the hip (the video has about 55).
    private const float Down = 0.065f, Left = 0.027f;
    private const float DownTime = 0.17f, UpTime = 0.23f; // seconds for 63% of what is left of the way

    private static float _low;            // 0 = up, 1 = all the way down
    private static IntPtr _player;
    private static int _moveFrame = -1;
    private static Transform _mount;
    private static Vector3 _was, _set;
    private static bool _logged;

    /// <summary>PlayerMovement.Update prefix, after the lean's and the pistols' own clean-up: the mount as it was.</summary>
    public static void BeforeMove(PlayerMovement pm)
    {
        var me = Recoil.Player();
        if (me is null || me.Pointer != pm.Pointer) return;
        _moveFrame = Time.frameCount;
        var t = _mount;
        _mount = null;
        if (t is null || !Util.Alive(t)) return;
        var p = t.localPosition;
        if (p.x == _set.x && p.y == _set.y && p.z == _set.z) t.localPosition = _was;
    }

    /// <summary>CameraPivot.Update postfix, before the pistols' kick.</summary>
    public static void Place(CameraPivot cp)
    {
        var pm = Recoil.Player();
        if (pm is null || !Util.Alive(pm.camPivot) || pm.camPivot.Pointer != cp.Pointer) return;
        if (_moveFrame != Time.frameCount) return; // her movement didn't run: last frame's is still on
        float to = Target(pm);
        if (_player != pm.Pointer)
        {
            _player = pm.Pointer;
            _low = to;
        }
        _low += (to - _low) * (1f - (float)Math.Exp(-Time.deltaTime / (to > _low ? DownTime : UpTime)));
        if (Math.Abs(to - _low) < 0.001f) _low = to;

        float size = Plugin.CrouchGun.Value;
        if (size <= 0f || !cp.isInFirstPerson || !Lean.OwnView(pm)) return;
        float hip = 1f - Mathf.Clamp01(cp.aimPercent);
        if (hip <= 0f) return;
        var ps = pm.playerShoot;
        if (!Util.Alive(ps) || !Util.Alive(ps.AttachedGun)) return;
        float drop = Mathf.Clamp(-cp.camCrouchPosMod.y, 0f, 0.2f); // how far the camera sank below the gun
        if (_low <= 0f && drop <= 0f) return;
        var mount = pm.WeaponLocation;
        var cam = cp.AttachedCam;
        if (!Util.Alive(mount) || !Util.Alive(cam)) return;

        var eye = cam.transform;
        float down = (drop * Mathf.Min(size, 1f) + Down * size * _low) * hip, left = Left * size * _low * hip;
        _mount = mount;
        _was = mount.localPosition;
        mount.position = mount.position - eye.up * down - eye.right * left;
        _set = mount.localPosition;

        if (_logged || _low < 0.99f || hip < 1f) return;
        _logged = true;
        Plugin.L.LogInfo($"Crouch: the gun is {down * 100f:0.0} cm lower ({drop * 100f:0.0} cm of it because the camera sank below it) " +
                         $"and {left * 100f:0.0} cm further left.");
    }

    /// <summary>How far down it should go: with her crouch key all the way at once; as low as she is with the fluid crouch (Left Alt).</summary>
    private static float Target(PlayerMovement pm)
    {
        if (pm.fluidCrouch) return Mathf.Clamp01(pm.crouchTimer);
        if (pm.isCrouched) return 1f;
        return pm.touchingCeiling ? Mathf.Clamp01(pm.crouchTimer) : 0f; // no room to stand up
    }
}
