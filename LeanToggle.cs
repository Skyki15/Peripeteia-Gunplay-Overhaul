using System;
using UnityEngine;

namespace GunplayOverhaul;

/// <summary>
/// LeanToggle: the game leans only while Q or E is held. With this on, a press of Q or E leans and the lean stays
/// until the same key is pressed again (the other key leans the other way), as if the key were held.
/// The game reads the lean keys through Axisbind.getValue (read from its code, 2026-12-05): PlayerMovement.leanBind
/// for the lean itself and her movement values, CameraPivot.leanBind for the third-person shoulder side. For those two
/// binds this returns the kept key instead of the keys' state, worked out once a frame, so the game's own lean (its
/// speed, the wall check, the return) does the rest.
/// The kept lean is let go while she can't move or the camera isn't hers (drone, possession, photo mode, conversation,
/// cutscene), and while the fluid lean key (Left Alt) is held: a held lean key cancels the game's fluid lean.
/// </summary>
internal static class LeanToggle
{
    private static int _frame = -1;
    private static IntPtr _player;
    private static int _held;   // the key held at the last read: -1, 0 or 1 (the game's axis)
    private static int _kept;   // the lean kept: -1, 0 or 1
    private static float _out;  // what the lean binds read this frame

    /// <summary>Axisbind.getValue postfix: value is what the keys give; returns what the game should read.</summary>
    internal static float Value(Axisbind bind, float value)
    {
        if (!Plugin.LeanToggle.Value || !Plugin.Enabled.Value)
        {
            _kept = 0;
            return value;
        }
        var pm = Recoil.Player();
        if (pm is null) return value;
        var cp = pm.camPivot;
        var a = pm.leanBind;
        var b = Util.Alive(cp) ? cp.leanBind : null;
        if ((a is null || a.Pointer != bind.Pointer) && (b is null || b.Pointer != bind.Pointer)) return value;
        int frame = Time.frameCount;
        if (_frame == frame) return _out;
        _frame = frame;
        int dir = Dir(value);
        if (_player != pm.Pointer)
        {
            _player = pm.Pointer;
            _kept = 0;
            _held = dir;
        }
        bool free = pm.canMove && Util.Alive(cp) &&
                    !(cp.droneMode || cp.possessMode || cp.photoMode || cp.convo || cp.CinematicCamera);
        if (free)
        {
            var fluid = pm.fluidLeanBind;
            if (fluid is not null && fluid.down()) free = false;
        }
        if (!free) _kept = 0;
        else if (dir != 0 && dir != _held) _kept = _kept == dir ? 0 : dir; // a new press
        _held = dir;
        _out = free ? _kept : value;
        return _out;
    }

    private static int Dir(float v) => v > 0.5f ? 1 : v < -0.5f ? -1 : 0;
}
