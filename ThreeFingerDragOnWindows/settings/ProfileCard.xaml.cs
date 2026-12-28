using System;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ThreeFingerDragOnWindows.settings.profiles;
using ThreeFingerDragOnWindows.utils;
using WinUICommunity;

namespace ThreeFingerDragOnWindows.settings;

public sealed class ProgramItem{
    public ProgramItem(string path, string warning){
        Path = path;
        Warning = warning;
    }

    public string Path { get; }
    public string Warning { get; }
    public Visibility WarningVisibility => Warning == null ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Manages one profile: when it applies, its name, and its lifetime.</summary>
public sealed partial class ProfileCard : UserControl{
    public ThreeFingerDragProfile Profile { get; }

    public bool IsExpanded {
        get => Expander.IsExpanded;
        set => Expander.IsExpanded = value;
    }

    public ProfileCard(ThreeFingerDragProfile profile){
        Profile = profile;
        InitializeComponent();
        Expander.Header = profile.Name;
        ToolTipService.SetToolTip(UseButton, Localization.Get("Profile_UseTooltip"));
        UpdateStatus();
    }

    public void UpdateStatus(){
        var settings = App.SettingsData;
        var isDefault = Profile == settings.DefaultProfile;
        var isActive = Profile == settings.ActiveProfile;
        Expander.Description = (isDefault, isActive) switch{
            (true, true) => Localization.Get("Profile_StatusDefaultActive"),
            (true, false) => Localization.Get("Profile_StatusDefault"),
            (false, true) => Localization.Get("Profile_StatusActive"),
            _ => ""
        };
        UseButton.IsEnabled = !isDefault || !isActive;
        DeleteButton.IsEnabled = settings.Profiles.Count > 1;
        ShowPrograms();
    }


    ////////// Automatic switching //////////

    public ObservableCollection<ProgramItem> Programs { get; } = new();

    private void ShowPrograms(){
        Programs.Clear();
        foreach(var path in Profile.AssociatedPrograms) Programs.Add(new ProgramItem(path, GetConflictWarning(path)));
    }

    /// <summary>Says which profile is used for a program that another profile also lists, or null.</summary>
    private string GetConflictWarning(string path){
        var settings = App.SettingsData;
        var others = settings.Profiles.Where(p => p != Profile && p.IsAssociatedWith(path)).ToList();
        if(!Profile.SmartSwitchingEnabled || others.Count == 0) return null;

        var names = string.Join(", ", others.Select(p => p.Name));
        var winner = ThreeFingerDragProfile.Resolve(settings.Profiles, settings.DefaultProfile, path);
        return winner == Profile
            ? Localization.Format("Profile_ConflictWins", names)
            : Localization.Format("Profile_ConflictLoses", names, winner.Name);
    }

    public bool SmartSwitchingProperty {
        get{ return Profile.SmartSwitchingEnabled; }
        set{
            if(Profile.SmartSwitchingEnabled == value) return;
            Profile.SmartSwitchingEnabled = value;
            App.SettingsData.SaveAssociations();
        }
    }

    private async void AddProgram_Click(object sender, RoutedEventArgs e){
        try{
            // This picker also works when the app runs as administrator.
            var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.SettingsWindow.AppWindow.Id);
            picker.FileTypeFilter.Add(".exe");
            var file = await picker.PickSingleFileAsync();
            if(file != null) AddProgram(file.Path);
        } catch(Exception ex){
            Logger.Error($"Could not add a program: {ex.Message}");
        }
    }

    private async void AddRunningProgram_Click(object sender, RoutedEventArgs e){
        var list = new ListView{ ItemsSource = ProcessUtils.GetRunningPrograms(), Height = 400 };
        var dialog = new ContentDialog{
            XamlRoot = XamlRoot,
            Title = Localization.Get("Profile_RunningTitle"),
            Content = list,
            PrimaryButtonText = Localization.Get("Profile_Add"),
            CloseButtonText = Localization.Get("Profile_Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        if(await dialog.ShowAsyncDraggable() == ContentDialogResult.Primary && list.SelectedItem is string path){
            AddProgram(path);
        }
    }

    private void AddProgram(string path){
        if(Profile.AssociatedPrograms.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
        // Replaces the path of another version of this program.
        Profile.AssociatedPrograms.RemoveAll(p => ThreeFingerDragProfile.IsSameProgram(p, path));
        Profile.AssociatedPrograms.Add(path);
        App.SettingsData.SaveAssociations();
    }

    private void RemoveProgram_Click(object sender, RoutedEventArgs e){
        if((sender as FrameworkElement)?.Tag is not string path) return;
        Profile.AssociatedPrograms.Remove(path);
        App.SettingsData.SaveAssociations();
    }



    ////////// Profile actions //////////

    private void UseProfile_Click(object sender, RoutedEventArgs e){
        App.SettingsData.SetDefaultProfile(Profile);
    }

    private async void DuplicateProfile_Click(object sender, RoutedEventArgs e){
        var name = await ProfileNameDialog.Show(XamlRoot, Localization.Get("Profile_DuplicateTitle"), Localization.Get("Profile_DuplicateAction"),
            Localization.Format("Profile_CopyName", Profile.Name));
        if(name != null) App.SettingsData.AddProfile(Profile.Duplicate(name));
    }

    private async void RenameProfile_Click(object sender, RoutedEventArgs e){
        var name = await ProfileNameDialog.Show(XamlRoot, Localization.Get("Profile_RenameTitle"), Localization.Get("Profile_RenameAction"), Profile.Name, Profile);
        if(name != null) App.SettingsData.RenameProfile(Profile, name);
    }

    private async void DeleteProfile_Click(object sender, RoutedEventArgs e){
        var dialog = new ContentDialog{
            XamlRoot = XamlRoot,
            Title = Localization.Get("Profile_DeleteTitle"),
            Content = Localization.Format("Profile_DeleteContent", Profile.Name),
            PrimaryButtonText = Localization.Get("Profile_DeleteAction"),
            CloseButtonText = Localization.Get("Profile_Cancel"),
            DefaultButton = ContentDialogButton.Close
        };
        if(await dialog.ShowAsyncDraggable() == ContentDialogResult.Primary) App.SettingsData.RemoveProfile(Profile);
    }
}
