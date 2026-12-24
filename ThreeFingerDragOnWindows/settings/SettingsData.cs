using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Windows.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ThreeFingerDragOnWindows.settings.profiles;
using ThreeFingerDragOnWindows.utils;
using WinUICommunity;

namespace ThreeFingerDragOnWindows.settings;

public class SettingsData
{
    public const int CURRENT_SETTINGS_VERSION = 7;

    // Other
    public static bool DidVersionChanged { get; set; } = false;
    public int SettingsVersion { get; set; } = 0;

    // Profiles. All reads and writes go through these instances, on the UI thread.
    public List<ThreeFingerDragProfile> Profiles { get; set; } = new();

    /// <summary>The profile used when no program of another profile is in the foreground.</summary>
    public string DefaultProfileId { get; set; }

    [JsonIgnore]
    public ThreeFingerDragProfile DefaultProfile =>
        Profiles.FirstOrDefault(p => p.Id == DefaultProfileId) ?? Profiles[0];

    /// <summary>The profile currently applied to the touchpad. Not saved.</summary>
    [JsonIgnore]
    public ThreeFingerDragProfile ActiveProfile { get; private set; }

    public event Action ActiveProfileChanged;

    /// <summary>A profile was added, renamed or removed.</summary>
    public event Action ProfilesChanged;

    /// <summary>The programs of a profile, or whether it switches automatically, were changed.</summary>
    public event Action AssociationsChanged;

    public void SaveAssociations()
    {
        save();
        AssociationsChanged?.Invoke();
    }

    public void Activate(ThreeFingerDragProfile profile)
    {
        if (ActiveProfile == profile) return;
        ActiveProfile = profile;
        Logger.Log($"Active profile: {profile.Name}");
        ActiveProfileChanged?.Invoke();
    }

    public void SetDefaultProfile(ThreeFingerDragProfile profile)
    {
        DefaultProfileId = profile.Id;
        save();
        ActiveProfile = profile;
        ActiveProfileChanged?.Invoke(); // Also notifies when only the default profile changed
    }

    public void AddProfile(ThreeFingerDragProfile profile)
    {
        Profiles.Add(profile);
        save();
        ProfilesChanged?.Invoke();
    }

    public void RenameProfile(ThreeFingerDragProfile profile, string name)
    {
        profile.Name = name;
        save();
        ProfilesChanged?.Invoke();
    }

    /// <summary>Removes a profile. The last one cannot be removed.</summary>
    public void RemoveProfile(ThreeFingerDragProfile profile)
    {
        if (Profiles.Count <= 1 || !Profiles.Remove(profile)) return;
        if (DefaultProfileId == profile.Id) DefaultProfileId = Profiles[0].Id;
        save();
        if (ActiveProfile == profile) Activate(DefaultProfile);
        ProfilesChanged?.Invoke();
    }

    private void InitializeProfiles()
    {
        Profiles ??= new List<ThreeFingerDragProfile>();
        Profiles.RemoveAll(p => p == null);
        if (Profiles.Count == 0) Profiles.Add(new ThreeFingerDragProfile());
        DefaultProfileId = DefaultProfile.Id;
        ActiveProfile = DefaultProfile;
    }

    public enum StartupActionType
    {
        NONE,
        ENABLE_ELEVATED_RUN_WITH_STARTUP,
        DISABLE_ELEVATED_RUN_WITH_STARTUP,
        ENABLE_ELEVATED_STARTUP,
        DISABLE_ELEVATED_STARTUP,
        OPEN_OTHER_SETTINGS,
    }

    public StartupActionType StartupAction { get; set; } = StartupActionType.NONE;

    public bool RunElevated { get; set; } = false;

    public bool ShowSystemTrayIcon { get; set; } = true;

    public bool RecordLogs { get; set; } = false;

    public enum ProfileSwitchingDetectionMode
    {
        WindowsHook,
        IntervalBased
    }

    public string Language { get; set; } = string.Empty;


    public ProfileSwitchingDetectionMode DetectionMode { get; set; } = ProfileSwitchingDetectionMode.WindowsHook;
    public int DetectionInterval { get; set; } = 2000;

    public static SettingsData load()
    {
        Logger.Log("Loading settings...");

        var filePath = getPath(true);
        SettingsData up;
        string jsonString = null;

        try
        {
            jsonString = File.ReadAllText(filePath);
            up = JsonSerializer.Deserialize<SettingsData>(jsonString) ?? new SettingsData();
            Logger.Log($"Settings loaded, version = {up.SettingsVersion}");
        }
        catch (Exception e)
        {
            Logger.Error($"Could not read the settings, using the default ones: {e.Message}");
            Backup(filePath);
            jsonString = null;
            up = new SettingsData();
            up.save();
        }

        var loadedSettingsVersion = up.SettingsVersion;
        up.Language ??= string.Empty;

        // Must run before any save(), which drops the fields that are not part of SettingsData anymore.
        if (jsonString != null && ThreeFingerDragProfile.IsLegacySettings(jsonString))
        {
            Backup(filePath);
            up.MoveLegacySettingsToProfile(jsonString);
        }

        up.InitializeProfiles();

        if (loadedSettingsVersion < 1)
        {
            Logger.Log("Updating settings to version 1");
            up.save();
        }
        if (loadedSettingsVersion < 2)
        {
            Logger.Log("Updating settings to version 2");
            if (up.RunElevated && StartupManager.IsElevatedStartupOn())
            {
                if (Utils.IsAppRunningAsAdministrator())
                {
                    StartupManager.DisableElevatedStartup();
                    StartupManager.EnableElevatedStartup();
                }
                else
                {
                    Utils.runOnMainThreadAfter(2000, () =>
                    {
                        if (App.SettingsWindow?.Content?.XamlRoot == null)
                        {
                            Logger.Warning("SettingsWindow not ready, skipping v2.0.3 upgrade dialog");
                            return;
                        }

                        ContentDialog dialog = new ContentDialog
                        {
                            XamlRoot = App.SettingsWindow.Content.XamlRoot,
                            Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style,
                            Title = Localization.Get("Dialog_StartupFixTitle"),
                            Content = Localization.Get("Dialog_StartupFixContent"),
                            CloseButtonText = Localization.Get("Common_Ok")
                        };
                        dialog.ShowAsyncDraggable();
                    });
                }
            }
        }

        if (loadedSettingsVersion != CURRENT_SETTINGS_VERSION)
        {
            DidVersionChanged = true;
            up.save();
        }

        return up;
    }

    private void MoveLegacySettingsToProfile(string jsonString)
    {
        Logger.Log("Updating settings to version 7: moving the three finger drag settings to a profile");
        var profile = ThreeFingerDragProfile.FromLegacySettings(jsonString);
        // Before version 6, the button setting referred to a physical button.
        if (SettingsVersion < 6)
        {
            profile.ThreeFingerDragButton = MouseOperations.ConvertPhysicalButtonToLogical(
                profile.ThreeFingerDragButton, MouseOperations.AreMouseButtonsSwapped());
        }
        Profiles = new List<ThreeFingerDragProfile> { profile };
    }

    /// <summary>Reads settings of any version, without applying nor saving them.</summary>
    public static SettingsData FromJson(string jsonString)
    {
        var settings = JsonSerializer.Deserialize<SettingsData>(jsonString) ?? new SettingsData();
        settings.Language ??= string.Empty;
        if (ThreeFingerDragProfile.IsLegacySettings(jsonString)) settings.MoveLegacySettingsToProfile(jsonString);
        settings.InitializeProfiles();
        return settings;
    }

    public string ToJson()
    {
        SettingsVersion = CURRENT_SETTINGS_VERSION;
        return JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Takes over the values of other settings and saves them. Pass new settings to go back to the default values.
    /// RunElevated is kept: it goes with the startup task registered in Windows, which is not part of the settings.
    /// </summary>
    public void ReplaceWith(SettingsData other)
    {
        Profiles = other.Profiles;
        DefaultProfileId = other.DefaultProfileId;
        InitializeProfiles();

        ShowSystemTrayIcon = other.ShowSystemTrayIcon;
        RecordLogs = other.RecordLogs;
        Language = other.Language;
        DetectionMode = other.DetectionMode;
        DetectionInterval = other.DetectionInterval;
        save();

        ProfilesChanged?.Invoke();
        ActiveProfileChanged?.Invoke();
    }

    public void save()
    {
        var jsonString = ToJson();

        var filePath = getPath(false);
        // Write to a temporary file first, so that an interrupted write can't leave a truncated file.
        var temporaryPath = filePath + ".tmp";
        File.WriteAllText(temporaryPath, jsonString);
        File.Move(temporaryPath, filePath, true);
    }

    private static void Backup(string filePath)
    {
        try
        {
            File.Copy(filePath, filePath + ".bak", true);
        }
        catch (Exception e)
        {
            Logger.Error($"Could not back up the settings: {e.Message}");
        }
    }

    private static string getPath(bool createIfEmpty)
    {
        var dirPath = ApplicationData.Current.LocalFolder.Path;
        var filePath = Path.Combine(dirPath, "preferences.json");

        Logger.Log("filepath: " + filePath);

        if (!Directory.Exists(dirPath) || !File.Exists(filePath))
        {

            Logger.Log("First run: creating settings file");

            Directory.CreateDirectory(dirPath);

            DidVersionChanged = true;

            if (createIfEmpty) new SettingsData().save();  // Wait for the async save to complete

        }

        return filePath;

    }
}
