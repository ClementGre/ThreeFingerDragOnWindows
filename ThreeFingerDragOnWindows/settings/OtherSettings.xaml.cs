using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Timers;
using Windows.ApplicationModel;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Provider;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using ThreeFingerDragOnWindows.utils;
using WinRT.Interop;

namespace ThreeFingerDragOnWindows.settings;

public sealed partial class OtherSettings{
    private readonly Timer _timer = new(1000);
    private bool _isInitializingLanguage;

    public OtherSettings(){
        _isInitializingLanguage = true;
        InitializeComponent();

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "2.1.0.0";
        VersionText.Text = Localization.Format("Other_Version", version);

        InitializeLanguageSelector();
        _isInitializingLanguage = false;

        ElevatedStatus.Title = Utils.IsAppRunningAsAdministrator()
            ? Localization.Get("Other_ElevatedStatusAdmin")
            : Localization.Get("Other_ElevatedStatusNotAdmin");
        if(Utils.IsAppRunningAsAdministrator()) ElevatedStatus.Severity = InfoBarSeverity.Success;

        DetectionInterval.Value = App.SettingsData.DetectionInterval;
        DetectionMode.SelectedIndex = (int) App.SettingsData.DetectionMode;

        UpdateStartupStatus();

        // Checking if the user changed the startup settings in the task manager

        _timer.Elapsed += (_, _) => {
            if(!App.SettingsData.RunElevated){
                // Logger.Log("Auto update startup status");
                DispatcherQueue.TryEnqueue(UpdateStartupStatus);
            }
        };
        _timer.AutoReset = true;
        _timer.Start();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e){
        base.OnNavigatedFrom(e);
        _timer.Stop();
    }


    private void DetectionMode_SelectionChanged(object sender, SelectionChangedEventArgs e){
        var mode = (SettingsData.ProfileSwitchingDetectionMode) DetectionMode.SelectedIndex;
        DetectionInterval.Visibility = mode == SettingsData.ProfileSwitchingDetectionMode.IntervalBased
            ? Visibility.Visible : Visibility.Collapsed;
        if(mode == App.SettingsData.DetectionMode) return;

        App.SettingsData.DetectionMode = mode;
        App.SettingsData.save();
        App.SmartProfileSwitcher?.Restart();
    }

    private void DetectionInterval_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args){
        if(double.IsNaN(args.NewValue)){ // The box was emptied: shows the previous value again
            sender.Value = App.SettingsData.DetectionInterval;
            return;
        }
        if((int) args.NewValue == App.SettingsData.DetectionInterval) return;

        App.SettingsData.DetectionInterval = (int) args.NewValue;
        App.SettingsData.save();
        App.SmartProfileSwitcher?.Restart();
    }

    private bool _runAtStartupLastValue;

    private bool DoRunAtStartup {
        get => RunAtStartup.IsOn;
        set{
            Logger.Log("Set DoRunAtStartup : " + value + " (last value : " + _runAtStartupLastValue + ")");
            _runAtStartupLastValue = value;
            if(RunAtStartup.IsOn != value) RunAtStartup.IsOn = value;
        }
    }

    private void RunAtStartup_Toggled(object sender, RoutedEventArgs e){
        // Returning if the event is called due to a programmatic change
        if(DoRunAtStartup == _runAtStartupLastValue) return;
        Logger.Log("RunAtStartup_Toggled : " + DoRunAtStartup);

        if(App.SettingsData.RunElevated){
            if(DoRunAtStartup){
                if(!Utils.IsAppRunningAsAdministrator()){
                    DoRunAtStartup = false;
                    App.RestartElevated(SettingsData.StartupActionType.ENABLE_ELEVATED_STARTUP);
                    return;
                }

                StartupManager.EnableElevatedStartup();
            } else{
                if(!Utils.IsAppRunningAsAdministrator()){
                    DoRunAtStartup = true;
                    App.RestartElevated(SettingsData.StartupActionType.DISABLE_ELEVATED_STARTUP);
                    return;
                }

                StartupManager.DisableElevatedStartup();
            }

            UpdateStartupStatus();
        } else{
            if(DoRunAtStartup)
                StartupManager.EnableUnelevatedStartup()
                    .ContinueWith(_ => DispatcherQueue.TryEnqueue(UpdateStartupStatus));
            else
                StartupManager.DisableUnelevatedStartup()
                    .ContinueWith(_ => DispatcherQueue.TryEnqueue(UpdateStartupStatus));
        }
    }

    private void UpdateStartupStatus(){
        bool doTurnOnStartupToggle = true;
        bool doDisableStartupToggle = false;
        if(App.SettingsData.RunElevated){ // Elevated startup task
            ElevatedStartupInformation.Visibility = Visibility.Visible;
            if(StartupManager.IsElevatedStartupOn()){
                Logger.Log("UpdateStartupStatus : Elevated startup is on");
                StartupStatus.Title = Utils.IsAppRunningAsAdministrator()
                    ? Localization.Get("Other_StartupElevatedOn")
                    : Localization.Get("Other_StartupElevatedOnNotAdmin");

                StartupStatus.Severity = InfoBarSeverity.Success;
            } else{
                Logger.Log("UpdateStartupStatus : Elevated startup is off");
                if(Utils.IsAppRunningAsAdministrator()){
                    StartupStatus.Title = Localization.Get("Other_StartupElevatedOff");
                    StartupStatus.Severity = InfoBarSeverity.Informational;
                } else{
                    StartupStatus.Title = Localization.Get("Other_StartupElevatedOffNotAdmin");
                    StartupStatus.Severity = InfoBarSeverity.Warning;
                }

                doTurnOnStartupToggle = false;
            }

            DoRunAtStartup = doTurnOnStartupToggle;
            if(RunAtStartup.IsEnabled != true) RunAtStartup.IsEnabled = true;
            return;
        }

        // Unelevated startup task
        ElevatedStartupInformation.Visibility = Visibility.Collapsed;
        StartupManager.GetUnelevatedStartupStatus().ContinueWith(task => {
            DispatcherQueue.TryEnqueue(() => {
                switch(task.Result){
                    case StartupTaskState.Enabled:
                        StartupStatus.Title = Localization.Get("Other_StartupEnabled");
                        StartupStatus.Severity = InfoBarSeverity.Success;
                        break;
                    case StartupTaskState.Disabled:
                        StartupStatus.Title = Localization.Get("Other_StartupDisabled");
                        StartupStatus.Severity = InfoBarSeverity.Informational;
                        doTurnOnStartupToggle = false;
                        break;
                    case StartupTaskState.DisabledByUser:
                        StartupStatus.Title = Localization.Get("Other_StartupDisabledByUser");
                        StartupStatus.Severity = InfoBarSeverity.Warning;
                        doTurnOnStartupToggle = false;
                        doDisableStartupToggle = true;
                        break;
                    case StartupTaskState.EnabledByPolicy:
                        StartupStatus.Title = Localization.Get("Other_StartupEnabledByPolicy");
                        StartupStatus.Severity = InfoBarSeverity.Warning;
                        doTurnOnStartupToggle = false;
                        break;
                    case StartupTaskState.DisabledByPolicy:
                        StartupStatus.Title = Localization.Get("Other_StartupDisabledByPolicy");
                        StartupStatus.Severity = InfoBarSeverity.Error;
                        doTurnOnStartupToggle = false;
                        doDisableStartupToggle = true;
                        break;
                }

                DoRunAtStartup = doTurnOnStartupToggle;
                if(RunAtStartup.IsEnabled != !doDisableStartupToggle) RunAtStartup.IsEnabled = !doDisableStartupToggle;
            });
        });
    }


    private void RunElevated_Toggled(object sender, RoutedEventArgs e){
        // Returning if the event is called due to a programmatic change
        if(App.SettingsData.RunElevated == RunElevated.IsOn) return;
        Logger.Log("RunElevated_Toggled : " + RunElevated.IsOn);

        // Updating the settings sooner because the function UpdateStartupStatus can be called, or the app can restart.
        App.SettingsData.RunElevated = RunElevated.IsOn;

        if(!Utils.IsAppRunningAsAdministrator()){
            Logger.Log("RunElevated_Toggled : Restarting elevated");
            if(RunElevated.IsOn){
                if(DoRunAtStartup){
                    Logger.Log("RunElevated_Toggled : Restarting elevated to enable startup");
                    setRunElevatedProperty(
                        false); // The settings will be changed after the restart, with the settings StartupAction

                    if(!App.RestartElevated(SettingsData.StartupActionType.ENABLE_ELEVATED_RUN_WITH_STARTUP)){
                        // The user declined: nothing changes, the unelevated startup task stays enabled.
                        RunElevated.IsOn = false;
                    }
                } else{
                    if(!App.RestartElevated()){
                        // The user declined: otherwise, the prompt would be shown again at each launch.
                        setRunElevatedProperty(false);
                        App.SettingsData.save();
                        RunElevated.IsOn = false;
                    }
                }
            } else{
                if(DoRunAtStartup){
                    Logger.Log("RunElevated_Toggled : Restarting elevated to disable startup");
                    setRunElevatedProperty(
                        true); // The settings will be changed after the restart, with the settings StartupAction
                    RunElevated.IsOn = true;
                    App.RestartElevated(SettingsData.StartupActionType.DISABLE_ELEVATED_RUN_WITH_STARTUP);
                }
            }
        } else if(DoRunAtStartup){
            if(RunElevated.IsOn){
                StartupManager.DisableUnelevatedStartup()
                    .ContinueWith(_ => DispatcherQueue.TryEnqueue(UpdateStartupStatus));
                StartupManager.EnableElevatedStartup();
            } else{
                StartupManager.DisableElevatedStartup();
                StartupManager.EnableUnelevatedStartup()
                    .ContinueWith(_ => DispatcherQueue.TryEnqueue(UpdateStartupStatus));
            }
        }

        UpdateStartupStatus();

        // XamlRoot must be set in the case of a ContentDialog running in a Desktop app
        // dialog.XamlRoot = this.XamlRoot;
        // dialog.Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style;
        // dialog.Title = "Save your work?";
        // dialog.PrimaryButtonText = "Save";
        // dialog.SecondaryButtonText = "Don't Save";
        // dialog.CloseButtonText = "Cancel";
        // dialog.DefaultButton = ContentDialogButton.Primary;
        // dialog.Content = new ContentDialogContent();
    }

    public bool RunElevatedProperty {
        get => App.SettingsData.RunElevated;
        set => App.SettingsData.RunElevated = value;
    }

    private void setRunElevatedProperty(bool value){
        App.SettingsData.RunElevated = value;
        RunElevatedProperty = value;
    }
    
    private bool ShowSystemTrayIconProperty {
        get => App.SettingsData.ShowSystemTrayIcon;
        set{
            App.SettingsData.ShowSystemTrayIcon = value;
            App.Instance.HandlerWindow?.SetTaskbarIconVisible(value);
        }
    }

    private void InitializeLanguageSelector(){
        var savedLanguage = App.SettingsData.Language ?? string.Empty;
        var selectedItem = LanguageComboBox.Items
            .OfType<ComboBoxItem>()
            .FirstOrDefault(item => string.Equals(item.Tag as string ?? string.Empty, savedLanguage, StringComparison.OrdinalIgnoreCase));

        LanguageComboBox.SelectedItem = selectedItem ?? LanguageComboBox.Items.FirstOrDefault();
        UpdateLanguageRestartNotice(savedLanguage);
    }

    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e){
        if(_isInitializingLanguage) return;
        if(LanguageComboBox.SelectedItem is not ComboBoxItem selectedItem) return;

        var selectedLanguage = selectedItem.Tag as string ?? string.Empty;
        if(string.Equals(App.SettingsData.Language ?? string.Empty, selectedLanguage, StringComparison.OrdinalIgnoreCase)){
            UpdateLanguageRestartNotice(selectedLanguage);
            return;
        }

        App.SettingsData.Language = selectedLanguage;
        App.SettingsData.save();
        Localization.SetStartupLanguage(selectedLanguage);

        if(!App.RestartApp(SettingsData.StartupActionType.OPEN_OTHER_SETTINGS)){
            UpdateLanguageRestartNotice(selectedLanguage);
        }
    }

    private void UpdateLanguageRestartNotice(string selectedLanguage){
        var changed = !string.Equals(selectedLanguage ?? string.Empty, Localization.ActiveLanguage, StringComparison.OrdinalIgnoreCase);
        LanguageRestartInfo.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
    }


    ////////// Export, import & reset //////////

    private async void Export_Click(object sender, RoutedEventArgs e){
        try{
            // These pickers also work when the app runs as administrator.
            var picker = new Microsoft.Windows.Storage.Pickers.FileSavePicker(App.SettingsWindow.AppWindow.Id){
                SuggestedFileName = $"ThreeFingerDragOnWindows_{DateTime.Now:yyyy-MM-dd}",
                DefaultFileExtension = ".json"
            };
            picker.FileTypeChoices.Add("JSON", new List<string>{ ".json" });
            var file = await picker.PickSaveFileAsync();
            if(file == null) return;

            SettingsTransfer.Export(App.SettingsData, file.Path);
            Logger.Log("Settings exported");
            ShowTransferStatus(InfoBarSeverity.Success, Localization.Format("Other_Exported", file.Path));
        } catch(Exception ex){
            Logger.Error($"Could not export the settings: {ex.Message}");
            ShowTransferStatus(InfoBarSeverity.Error, Localization.Format("Other_ExportFailed", ex.Message));
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e){
        try{
            var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.SettingsWindow.AppWindow.Id);
            picker.FileTypeFilter.Add(".json");
            var file = await picker.PickSingleFileAsync();
            if(file == null) return;

            // Read before asking, so that an invalid file is reported right away.
            var imported = SettingsTransfer.Read(file.Path);
            if(!await Confirm("Other_ImportTitle", "Other_ImportContent", "Other_ImportAction")) return;

            ReplaceSettings(imported);
            Logger.Log("Settings imported");
            ShowTransferStatus(InfoBarSeverity.Success, Localization.Get("Other_Imported"));
        } catch(InvalidDataException ex){
            Logger.Error($"Could not import the settings: {ex.Message}");
            ShowTransferStatus(InfoBarSeverity.Error, Localization.Get("Other_ImportInvalid"));
        } catch(Exception ex){
            Logger.Error($"Could not import the settings: {ex.Message}");
            ShowTransferStatus(InfoBarSeverity.Error, Localization.Format("Other_ImportFailed", ex.Message));
        }
    }

    private async void Reset_Click(object sender, RoutedEventArgs e){
        try{
            if(!await Confirm("Other_ResetTitle", "Other_ResetContent", "Other_ResetAction")) return;

            ReplaceSettings(new SettingsData());
            Logger.Log("Settings reset");
            ShowTransferStatus(InfoBarSeverity.Success, Localization.Get("Other_ResetDone"));
        } catch(Exception ex){
            Logger.Error($"Could not reset the settings: {ex.Message}");
            ShowTransferStatus(InfoBarSeverity.Error, Localization.Format("Other_ResetFailed", ex.Message));
        }
    }

    private async System.Threading.Tasks.Task<bool> Confirm(string titleKey, string contentKey, string actionKey){
        var dialog = new ContentDialog{
            XamlRoot = XamlRoot,
            Title = Localization.Get(titleKey),
            Content = Localization.Get(contentKey),
            PrimaryButtonText = Localization.Get(actionKey),
            CloseButtonText = Localization.Get("Profile_Cancel"),
            DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowIfNoneOpenAsync() == ContentDialogResult.Primary;
    }

    /// <summary>Applies the settings everywhere. The app restarts if the language changed.</summary>
    private void ReplaceSettings(SettingsData settings){
        var previousLanguage = App.SettingsData.Language ?? string.Empty;
        App.SettingsData.ReplaceWith(settings);
        App.SmartProfileSwitcher?.Restart();
        App.Instance.HandlerWindow?.SetTaskbarIconVisible(App.SettingsData.ShowSystemTrayIcon);

        // The handlers of these controls ignore the values that are already in the settings.
        ShowSystemTrayIcon.IsOn = App.SettingsData.ShowSystemTrayIcon;
        DetectionInterval.Value = App.SettingsData.DetectionInterval;
        DetectionMode.SelectedIndex = (int) App.SettingsData.DetectionMode;
        InitializeLanguageSelector();

        if(string.Equals(previousLanguage, App.SettingsData.Language, StringComparison.OrdinalIgnoreCase)) return;
        Localization.SetStartupLanguage(App.SettingsData.Language);
        App.RestartApp(SettingsData.StartupActionType.OPEN_OTHER_SETTINGS);
    }

    private void ShowTransferStatus(InfoBarSeverity severity, string message){
        TransferStatus.Severity = severity;
        TransferStatus.Message = message;
        TransferStatus.IsOpen = true;
    }
}
