using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.settings.profiles;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.threefingerdrag;

public class DistanceManager {

    // The touchpad sends contacts about every 10ms. After a longer gap, the fingers may have been lifted and put back
    // elsewhere: the distance since the last contacts is not a movement.
    private const int MAX_GAP_MS = 25;

    // Part of the touchpad width a finger can't cross between two reports: this would be about 2 m/s.
    // Happens when a contact takes the id of another one, or is reported at a wrong position.
    private const int MAX_STEP_WIDTH_DIVISOR = 8;

    // List of contacts that exists but that can't be used for the distance calculation yet.
    // There is a delay of RELEASE_FINGERS_THRESHOLD_MS before they can affect the distance.
    private Dictionary<int, long> _quarantineContacts = new();
    private List<int> _trustedContacts = new();
    private readonly HorizontalJumpFilter _horizontalJumpFilter = new();
    private readonly JumpFilter _jumpFilter = new();

    /// <summary>
    /// Find the longest distance between two TouchpadContact of same ID.
    /// When new contacts are registered, there is a delay (quarantine) before they can affect the distance.
    /// Returned distance is 0 if the delay between this call and the last one is higher than RELEASE_FINGERS_THRESHOLD_MS (if hasFingersReleased is true).
    /// </summary>
    /// <param name="oldContacts">First contacts list</param>
    /// <param name="newContacts">Second contacts list</param>
    /// <param name="elapsed">Time in ms between the two lists</param>
    /// <param name="hasFingersReleased">Whether if fingers has been released and replaced on the touchpad</param>
    /// <returns>(Point distance (in x and y) for the cursor, duration of this move in ms, 2D distance including the jumps that do not move the cursor)</returns>
    public (Point, int, float) GetLongestDist2D(IntPtr currentDevice, TouchpadContact[] oldContacts, TouchpadContact[] newContacts, int elapsed, bool hasFingersReleased){
        if(hasFingersReleased){
            _quarantineContacts.Clear();
            _trustedContacts.Clear();
            _horizontalJumpFilter.Reset();
            _jumpFilter.Reset();
            return (Point.Empty, elapsed, 0);
        }

        // Fingers that have never been pressed enough don't move the cursor. They go through the quarantine once pressed,
        // as the position of a finger is not stable while it is being put down.
        // When all of them are light, they are being lifted and can slide.
        int minPressure = GetCursorConfig(currentDevice).MinPressure;
        newContacts = newContacts.Any(c => c.IsPressed(minPressure)) ? newContacts.Where(c => c.HasBeenPressed).ToArray() : [];

        int horizontalScale = _horizontalJumpFilter.GetScale(currentDevice, oldContacts, newContacts);

        // Quarantine system

        // Remove contacts that don't exist anymore
        _trustedContacts.RemoveAll(c => newContacts.All(nc => nc.ContactId != c));
        _quarantineContacts = _quarantineContacts.Where(c => newContacts.Any(nc => nc.ContactId == c.Key))
            .ToDictionary(c => c.Key, c => c.Value);

        // Add new contacts
        foreach(var newContact in newContacts){
            long contactCtms;
            if(_quarantineContacts.TryGetValue(newContact.ContactId, out contactCtms)){
                // Contact exist in quarantine
                if(Ctms() - contactCtms > ThreeFingerDrag.RELEASE_FINGERS_THRESHOLD_MS){
                    // Contact is now trusted
                    _trustedContacts.Add(newContact.ContactId);
                    _quarantineContacts.Remove(newContact.ContactId);
                }
            } else{
                // Contact is new
                _quarantineContacts.Add(newContact.ContactId, Ctms());
            }
        }

        if(elapsed > MAX_GAP_MS){
            _jumpFilter.Skip();
            return (Point.Empty, elapsed, 0);
        }

        // Checking the longest distance

        var axisX = TouchpadHelper.GetDeivceInfo(currentDevice)?.X;
        float? width = axisX == null ? null : axisX.Max - axisX.Min;
        var moves = new List<(Point, bool)>();
        foreach(var newContact in newContacts){
            foreach(var oldContact in oldContacts){
                if(newContact.ContactId != oldContact.ContactId) continue;

                var move = new Point((float) (newContact.X - oldContact.X) / horizontalScale, newContact.Y - oldContact.Y);
                if(move.Length() > width / MAX_STEP_WIDTH_DIVISOR) Logger.Debug($"Impossible move ignored: {oldContact} -> {newContact}");
                // If the contact is not trusted, it can't move the cursor
                else moves.Add((move, _trustedContacts.Contains(newContact.ContactId)));
                break;
            }
        }

        return _jumpFilter.GetLongestMove(moves, width, elapsed);
    }


    public static Point ApplySpeedAndAcc(IntPtr currentDevice, Point delta, int elapsed){

        // Apply Speed
        var config = GetCursorConfig(currentDevice);
        delta.Multiply(GetSpeed(currentDevice) / 120);

        // Calculate the mouse velocity : sort of a relative speed between 0 and 4, 1 being the average speed.
        var mouseVelocity = Math.Min(delta.Length() / elapsed, 4);
        if(float.IsNaN(mouseVelocity) || float.IsInfinity(mouseVelocity)) mouseVelocity = 1;


        float pointerVelocity = 1;
        if(config.ThreeFingerDragCursorAcceleration != 0){
            // Apply acceleration : function that transform the mouseVelocity into a pointerVelocity : 0.7+zs\left(2.6a\left(x-1+\frac{3-\ln\left(\frac{z}{0.3}-1\right)}{2.6a}\right)-3\right)
            // See https://www.desmos.com/calculator/khtj85jopn
            float a = config.ThreeFingerDragCursorAcceleration / 10f; // Acceleration is multiplied by 10 in settings.
            if (a != 0) {
                pointerVelocity = (float)(0.7 + 0.8 * Sigmoid(2.6 * a * (mouseVelocity - 1 + (3 - Math.Log2(0.8 / 0.3 - 1)) / (2.6 * a)) - 3));
                // No need to clamp, the function gives values between 0.7 and 1.5.
                Logger.Debug("Pointer velocity: " + pointerVelocity + " (mouseVelocity: " + mouseVelocity + ")");
            }
        }

        // Apply acceleration
        delta.Multiply(pointerVelocity);

        return delta;
    }

    /// <summary>The speed of the cursor in px/s, for fingers that moved by delta in the given time (in ms).</summary>
    public static float GetCursorSpeed(IntPtr currentDevice, Point delta, int elapsed){
        return elapsed <= 0 ? 0 : ApplySpeedAndAcc(currentDevice, delta, elapsed).Length() * 1000 / elapsed;
    }

    public static ThreeFingerDragProfile.ThreeFingerDragConfig GetCursorConfig(IntPtr currentDevice){
        return App.SettingsData.ActiveProfile.GetCursorConfig(TouchpadHelper.GetDeivceInfo(currentDevice));
    }

    /// <summary>The speed setting, adapted to the resolution of the touchpad.</summary>
    private static float GetSpeed(IntPtr currentDevice){
        var factor = TouchpadHelper.GetDeivceInfo(currentDevice)?.SpeedFactor ?? 1;
        return GetCursorConfig(currentDevice).ThreeFingerDragCursorSpeed * factor;
    }

    public static float ApplySpeed(IntPtr currentDevice, float distance){
        distance *= GetSpeed(currentDevice) / 60;
        return distance;
    }

    private long Ctms(){
        return new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
    }
    
    private static double Sigmoid(double value) {
        double k = Math.Exp(value);
        return k / (1.0d + k);
    }

}