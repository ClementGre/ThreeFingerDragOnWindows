using System.Collections.Generic;
using System.Linq;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.threefingerdrag;

/// <summary>
/// Chooses the finger movement that moves the cursor, without the ones that come from wrong positions. Touchpads can
/// merge two close fingers into a point between them for a few reports (issue #39), or report fingers late then move
/// them at once to their real position.
/// </summary>
public class JumpFilter{
    // Parts of the touchpad width (about 2.5 mm and 4 mm on a large touchpad): smaller moves are never filtered
    private const float MIN_SUDDEN_MOVE = 0.015f;
    private const float MIN_LONE_MOVE = 0.025f;

    // How many times larger than the previous move a move has to be
    private const int SUDDEN_RATIO = 4;
    private const int LONE_RATIO = 3;

    private float _lastDist; // 0 when unknown
    private (Point move, int duration)? _held;

    /// <summary>To be called when the fingers have been lifted.</summary>
    public void Reset(){
        _lastDist = 0;
        _held = null;
    }

    /// <summary>To be called when the movement since the last contacts is unknown.</summary>
    public void Skip(){
        _held = null;
    }

    /// <param name="moves">Move of each finger, and whether this finger can move the cursor</param>
    /// <param name="width">Width of the touchpad, null if unknown</param>
    /// <param name="elapsed">Duration of these moves in ms</param>
    /// <returns>
    /// move: the longest move that is not a jump
    /// duration: the duration of this move in ms, which includes the previous report if its move was held
    /// dist: the longest distance including the jumps, as they still tell that the fingers are moving
    /// </returns>
    public (Point move, int duration, float dist) GetLongestMove(List<(Point move, bool isTrusted)> moves, float? width, int elapsed){
        var longest = Point.Empty;
        float longestDist = 0;
        float longestJump = 0;

        for(int i = 0; i < moves.Count; i++){
            if(!moves[i].isTrusted) continue;
            float dist = moves[i].move.Length();

            if(dist > width * MIN_LONE_MOVE && dist > _lastDist * LONE_RATIO && !IsShared(moves, i)){
                Logger.Debug($"Jump of a single finger ignored: ({moves[i].move.x}, {moves[i].move.y})");
                if(dist > longestJump) longestJump = dist;
            } else if(dist > longestDist){
                longestDist = dist;
                longest = moves[i].move;
            }
        }

        var (move, duration) = HoldSuddenMove(longest, longestDist, width, elapsed);
        return (move, duration, longestDist > longestJump ? longestDist : longestJump);
    }

    /// <summary>Whether another finger makes about the same move.</summary>
    private static bool IsShared(List<(Point move, bool isTrusted)> moves, int index){
        var move = moves[index].move;
        return moves.Where((other, i) => i != index && other.move.DistTo(move) < move.Length() / 2).Any();
    }

    /// <summary>
    /// A move that is suddenly much larger is held until the next report: it is applied then if the fingers keep
    /// moving fast, or dropped if they don't.
    /// </summary>
    private (Point, int) HoldSuddenMove(Point move, float dist, float? width, int elapsed){
        if(_held is var (heldMove, heldDuration)){
            _held = null;
            if(dist > 0) _lastDist = dist;
            if(dist > heldMove.Length() / 3) return (new Point(move.x + heldMove.x, move.y + heldMove.y), elapsed + heldDuration);

            Logger.Debug($"Sudden jump ignored: ({heldMove.x}, {heldMove.y})");
            return (move, elapsed);
        }

        if(dist > width * MIN_SUDDEN_MOVE && dist > _lastDist * SUDDEN_RATIO){
            _held = (move, elapsed);
            return (Point.Empty, elapsed);
        }

        if(dist > 0) _lastDist = dist;
        return (move, elapsed);
    }
}
