using System;
using System.Linq;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.threefingerdrag;

/// <summary>
/// Some touchpads multiply the horizontal movement of all the fingers by 8 for a few reports, which makes the cursor
/// jump (issues #68, #77 and #108). These movements are recognized as they are all exact multiples of 8, and suddenly
/// much larger than the previous one.
/// </summary>
public class HorizontalJumpFilter{
    private const int SCALE = 8;

    // How many times larger than the previous one a movement has to be. The previous one is already corrected, so that
    // this also works for the next reports of a jump.
    private const int MIN_RATIO = 4;

    private IntPtr _device;
    private int _lastMove; // 0 when unknown
    private bool _hasFineMoves; // Whether this touchpad can report movements that are not multiples of 8

    /// <summary>To be called when the fingers have been lifted.</summary>
    public void Reset(){
        _lastMove = 0;
    }

    /// <returns>The number by which the horizontal movements between these contacts have to be divided: 1 or 8</returns>
    public int GetScale(IntPtr device, TouchpadContact[] oldContacts, TouchpadContact[] newContacts){
        if(device != _device){
            _device = device;
            _lastMove = 0;
            _hasFineMoves = false;
        }

        var moves = newContacts.Join(oldContacts, c => c.ContactId, c => c.ContactId, (n, o) => Math.Abs(n.X - o.X))
            .Where(move => move != 0).ToArray();
        if(moves.Length < 2) return 1;

        int move = moves.Max();
        bool areMultiples = moves.All(m => m % SCALE == 0);
        if(!areMultiples) _hasFineMoves = true;

        if(areMultiples && _hasFineMoves && _lastMove != 0 && move > _lastMove * MIN_RATIO){
            Logger.Debug($"Horizontal move divided by {SCALE}: {move} after {_lastMove}");
            _lastMove = move / SCALE;
            return SCALE;
        }

        _lastMove = move;
        return 1;
    }
}
