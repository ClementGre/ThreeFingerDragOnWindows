using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Timers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.threefingerdrag;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.touchpad;

public sealed partial class HandlerWindow : Window {
    private readonly App _app;
    private readonly ContactsManager _contactsManager;
    private readonly ThreeFingerDrag _threeFingersDrag;

    public bool TouchpadInitialized; // Became true when the touchpad check is done, but does not confirm that the touchpad has been registered
    public bool TouchpadExists;
    public bool InputReceiverInstalled;

    /// <param name="inputDelayMs">Time to wait before listening to the touchpad</param>
    public HandlerWindow(App app, int inputDelayMs = 100){
        Logger.Log("Starting HandlerWindow...");
        InitializeComponent();
        TaskbarIcon.ToolTipText = Localization.Get("Taskbar_Tooltip");

        _app = app;
        _contactsManager = new ContactsManager(this);
        _threeFingersDrag = new ThreeFingerDrag();
        _threeFingersDrag.FingersLifted += _contactsManager.KeyPressListener.Start;
        _threeFingersDrag.FingersLiftedEnded += _contactsManager.KeyPressListener.Stop;
        SetTaskbarIconVisible(App.SettingsData.ShowSystemTrayIcon);

        // Let the _handlerWindow to be defined in App.xaml.cs before initializing the source
        Utils.runOnMainThreadAfter(inputDelayMs, () => {
            _contactsManager.InitializeSource();
        });

    }

    // TaskbarIcon Actions
    private void OpenSettingsWindow(object sender, ExecuteRequestedEventArgs e){
        Logger.Log("Opening SettingsWindow from HandlerWindow TaskbarIcon");
        _app.OpenSettingsWindow();
    }

    private void QuitApp(object sender, ExecuteRequestedEventArgs e){
        Logger.Log("Quitting App from HandlerWindow TaskbarIcon");
        _app.Quit();
    }

    public void SetTaskbarIconVisible(bool visible){
        TaskbarIcon.ForceCreate(enablesEfficiencyMode: false);
        TaskbarIcon.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Logger.Log($"Taskbar icon visible: {visible}");
    }


    // Touchpad
    // Called when the touchpad is detected and the events handlers are registered (or not)
    public void OnTouchpadInitialized(bool touchpadExists, bool inputReceiverInstalled){
        TouchpadExists = touchpadExists;
        InputReceiverInstalled = inputReceiverInstalled;
        if(!touchpadExists) Logger.Warning("Touchpad is not detected.");
        else if(!inputReceiverInstalled) Logger.Error("Touchpad is detected but the input receiver couldn't be installed.");
        else Logger.Log("Touchpad is detected and registered.");

        TouchpadInitialized = true;
        _app.OnTouchpadInitialized();
    }

    // Called when a new set of contacts has been registered

    private TouchpadContact[] _oldContacts = Array.Empty<TouchpadContact>();
    private readonly ReportClock _reportClock = new();
    private readonly PressedFingers _pressedFingers = new();

    public void OnTouchpadContact(IntPtr currentDevice, List<TouchpadContact> contacts, uint scanTime){
        _app.OnTouchpadContact(currentDevice, contacts.ToArray()); // Transfer to App for displaying contacts in SettingsWindow

        // Having only ignored contacts is the same as no contact: the touchpad sends nothing once the fingers are lifted.
        // Once dragging, light fingers are kept as they do not stop the drag: see ThreeFingerDrag.
        var minPressure = DistanceManager.GetCursorConfig(currentDevice).MinPressure;
        var fingers = _pressedFingers.Update(contacts.Where(c => !c.IsPalm), minPressure, Ctms());
        if(!_threeFingersDrag.IsDragging){
            fingers = fingers.Any(c => c.IsPressed(minPressure)) ? fingers.Where(c => c.HasBeenPressed).ToArray() : [];
        }
        if(fingers.Length == 0) return;

        var elapsed = _reportClock.Next(currentDevice, scanTime, Ctms());

        if(App.SettingsData.ActiveProfile.ThreeFingerDrag){
            _threeFingersDrag.OnTouchpadContact(currentDevice, _oldContacts, fingers, elapsed);
        }

        _oldContacts = fingers;
    }

    public void OnKeyPressed() => _threeFingersDrag.OnKeyPressed();

    private static long Ctms(){
        return new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
    }
}
