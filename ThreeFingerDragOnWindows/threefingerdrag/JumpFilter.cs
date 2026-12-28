using System;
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
    // Smaller moves are never filtered
    private const float MIN_SUDDEN_MOVE_MM = 1.5f;
    private const float MIN_LONE_MOVE_MM = 4;

    // How many times larger than the previous move a move has to be
    private const int SUDDEN_RATIO = 4;
    private const int LONE_RATIO = 3;

    // A move that is this much larger than the previous one is not used if another finger continues the previous move
    private const float STEADY_RATIO = 1.3f;
    private const float STEADY_TOLERANCE = 0.4f; // Part of the previous move
    private const float MIN_STEADY_MOVE_MM = 0.06f; // Slower fingers are considered still

    // How many reports in a row can be replaced, to still follow fingers that speed up while another one doesn't: 1 for
    // a small difference, more for a finger that slides because another one is being lifted
    private const int MAX_REPLACED = 4;

    private Point _lastMove; // 0 when unknown
    private int _replacedCount;
    private (Point move, int duration)? _held;

    /// <summary>To be called when the fingers have been lifted.</summary>
    public void Reset(){
        _lastMove = Point.Empty;
        _replacedCount = 0;
        _held = null;
    }

    /// <summary>To be called when the movement since the last contacts is unknown.</summary>
    public void Skip(){
        _held = null;
    }

    /// <param name="moves">Move of each finger, and whether this finger can move the cursor</param>
    /// <param name="unitsPerMm">Resolution of the touchpad, null if unknown</param>
    /// <param name="elapsed">Duration of these moves in ms</param>
    /// <returns>
    /// move: the longest move that is not a jump
    /// duration: the duration of this move in ms, which includes the previous report if its move was held
    /// dist: the longest distance including the jumps, as they still tell that the fingers are moving
    /// </returns>
    public (Point move, int duration, float dist) GetLongestMove(List<(Point move, bool isTrusted)> moves, float? unitsPerMm, int elapsed){
        float lastDist = _lastMove.Length();
        float longestJump = 0;
        var candidates = new List<Point>();

        for(int i = 0; i < moves.Count; i++){
            if(!moves[i].isTrusted) continue;
            float dist = moves[i].move.Length();

            if(dist > unitsPerMm * MIN_LONE_MOVE_MM && dist > lastDist * LONE_RATIO && !IsShared(moves, i)){
                Logger.Debug($"Jump of a single finger ignored: ({moves[i].move.x}, {moves[i].move.y})");
                longestJump = Math.Max(longestJump, dist);
            } else candidates.Add(moves[i].move);
        }

        var longest = GetLongest(candidates);
        float longestDist = longest.Length();

        // Touchpads can also track some fingers irregularly while another one is right
        bool isConfirmed = _replacedCount >= MAX_REPLACED; // Fast for long enough: not a jump
        bool isReplaced = false;
        if(lastDist > unitsPerMm * MIN_STEADY_MOVE_MM && longestDist > lastDist * STEADY_RATIO){
            var steady = GetLongest(candidates.Where(m => m.DistTo(_lastMove) < lastDist * STEADY_TOLERANCE));
            int maxReplaced = longestDist > lastDist * LONE_RATIO ? MAX_REPLACED : 1;
            if(!steady.IsNull() && _replacedCount < maxReplaced){
                Logger.Debug($"Irregular move replaced: ({longest.x}, {longest.y}) by ({steady.x}, {steady.y})");
                isReplaced = true;
                longestJump = Math.Max(longestJump, longestDist);
                longest = steady;
                longestDist = steady.Length();
            }
        }
        _replacedCount = isReplaced ? _replacedCount + 1 : 0;

        var (move, duration) = HoldSuddenMove(longest, longestDist, unitsPerMm, elapsed, isConfirmed);
        return (move, duration, Math.Max(longestDist, longestJump));
    }

    private static Point GetLongest(IEnumerable<Point> moves) => moves.DefaultIfEmpty(Point.Empty).MaxBy(m => m.Length());

    private bool IsSudden(float dist, float? unitsPerMm) => dist > unitsPerMm * MIN_SUDDEN_MOVE_MM && dist > _lastMove.Length() * SUDDEN_RATIO;

    /// <summary>Whether another finger makes about the same move.</summary>
    private static bool IsShared(List<(Point move, bool isTrusted)> moves, int index){
        var move = moves[index].move;
        return moves.Where((other, i) => i != index && other.move.DistTo(move) < move.Length() / 2).Any();
    }

    /// <summary>
    /// A move that is suddenly much larger is held until the next report: it is applied then if the fingers keep
    /// moving fast, or dropped if they don't.
    /// </summary>
    private (Point, int) HoldSuddenMove(Point move, float dist, float? unitsPerMm, int elapsed, bool isConfirmed){
        if(_held is var (heldMove, heldDuration)){
            _held = null;
            if(dist > 0) _lastMove = move;
            if(dist > heldMove.Length() / 3) return (new Point(move.x + heldMove.x, move.y + heldMove.y), elapsed + heldDuration);

            Logger.Debug($"Sudden jump ignored: ({heldMove.x}, {heldMove.y})");
            return (move, elapsed);
        }

        if(!isConfirmed && IsSudden(dist, unitsPerMm)){
            _held = (move, elapsed);
            return (Point.Empty, elapsed);
        }

        if(dist > 0) _lastMove = move;
        return (move, elapsed);
    }
}
