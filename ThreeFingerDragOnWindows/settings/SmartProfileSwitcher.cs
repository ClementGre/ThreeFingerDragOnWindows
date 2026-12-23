using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using ThreeFingerDragOnWindows.settings.profiles;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.settings;

/// <summary>
/// Applies the profile matching the foreground program. Everything runs on the UI thread.
/// </summary>
public class SmartProfileSwitcher{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    private const uint EVENT_SYSTEM_FOREGROUND = 3;
    private const uint WINEVENT_OUTOFCONTEXT = 0;

    private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    private readonly DispatcherQueueTimer _checkTimer;
    private readonly WinEventDelegate _hookDelegate; // Kept in a field to prevent garbage collection
    private IntPtr _hookHandle;

    public SmartProfileSwitcher(){
        _checkTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _checkTimer.Tick += (_, _) => CheckForegroundWindow();
        _hookDelegate = (_, _, _, _, _, _, _) => CheckForegroundWindow();
    }

    public void Start(){
        if(App.SettingsData.DetectionMode == SettingsData.ProfileSwitchingDetectionMode.WindowsHook){
            _hookHandle = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _hookDelegate, 0, 0, WINEVENT_OUTOFCONTEXT);
            if(_hookHandle == IntPtr.Zero) Logger.Log("[SmartSwitcher] Could not set the Windows hook, using the interval mode");
        }

        if(_hookHandle == IntPtr.Zero){
            _checkTimer.Interval = TimeSpan.FromMilliseconds(App.SettingsData.DetectionInterval);
            _checkTimer.Start();
        }

        CheckForegroundWindow();
    }

    public void Stop(){
        if(_hookHandle != IntPtr.Zero){
            UnhookWinEvent(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }

        _checkTimer.Stop();
    }

    public void Restart(){
        Stop();
        Start();
    }

    private void CheckForegroundWindow(){
        try{
            var window = GetForegroundWindow();
            // Keep the current profile while the user is in our own windows.
            if(window == IntPtr.Zero || ProcessUtils.GetWindowProcessId(window) == Environment.ProcessId) return;

            var settings = App.SettingsData;
            settings.Activate(ThreeFingerDragProfile.Resolve(settings.Profiles, settings.DefaultProfile,
                ProcessUtils.GetWindowProgramPath(window)));
        } catch(Exception e){
            Logger.Log($"[SmartSwitcher] Error: {e.Message}");
        }
    }
}
