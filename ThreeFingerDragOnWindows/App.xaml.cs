using System;
using System.ComponentModel;
using System.Diagnostics;
using Windows.ApplicationModel.Core;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppLifecycle;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.settings;
using ThreeFingerDragOnWindows.touchpad;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows;

public partial class App {

    public readonly DispatcherQueue DispatcherQueue;

    public static App Instance;
    public static SettingsData SettingsData;
    public static SettingsWindow SettingsWindow;
    public static SmartProfileSwitcher SmartProfileSwitcher;

    public HandlerWindow HandlerWindow;

    public App(){
        Instance = this;
        DispatcherQueue = DispatcherQueue.GetForCurrentThread();
        SettingsData = SettingsData.load();
        Localization.ApplyLanguage(SettingsData.Language);

        if(SettingsData.RunElevated && !Utils.IsAppRunningAsAdministrator()){
            if(RestartElevated(SettingsData.StartupAction)) return;
        }
        Logger.Log("Starting ThreeFingerDragOnWindows...");
        InitializeComponent();

        bool openOtherSettings = false;
        Logger.Log("StartupAction: " + SettingsData.StartupAction);
        if(SettingsData.StartupAction == SettingsData.StartupActionType.OPEN_OTHER_SETTINGS){
            openOtherSettings = true;
            SettingsData.StartupAction = SettingsData.StartupActionType.NONE;
            SettingsData.save();
        } else if(SettingsData.StartupAction != SettingsData.StartupActionType.NONE){
            if(Utils.IsAppRunningAsAdministrator()){
                openOtherSettings = true;
                switch(SettingsData.StartupAction){
                    case SettingsData.StartupActionType.ENABLE_ELEVATED_RUN_WITH_STARTUP :
                        StartupManager.EnableElevatedStartup();
                        SettingsData.RunElevated = true;
                        break;
                    case SettingsData.StartupActionType.DISABLE_ELEVATED_RUN_WITH_STARTUP :
                        StartupManager.DisableElevatedStartup();
                        _ = StartupManager.EnableUnelevatedStartup();
                        SettingsData.RunElevated = false;
                        break;
                    case SettingsData.StartupActionType.ENABLE_ELEVATED_STARTUP :
                        StartupManager.EnableElevatedStartup();
                        break;
                    case SettingsData.StartupActionType.DISABLE_ELEVATED_STARTUP :
                        StartupManager.DisableElevatedStartup();
                        break;
                }
            }
            SettingsData.StartupAction = SettingsData.StartupActionType.NONE;
            SettingsData.save();
        }

        if(SettingsData.RunElevated && Utils.IsAppRunningAsAdministrator()) StartupManager.RepairElevatedStartup();

        if(SettingsData.DidVersionChanged || openOtherSettings){
            Logger.Log("First run detected, or StartupAction not NONE.");
            OpenSettingsWindow(openOtherSettings);
            // Created now, as the app exits when its last window is closed. Only listening to the touchpad is delayed,
            // as it used to fail while the settings window was opening.
            HandlerWindow = new HandlerWindow(this, 1000);
        } else{
            HandlerWindow = new HandlerWindow(this);
        }

        SmartProfileSwitcher = new SmartProfileSwitcher();
        SmartProfileSwitcher.Start();
    }


    public void OpenSettingsWindow(bool openOtherSettings = false){
        Logger.Log("Opening SettingsWindow...");
        SettingsWindow ??= new SettingsWindow(this, openOtherSettings);
        SettingsWindow.Activate();
        Utils.FocusWindow(SettingsWindow);
    }

    public static bool RestartApp(SettingsData.StartupActionType startupActionType = SettingsData.StartupActionType.NONE){
        SettingsData.StartupAction = startupActionType;
        SettingsData.save();

        AppInstance.GetCurrent().UnregisterKey();
        var result = AppInstance.Restart(string.Empty);
        if(result == AppRestartFailureReason.RestartPending){
            return true;
        }

        Logger.Error($"AppInstance.Restart failed: {result}");
        AppInstance.FindOrRegisterForKey("ThreeFingerDragOnWindows-SingleInstance-" + (Utils.IsAppRunningAsAdministrator() ? "Admin" : "User"));
        SettingsData.StartupAction = SettingsData.StartupActionType.NONE;
        SettingsData.save();
        return false;
    }

    public void OnClosePrefsWindow(){
        SettingsWindow = null;
    }

    public void Quit(){
        SmartProfileSwitcher?.Stop();
        HandlerWindow?.Close();
        SettingsWindow?.Close();
    }

    public static bool RestartElevated(SettingsData.StartupActionType startupActionType = SettingsData.StartupActionType.NONE){
        SettingsData.StartupAction = startupActionType;
        SettingsData.save();

        var path = Utils.GetElevatorPath();
        Logger.Log("Running the Elevator app at " + path);
        ProcessStartInfo processInfo = new ProcessStartInfo{
            Verb = "runas",
            UseShellExecute = true,
            FileName = path
        };

        try{
            Process.Start(processInfo);
        } catch(Win32Exception ex){
            // Probably the user canceled the UAC window,
            SettingsData.StartupAction = SettingsData.StartupActionType.NONE;
            SettingsData.save();
            Logger.Error(ex.ToString());
            return false;
        }
        // Close app
        Instance.Quit();
        return true;
    }

    public void OnTouchpadContact(IntPtr currentDevice, TouchpadContact[] contacts){
        SettingsWindow?.OnTouchpadContact(currentDevice, contacts);
    }
    public void OnTouchpadInitialized(){
        SettingsWindow?.OnTouchpadInitialized();
    }
}
