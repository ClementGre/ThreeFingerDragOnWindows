using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ThreeFingerDragEngine.utils;

namespace ThreeFingerDragOnWindows.touchpad;

public class TouchpadDeviceInfo
{
    public String deviceId { get; set; }
    
    public String deviceName { get; set; }  // Raw device path for connection type detection
    
    public String vendorId { get; set; }
    
    public String productId { get; set; }
    
    public IntPtr hid { get; set; }

    // Width and height below which the size declared by a touchpad is considered wrong.
    private const double MinWidthMm = 40;
    private const double MinHeightMm = 20;

    // Size assumed for the touchpads that do not report their physical size, or report an impossible one.
    private const double DefaultWidthMm = 105;
    private const double DefaultHeightMm = 65;

    private readonly TouchpadAxisEstimator _x = new(MinWidthMm, DefaultWidthMm);
    private readonly TouchpadAxisEstimator _y = new(MinHeightMm, DefaultHeightMm);

    // Coordinate space of the contacts, read from the HID report descriptor and corrected if it is impossible.
    // Null while it is unknown.
    public TouchpadAxis X
    {
        get => _x.Axis;
        set => _x.Declared = value;
    }

    public TouchpadAxis Y
    {
        get => _y.Axis;
        set => _y.Declared = value;
    }

    /// <summary>To be called with the contacts of each report, to correct the coordinate ranges that are wrong.</summary>
    public void ObserveContacts(IReadOnlyCollection<TouchpadContact> contacts)
    {
        if (contacts.Count == 0) return;
        _x.Observe(contacts.Max(c => c.X));
        _y.Observe(contacts.Max(c => c.Y));
    }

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
    /// every touchpad. Estimated when the touchpad does not report its physical size, 1 when its coordinate range is unknown.
    /// </summary>
    public float SpeedFactor => (float) ReferenceUnitsPerMm / UnitsPerMm ?? 1;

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
        var declared = X == _x.Declared && Y == _y.Declared ? "" : $", declared by the touchpad: {_x.Declared}, {_y.Declared}";
        if (X == null || Y == null) return "size not reported" + declared;

        var size = X.LengthMm > 0 && Y.LengthMm > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{X.LengthMm:0.0} x {Y.LengthMm:0.0} mm")
            : "physical size not reported";
        return string.Create(CultureInfo.InvariantCulture,
            $"size: {size}, X: {X.Min} to {X.Max}, Y: {Y.Min} to {Y.Max}, speed factor: {SpeedFactor:0.00}{declared}");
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
