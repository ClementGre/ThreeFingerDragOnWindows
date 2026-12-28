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

    // What the touchpad declares it can report about each contact, besides its position.
    public bool ReportsPalms { get; set; }

    public bool ReportsTouching { get; set; }

    public bool ReportsContactSize { get; set; }

    public bool ReportsPressure { get; set; }

    // Pressure has no standard unit: its range depends on the touchpad.
    public int MaxPressure { get; set; }

    // Resolution for which the cursor speed setting is used as is.
    private const double ReferenceUnitsPerMm = 36;

    /// <summary>
    /// Multiplies the cursor speed, so that the same finger movement gives the same cursor movement on
    /// every touchpad. 1 when the touchpad does not report its physical size.
    /// </summary>
    public float SpeedFactor => X is { LengthMm: > 0 }
        ? (float) (ReferenceUnitsPerMm * X.LengthMm / (X.Max - X.Min))
        : 1;

    // Width assumed for the touchpads that do not report their physical size.
    private const double DefaultWidthMm = 105;

    /// <summary>
    /// Converts millimeters to the units of the contact coordinates, to use the same distances on every touchpad.
    /// Estimated when the touchpad does not report its physical size, null when its coordinate range is unknown.
    /// </summary>
    public float? UnitsPerMm => X == null
        ? null
        : (float) ((X.Max - X.Min) / (X.LengthMm > 0 ? X.LengthMm : DefaultWidthMm));

    /// <summary>The physical size and the coordinate ranges, for the logs.</summary>
    public string DescribeSize()
    {
        if (X == null || Y == null) return "size not reported";

        var size = X.LengthMm > 0 && Y.LengthMm > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{X.LengthMm:0.0} x {Y.LengthMm:0.0} mm")
            : "physical size not reported";
        return string.Create(CultureInfo.InvariantCulture,
            $"size: {size}, X: {X.Min} to {X.Max}, Y: {Y.Min} to {Y.Max}, speed factor: {SpeedFactor:0.00}");
    }

    /// <summary>What is reported about each contact, for the logs.</summary>
    public string DescribeContactData() =>
        $"palms: {ReportsPalms}, contact size: {ReportsContactSize}, pressure: {(ReportsPressure ? $"up to {MaxPressure}" : "False")}";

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
