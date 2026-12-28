using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Timers;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.settings;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.threefingerdrag;

public class ThreeFingerDrag{
    public const int RELEASE_FINGERS_THRESHOLD_MS = 40; // Windows Precision Touchpad sends contacts about every 10ms

    private readonly DistanceManager _distanceManager = new();
    private readonly FingerCounter _fingerCounter = new();
    private readonly RecentMovement _recentMovement = new();
    private readonly Timer _dragEndTimer = new();
    private bool _isDragging;
    public bool IsDragging => _isDragging;

    // During a drag, the fingers can be lifted for the release delay before the click is released.
    /// <summary>The fingers have been lifted during a drag, which can still go on.</summary>
    public event Action FingersLifted;
    /// <summary>After FingersLifted: the fingers are back on the touchpad, or the drag has ended.</summary>
    public event Action FingersLiftedEnded;
    private readonly object _dragEndLock = new(); // The timer runs on another thread
    private bool _areFingersLifted;
    private long _dragEndTimerStart; // Stopwatch timestamp
    private int _dragEndTimerDelay;

    private bool _isOneFingerDrag; // Whether the drag is continued with the last finger left on the touchpad

    public ThreeFingerDrag(){
        _dragEndTimer.AutoReset = false;
        _dragEndTimer.Elapsed += OnTimerElapsed;
    }

    private float _averagingX = 0;
    private float _averagingY = 0;
    private int _averagingCount = 0;

    public void OnTouchpadContact(IntPtr currentDevice, TouchpadContact[] oldContacts, TouchpadContact[] contacts, long elapsed){
        bool hasFingersReleased = elapsed > RELEASE_FINGERS_THRESHOLD_MS;
        Logger.Debug($"Contacts: {string.Join(", ", oldContacts)} -> {string.Join(", ", contacts)} after {elapsed} ms");

        (Point longestDistDelta, int moveDuration, float longestDist2D) =
            _distanceManager.GetLongestDist2D(currentDevice, oldContacts, contacts, (int) elapsed, hasFingersReleased);
        int maxMoveDistance = App.SettingsData.ActiveProfile.ThreeFingerDragMaxFingerMoveDistance;
        bool isMoveTooLarge = maxMoveDistance != 0 && longestDistDelta.Length() > maxMoveDistance;

        if(hasFingersReleased) _recentMovement.Clear();
        else _recentMovement.Add(isMoveTooLarge ? Point.Empty : longestDistDelta, (int)elapsed);

        // Fingers that are all too light are the same as lifted fingers: the drag ends after the release delay.
        int minPressure = DistanceManager.GetCursorConfig(currentDevice).MinPressure;
        bool isAnyFingerPressed = contacts.Any(c => c.IsPressed(minPressure));

        bool wasOneFingerDrag = _isOneFingerDrag;
        _isOneFingerDrag = IsDragContinuedWithOneFinger(currentDevice, oldContacts, contacts, hasFingersReleased);
        if(_isOneFingerDrag){
            // Windows moves the cursor by itself when there is only one finger.
            if(isAnyFingerPressed) RestartDragEndTimer();
            return;
        }

        // The finger counter is paused while dragging with one finger: from its point of view, the contacts change
        // when that ends. The drag then goes on if the other fingers are back on the touchpad.
        bool areContactsIdsCommons = !wasOneFingerDrag && FingerCounter.AreContactsIdsCommons(oldContacts, contacts);

        if(hasFingersReleased && !_isDragging) _fingerCounter.Reset();

        (int fingersCount, int shortDelayMovingFingersCount, int longDelayMovingFingersCount,
                int originalFingersCount) =
            _fingerCounter.CountMovingFingers(currentDevice, contacts, areContactsIdsCommons, longestDist2D, hasFingersReleased);

        Logger.Debug("Fingers: " + fingersCount + ", original: " + originalFingersCount + ", moving: " +
                   shortDelayMovingFingersCount + "/" + longDelayMovingFingersCount + ", dist: " + longestDist2D);

        // Three fingers are back in time: the drag must not end while they are on the touchpad. When they have new ids,
        // they are only counted as original fingers once they have moved enough.
        if(_isDragging && fingersCount == 3 && originalFingersCount <= 1 && isAnyFingerPressed) RestartDragEndTimer();

        if(fingersCount >= 3 && areContactsIdsCommons && longDelayMovingFingersCount == 3 &&
           originalFingersCount == 3 && !_isDragging){
            // Start dragging
            _isDragging = true;
            Logger.Info("Drag started (click down)");
            MouseOperations.ThreeFingersDragMouseDown();
            // The fingers may be lifted before the next contacts
            RestartDragEndTimer();
        } else if(_isDragging &&
                  (shortDelayMovingFingersCount < 2 || (originalFingersCount != 3 && originalFingersCount >= 2))){
            // Stop dragging
            // Condition over originalFingersCount to catch cases where the drag has continued with only two or four fingers
            Logger.Info("Drag stopped (click up)");
            StopDrag();
        } else if(fingersCount >= 2 && originalFingersCount == 3 && areContactsIdsCommons && _isDragging){
            // Dragging - use profile settings
            if(DistanceManager.GetCursorConfig(currentDevice).ThreeFingerDragCursorMove){
                if(isMoveTooLarge){
                    Logger.Debug("Move discarded, too large: (" + longestDistDelta.x + ", " + longestDistDelta.y + ")");
                } else if(!longestDistDelta.IsNull()){
                    Point delta = DistanceManager.ApplySpeedAndAcc(currentDevice, longestDistDelta, moveDuration);
                    Logger.Debug("Move to average: (" + longestDistDelta.x + ", " + longestDistDelta.y + ")");
                    if(App.SettingsData.ActiveProfile.ThreeFingerDragCursorAveraging > 1){
                        _averagingX += delta.x;
                        _averagingY += delta.y;
                        _averagingCount++;
                        if(_averagingCount >= App.SettingsData.ActiveProfile.ThreeFingerDragCursorAveraging){
                            Logger.Debug("Averaged move applied: (" + longestDistDelta.x + ", " + longestDistDelta.y + ")");
                            MouseOperations.ShiftCursorPosition(_averagingX, _averagingY);
                            _averagingX = 0;
                            _averagingY = 0;
                            _averagingCount = 0;
                        }
                    } else{
                        Logger.Debug("Move: (" + longestDistDelta.x + ", " + longestDistDelta.y + ")");
                        MouseOperations.ShiftCursorPosition(delta.x, delta.y);
                    }
                }
            }

            if(isAnyFingerPressed) RestartDragEndTimer();
        }
    }

    /// <summary>
    /// Whether the drag goes on with the last finger left on the touchpad, until it is lifted. As on macOS, this
    /// depends on how fast the fingers were moving when the others were lifted.
    /// </summary>
    private bool IsDragContinuedWithOneFinger(IntPtr currentDevice, TouchpadContact[] oldContacts, TouchpadContact[] contacts, bool hasFingersReleased){
        var profile = App.SettingsData.ActiveProfile;
        if(!_isDragging || !profile.ThreeFingerDragAllowOneFinger) return false;

        // The touchpad can give the same id to a new finger: the id alone doesn't tell that the finger was not lifted.
        if(hasFingersReleased || contacts.Length != 1 || oldContacts.All(c => c.ContactId != contacts[0].ContactId)) return false;

        if(_isOneFingerDrag) return true;
        if(oldContacts.Length == 1 || _fingerCounter.OriginalFingersCount != 3) return false;

        (Point delta, int duration) = _recentMovement.GetTotal();
        float speed = DistanceManager.GetCursorSpeed(currentDevice, delta, duration);
        bool isFastEnough = speed >= profile.ThreeFingerDragOneFingerMinSpeed;
        Logger.Info($"One finger left at {speed:0} px/s: " + (isFastEnough ? "the drag continues" : "too slow to continue the drag"));
        return isFastEnough;
    }

    private void RestartDragEndTimer(){
        lock(_dragEndLock){
            SetFingersLifted(false);
            StartDragEndTimer(RELEASE_FINGERS_THRESHOLD_MS);
        }
    }

    private void StartDragEndTimer(int delay){
        _dragEndTimerStart = Stopwatch.GetTimestamp();
        _dragEndTimerDelay = delay;
        RunDragEndTimer(delay);
    }

    private void RunDragEndTimer(double interval){
        _dragEndTimer.Stop();
        _dragEndTimer.Interval = interval;
        _dragEndTimer.Start();
    }

    // The timer runs a first time when the fingers are considered lifted, then once the release delay is over.
    private void OnTimerElapsed(object source, ElapsedEventArgs e){
        lock(_dragEndLock){
            if(!_isDragging) return;

            // Too early: the timer was restarted while this call was waiting, or it is not precise (about 15 ms).
            // Always wait again for the remaining time, otherwise the click could never be released.
            double remainingTime = _dragEndTimerDelay - Stopwatch.GetElapsedTime(_dragEndTimerStart).TotalMilliseconds;
            if(remainingTime > 0){
                RunDragEndTimer(Math.Max(1, remainingTime));
                return;
            }

            int remainingDelay = GetReleaseDelay() - RELEASE_FINGERS_THRESHOLD_MS;
            if(!_areFingersLifted && remainingDelay > 0){
                SetFingersLifted(true);
                StartDragEndTimer(remainingDelay);
                return;
            }

            Logger.Info("Drag stopped after the release delay (click up)");
            StopDrag();
        }
    }

    /// <summary>
    /// Releases the click without waiting for the end of the release delay: applications ignore shortcuts such as
    /// Ctrl+C while the mouse button is down (issue #86).
    /// </summary>
    public void OnKeyPressed(){
        lock(_dragEndLock){
            if(!_isDragging || !_areFingersLifted) return;

            Logger.Info("Drag stopped by a key press (click up)");
            StopDrag();
        }
    }

    private void SetFingersLifted(bool areLifted){
        if(_areFingersLifted == areLifted) return;
        _areFingersLifted = areLifted;
        if(areLifted) FingersLifted?.Invoke();
        else FingersLiftedEnded?.Invoke();
    }

    private void StopDrag(){
        lock(_dragEndLock){
            SetFingersLifted(false);
            if(!_isDragging) return;
            _isDragging = false;
            MouseOperations.ThreeFingersDragMouseUp();
        }
    }

    private int GetReleaseDelay(){
        // Delay after which the click is released if no input is detected
        return App.SettingsData.ActiveProfile.ThreeFingerDragAllowReleaseAndRestart
            ? Math.Max(App.SettingsData.ActiveProfile.ThreeFingerDragReleaseDelay, RELEASE_FINGERS_THRESHOLD_MS)
            : RELEASE_FINGERS_THRESHOLD_MS;
    }
}
