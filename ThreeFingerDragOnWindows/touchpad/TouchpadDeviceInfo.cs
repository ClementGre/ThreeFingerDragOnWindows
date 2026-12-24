using System;
using System.Globalization;

namespace ThreeFingerDragOnWindows.touchpad;

public class TouchpadDeviceInfo
{
    public String deviceId { get; set; }
    
    public String deviceName { get; set; }  // Raw device path for connection type detection
    
    public String vendorId { get; set; }
    
    public String productId { get; set; }
    
    public IntPtr hid { get; set; }

    // Coordinate space of the contacts, read from the HID report descriptor. Null if it could not be read.
    public TouchpadAxis X { get; set; }

    public TouchpadAxis Y { get; set; }

    /// <summary>The physical size and the coordinate ranges, for the logs.</summary>
    public string DescribeSize()
    {
        if (X == null || Y == null) return "size not reported";

        var size = X.LengthMm > 0 && Y.LengthMm > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{X.LengthMm:0.0} x {Y.LengthMm:0.0} mm")
            : "physical size not reported";
        return $"size: {size}, X: {X.Min} to {X.Max}, Y: {Y.Min} to {Y.Max}";
    }

    public override string ToString()
    {
        return deviceId + "(" + productId + ":" + vendorId + ")";
    }
}

/// <summary>
/// Range of the contact coordinates along one axis, and the physical length it covers
/// (0 when the touchpad does not report it).
/// </summary>
public record TouchpadAxis(int Min, int Max, double LengthMm);
