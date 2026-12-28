namespace ThreeFingerDragOnWindows.touchpad;

/// <summary>
/// Corrects the size and the coordinate range that a touchpad declares for one axis, when they are impossible.
/// A wrong size is ignored. A wrong range is replaced by the highest coordinate received from the touchpad.
/// </summary>
public class TouchpadAxisEstimator(double minLengthMm, double defaultLengthMm)
{
    private const double MaxLengthMm = 400;

    // Touchpads have between 10 and 100 units per mm.
    private const double MinUnitsPerMm = 5;
    private const double MaxUnitsPerMm = 200;

    // Reports to receive before estimating the range, for the fingers to have reached most of the touchpad: about 5 s.
    private const int ReportsToEstimate = 500;

    // Consecutive reports needed to accept a higher coordinate, as a few reports can have a wrong position.
    private const int ReportsToConfirm = 10;

    private TouchpadAxis _declared;
    private bool _isRangeDeclared;
    private double _lengthMm;

    private int _reports;
    private int _highest;
    private int _higherReports;
    private int _lowestOfHigher;

    /// <summary>The axis as declared by the touchpad. Null if it could not be read.</summary>
    public TouchpadAxis Declared
    {
        get => _declared;
        set
        {
            _declared = value;
            _lengthMm = value != null && value.LengthMm >= minLengthMm && value.LengthMm < MaxLengthMm ? value.LengthMm : 0;
            var unitsPerMm = value == null ? 0 : ((double) value.Max - value.Min) / LengthOrDefault;
            _isRangeDeclared = unitsPerMm is >= MinUnitsPerMm and <= MaxUnitsPerMm;
            _highest = _isRangeDeclared ? value!.Max : 0;
            _reports = 0;
            _higherReports = 0;
            UpdateAxis();
        }
    }

    /// <summary>The axis to use, with a length of 0 if it is unknown. Null while the range is unknown.</summary>
    public TouchpadAxis Axis { get; private set; }

    private double LengthOrDefault => _lengthMm > 0 ? _lengthMm : defaultLengthMm;

    /// <summary>To be called with the highest coordinate of each report.</summary>
    public void Observe(int coordinate)
    {
        // Negative coordinates are read as large positive ones: they can't be compared.
        if (_isRangeDeclared && _declared.Min < 0) return;

        if (_reports < ReportsToEstimate) _reports++;

        if (coordinate <= _highest) _higherReports = 0;
        else
        {
            _lowestOfHigher = _higherReports == 0 ? coordinate : int.Min(_lowestOfHigher, coordinate);
            if (++_higherReports >= ReportsToConfirm)
            {
                _highest = _lowestOfHigher;
                _higherReports = 0;
            }
        }

        UpdateAxis();
    }

    private void UpdateAxis()
    {
        var min = _isRangeDeclared ? _declared.Min : 0;
        var isKnown = _isRangeDeclared
            || (_reports >= ReportsToEstimate && _highest >= MinUnitsPerMm * LengthOrDefault);
        if (!isKnown) Axis = null;
        else if (Axis == null || Axis.Max != _highest || Axis.Min != min || Axis.LengthMm != _lengthMm)
            Axis = new TouchpadAxis(min, _highest, _lengthMm);
    }
}
