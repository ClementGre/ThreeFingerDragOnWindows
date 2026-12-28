using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.utils;
using WinRT.Interop;
using WinUICommunity;

namespace ThreeFingerDragOnWindows.touchpad;

public class ContactsManager{
    private readonly HandlerWindow _source;

    private readonly IntPtr _hwnd;
    private IntPtr _oldWndProc;

    public KeyPressListener KeyPressListener{ get; }

    public ContactsManager(HandlerWindow source){
        _source = source;

        _hwnd = WindowNative.GetWindowHandle(_source);
        KeyPressListener = new KeyPressListener(_hwnd);
        _oldWndProc = Interop.SetWndProc(_hwnd, WindowProcess);
    }

    public void InitializeSource(){
        var touchpadExists = TouchpadHelper.Exists();
        var inputReceiverInstalled = TouchpadHelper.RegisterInput(_hwnd);

        _source.OnTouchpadInitialized(touchpadExists, inputReceiverInstalled);
    }

    // WindowProc Listener
    private IntPtr WindowProcess(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam){
        switch(message){
            case TouchpadHelper.WM_INPUT:
                if(KeyPressListener.TryRead(lParam, out var isKeyPress)){
                    if(isKeyPress) _source.OnKeyPressed();
                    break;
                }

                var (currentDevice, reports) = TouchpadHelper.ParseInput(lParam);
                foreach(var (contacts, count, scanTime) in reports) ReceiveTouchpadContacts(currentDevice, contacts, count, scanTime);
                break;
            case TouchpadHelper.WM_INPUT_DEVICE_CHANGE:
                Logger.Info($"Device change detected, wParam: {wParam}, lParam: {lParam}");
                // Refresh the device list to handle reconnections (e.g., Bluetooth to wired mode switch)
                TouchpadHelper.RefreshDevices();
                // Check if ANY touchpad exists after refresh, not just the specific device from the event
                // (lParam might be the disconnecting device, not the newly connected one)
                _source.OnTouchpadInitialized(TouchpadHelper.Exists(), true);
                break;
        }

        return Interop.CallWindowProc(_oldWndProc, hwnd, message, wParam, lParam);
    }


    // Contacts managements

    // A touchpad can split the contacts of a frame over several reports: the first one gives the number of contacts
    // in the frame, and the next ones have a count of 0. These are the contacts received so far for such a frame.
    private List<TouchpadContact> _lastContacts = new();
    private uint _targetContactCount; // 0 when no frame is being received
    private IntPtr _lastDevice;

    private void ReceiveTouchpadContacts(IntPtr currentDevice, List<TouchpadContact> contacts, uint count, uint scanTime){
        if(currentDevice != _lastDevice){
            ClearFrame();
            _lastDevice = currentDevice;
        }

        if(contacts.Count == 0){
            Logger.Debug("Receiving empty contacts with cC=" + count);
            return;
        }

        // Next contacts of a frame
        if(count == 0){
            if(_targetContactCount == 0){
                Logger.Debug("Partial contact list ignored, no contact is missing: " + Describe(contacts));
                return;
            }

            Logger.Debug("Receiving partial contact list: " + Describe(contacts));
            _lastContacts.AddRange(contacts);
            _lastContacts = RemoveDuplicates(_lastContacts);
            if(_lastContacts.Count >= _targetContactCount) SubmitFrame(currentDevice, scanTime);
            return;
        }

        // Start of a frame. If contacts are missing in the previous one, their positions are unknown: it is not used,
        // as made up contacts would be counted as fingers and could move the cursor.
        if(_targetContactCount != 0){
            Logger.Warning($"Incomplete frame ignored, {_lastContacts.Count}/{_targetContactCount} contacts: " + Describe(_lastContacts));
        }

        _targetContactCount = count;
        _lastContacts = contacts;
        if(contacts.Count >= count) SubmitFrame(currentDevice, scanTime);
        else Logger.Debug("Receiving incomplete contact list, waiting for partial contacts: " + Describe(contacts));
    }

    private void SubmitFrame(IntPtr currentDevice, uint scanTime){
        var contacts = _lastContacts;
        if(contacts.Count > _targetContactCount){
            Logger.Warning($"More contacts than expected ({_targetContactCount}): " + Describe(contacts));
            contacts = contacts.Take((int) _targetContactCount).ToList();
        }

        ClearFrame();
        Logger.Debug("Contact list complete: " + Describe(contacts));
        _source.OnTouchpadContact(currentDevice, contacts, scanTime);
    }

    private void ClearFrame(){
        _lastContacts = new();
        _targetContactCount = 0;
    }

    private static string Describe(List<TouchpadContact> contacts) => string.Join(", ", contacts);

    private List<TouchpadContact> RemoveDuplicates(List<TouchpadContact> contacts){
        var uniqueContacts = new List<TouchpadContact>();
        foreach(var contact in contacts){
            if(!uniqueContacts.Any(c => c.ContactId == contact.ContactId)){
                uniqueContacts.Add(contact);
            }
        }
        if(uniqueContacts.Count != contacts.Count){
            Logger.Warning("Duplicate contacts ID in list. Removing duplicates: " + string.Join(", ", uniqueContacts.Select(c => c.ToString())));
        }
        return uniqueContacts;
    }
}
