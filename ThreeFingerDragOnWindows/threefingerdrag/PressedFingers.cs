using System.Collections.Generic;
using System.Linq;
using ThreeFingerDragEngine.utils;

namespace ThreeFingerDragOnWindows.threefingerdrag;

/// <summary>
/// Remembers which fingers have reached the minimum pressure. A finger counts from then until it is lifted: the pressure
/// of a light finger often drops to 0 while it still moves on the touchpad.
/// </summary>
public class PressedFingers{
    private readonly HashSet<int> _ids = new();
    private long _lastCtms;

    /// <summary>To be called with all the contacts of each report.</summary>
    /// <returns>The same contacts, with HasBeenPressed set</returns>
    public TouchpadContact[] Update(IEnumerable<TouchpadContact> contacts, int minPressure, long ctms){
        // The touchpad sends nothing once the fingers are lifted, and can use the same ids again.
        if(ctms - _lastCtms > ThreeFingerDrag.RELEASE_FINGERS_THRESHOLD_MS) _ids.Clear();
        _lastCtms = ctms;

        var list = contacts.ToList();
        _ids.RemoveWhere(id => !list.Any(c => c.ContactId == id && c.IsTouching));
        foreach(var contact in list){
            if(contact.IsPressed(minPressure)) _ids.Add(contact.ContactId);
        }
        return list.Select(c => c with{ HasBeenPressed = _ids.Contains(c.ContactId) }).ToArray();
    }
}
