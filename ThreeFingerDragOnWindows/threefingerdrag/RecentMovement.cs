using System.Collections.Generic;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.threefingerdrag;

/// <summary>The movement of the fingers over the last moments, to know how fast they are moving.</summary>
public class RecentMovement{
    // Long enough to smooth the reports out, and short enough to notice that the fingers have stopped.
    private const int WINDOW_MS = 100;

    private readonly Queue<(Point delta, int elapsed)> _moves = new();
    private int _duration;

    public void Add(Point delta, int elapsed){
        _moves.Enqueue((delta, elapsed));
        _duration += elapsed;
        while(_duration - _moves.Peek().elapsed >= WINDOW_MS) _duration -= _moves.Dequeue().elapsed;
    }

    public void Clear(){
        _moves.Clear();
        _duration = 0;
    }

    /// <summary>
    /// The movements are added as vectors, so that the jitter of fingers that stay in place cancels out.
    /// </summary>
    /// <returns>(movement in touchpad units, duration in ms)</returns>
    public (Point, int) GetTotal(){
        Point total = Point.Empty;
        foreach(var (delta, _) in _moves){
            total.x += delta.x;
            total.y += delta.y;
        }

        return (total, _duration);
    }
}
