using System;
using System.Diagnostics;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.threefingerdrag;

public class FingerCounter {

    private int _originalFingersCount; // Number of original fingers on the touchpad after the short delay. This is updated only when contacts list length is <= 1.
    public int OriginalFingersCount => _originalFingersCount;

    private int _shortDelayFingersCount;
    private float _shortDelayFingersMove;

    private int _longDelayFingersCount;
    private float _longDelayFingersMove;

    /// <summary>
    /// To be called when the fingers have been lifted without a drag going on: the next ones have to move to be counted,
    /// even if the touchpad gives them the same ids.
    /// </summary>
    public void Reset(){
        _originalFingersCount = 0;
    }

    /// <summary>
    /// Count the number of fingers that are moving.
    /// </summary>
    /// <param name="newContacts">new contacts list</param>
    /// <param name="areContactsIdsCommons">Whether if contacts have changed since last call</param>
    /// <param name="longestDist2D">longest distance calculated by DistanceManager</param>
    /// <param name="hasFingersReleased">Whether if fingers has been released and replaced on the touchpad</param>
    /// <returns>
    /// fingersCount : real number of fingers on the touchpad, or 0 if contacts changed
    /// shortDelayMovingFingersCount : number of fingers that are on the touchpad and that have led to a moving distance higher than App.SettingsData.ActiveProfile.ThreeFingerDragStopThreshold
    ///     Used to determine what is the real number of fingers on the touchpad when contacts changed
    /// longDelayMovingFingersCount : number of fingers that are on the touchpad and that have led to a moving distance higher than App.SettingsData.ActiveProfile.ThreeFingerDragStartThreshold
    ///     Used to determine if the user has really started to drag
    /// originalFingersCount : number of original fingers on the touchpad after the short delay.
    ///     This is updated only when contacts list length is &lt;= 1 or when contacts have been released for more than RELEASE_FINGERS_THRESHOLD_MS ms.
    ///     Used to determine if the user has originally started to scroll, drag, or desktop swipe. When moving with a single finger, this variable is reset.
    /// </returns>
    public (int, int, int, int) CountMovingFingers(IntPtr currentDevice, TouchpadContact[] newContacts, bool areContactsIdsCommons, float longestDist2D, bool hasFingersReleased){

        if(!areContactsIdsCommons && (newContacts.Length <= 1 || hasFingersReleased)){
            _originalFingersCount = 0;
        }
        if(!areContactsIdsCommons || hasFingersReleased){
            _shortDelayFingersMove = 0;
            _longDelayFingersMove = 0;
            return (0, _shortDelayFingersCount, _longDelayFingersCount, _originalFingersCount);
        }

        longestDist2D = DistanceManager.ApplySpeed(currentDevice, longestDist2D);
        if(longestDist2D >= 1){ // Do not take in account shorter distances
            _shortDelayFingersMove += longestDist2D;
            _longDelayFingersMove += longestDist2D;
        }

        if(_shortDelayFingersMove >= App.SettingsData.ActiveProfile.ThreeFingerDragStopThreshold){
            _shortDelayFingersCount = newContacts.Length;
            _shortDelayFingersMove = 0;

        }
        if(_longDelayFingersMove > App.SettingsData.ActiveProfile.ThreeFingerDragStartThreshold){
            _longDelayFingersCount = newContacts.Length;
            _longDelayFingersMove = 0;
            if(_originalFingersCount <= 1){
                _originalFingersCount = newContacts.Length;
            }
        }

        return (newContacts.Length, _shortDelayFingersCount, _longDelayFingersCount, _originalFingersCount);
    }

    public static bool AreContactsIdsCommons(TouchpadContact[] oldContacts, TouchpadContact[] newContacts){
        if(oldContacts.Length != newContacts.Length) return false;

        // Counting common contacts Ids
        int count = 0;
        foreach(var newContact in newContacts){
            foreach(var oldContact in oldContacts){
                if(newContact.ContactId != oldContact.ContactId) continue;
                count++;
                break;
            }
        }

        return count == newContacts.Length;
    }

}
