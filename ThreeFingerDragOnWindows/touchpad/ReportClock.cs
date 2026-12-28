using System;
using ThreeFingerDragOnWindows.threefingerdrag;

namespace ThreeFingerDragOnWindows.touchpad;

/// <summary>
/// Measures the time between contacts with the clock of the touchpad (scan time). Windows can deliver a report late,
/// then the next one right after: with its time, the fingers would seem to move much faster than they do.
/// </summary>
public class ReportClock{
    private IntPtr _device;
    private uint _scanTime;
    private long _receivedCtms;

    /// <param name="scanTime">In units of 100 µs, on 16 bits</param>
    /// <param name="receivedCtms">When Windows delivered the contacts, in ms</param>
    /// <returns>The time in ms since the last call</returns>
    public long Next(IntPtr device, uint scanTime, long receivedCtms){
        long elapsed = receivedCtms - _receivedCtms;
        int scanElapsed = device == _device ? (ushort) (scanTime - _scanTime) / 10 : 0;
        (_device, _scanTime, _receivedCtms) = (device, scanTime, receivedCtms);

        // The scan time starts again from 0 every 6.5 s and may be missing: it is only used between close contacts.
        const int max = ThreeFingerDrag.RELEASE_FINGERS_THRESHOLD_MS;
        return elapsed <= max && scanElapsed > 0 && scanElapsed <= max ? scanElapsed : elapsed;
    }
}
