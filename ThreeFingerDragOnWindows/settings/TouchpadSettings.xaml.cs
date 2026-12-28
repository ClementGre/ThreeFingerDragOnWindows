using System;
using System.Linq;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.touchpad;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.settings;

public sealed partial class TouchpadSettings {
    private TouchpadDeviceInfo _device; // The touchpad that is shown

    public TouchpadSettings(){
        InitializeComponent();
        if(App.Instance.HandlerWindow == null || !App.Instance.HandlerWindow.TouchpadInitialized){
            Loader.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            TouchpadStatus.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            ContactsDebug.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        } else{
            OnTouchpadInitialized();
        }
    }

    public void ShowContacts(TouchpadDeviceInfo device, TouchpadContact[] contacts, long eventInterval){
        ShowDevice(device);
        TouchpadView.ShowContacts(contacts, App.SettingsData.ActiveProfile.GetCursorConfig(device).MinPressure);
        ContactsDetails.Text = Localization.Format("Touchpad_EventInterval", eventInterval) + "    " +
                               string.Join("   ", contacts.Select(c => c.ToString()));
    }

    private void ShowDevice(TouchpadDeviceInfo device){
        if(device == null || device == _device) return;
        _device = device;
        TouchpadView.SetDevice(device);

        var details = Localization.Format("Touchpad_DeviceFormat", device);
        if(device.X is { } x && device.Y is { } y){
            details += "\n" + Localization.Format("Touchpad_RangeFormat", x.Min, x.Max, y.Min, y.Max);
            if(x.LengthMm > 0 && y.LengthMm > 0)
                details += " · " + Localization.Format("Touchpad_SizeFormat", x.LengthMm, y.LengthMm);
        }
        details += "\n" + Localization.Format("Touchpad_ReportsFormat",
            YesNo(device.ReportsPalms), YesNo(device.ReportsContactSize), YesNo(device.ReportsPressure));
        DeviceDetails.Text = details;
    }

    private static string YesNo(bool value) => Localization.Get(value ? "Touchpad_Yes" : "Touchpad_No");

    public void OnTouchpadInitialized(){
        Loader.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        TouchpadStatus.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
        
        // Clean up any disconnected devices before displaying
        TouchpadHelper.CleanupDisconnectedDevices();
        
        if(App.Instance.HandlerWindow.TouchpadExists){
            if(App.Instance.HandlerWindow.InputReceiverInstalled) {
                string deviceInfosString = String.Join("\n", TouchpadHelper.GetAllDeivceInfos().Select(deviceInfo => deviceInfo.ToString()));
                TouchpadStatus.Title = Localization.Format("Touchpad_StatusRegistered", deviceInfosString);
                TouchpadStatus.Severity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success;
                ContactsDebug.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
                ShowDevice(TouchpadHelper.GetAllDeivceInfos().FirstOrDefault());
            } else{
                TouchpadStatus.Title = Localization.Get("Touchpad_StatusReceiverFailed");
                TouchpadStatus.Severity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning;
                ContactsDebug.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            } 
        } else{
            TouchpadStatus.Title = Localization.Get("Touchpad_StatusNotDetected");
            TouchpadStatus.Severity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            ContactsDebug.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        }
    }

}