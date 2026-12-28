using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ThreeFingerDragOnWindows.settings.profiles;

namespace ThreeFingerDragOnWindows.settings;

/// <summary>Reads and writes the settings files users export and import.</summary>
public static class SettingsTransfer{
    /// <summary>The file has the format of preferences.json.</summary>
    public static void Export(SettingsData settings, string path){
        File.WriteAllText(path, settings.ToJson());
    }

    /// <summary>
    /// Reads an exported file, or a preferences.json of an older version. The current settings are not changed.
    /// </summary>
    /// <exception cref="InvalidDataException">The file does not hold settings this version can read.</exception>
    public static SettingsData Read(string path){
        var json = File.ReadAllText(path);
        try{
            using(var document = JsonDocument.Parse(json)){
                // Any JSON object can be deserialized, so check that it is one of our files.
                if(document.RootElement.ValueKind != JsonValueKind.Object
                   || !document.RootElement.TryGetProperty(nameof(SettingsData.SettingsVersion), out _)
                   || (!document.RootElement.TryGetProperty(nameof(SettingsData.Profiles), out _)
                       && !ThreeFingerDragProfile.IsLegacySettings(json)))
                    throw new InvalidDataException("not a settings file");
            }

            var settings = SettingsData.FromJson(json);
            if(settings.SettingsVersion > SettingsData.CURRENT_SETTINGS_VERSION)
                throw new InvalidDataException($"settings version {settings.SettingsVersion} is not supported");
            Sanitize(settings);
            return settings;
        } catch(JsonException e){
            throw new InvalidDataException(e.Message, e);
        }
    }

    /// <summary>
    /// Replaces the values the settings pages would not accept, as the file can have been edited by hand.
    /// The limits are the ones of the input fields.
    /// </summary>
    private static void Sanitize(SettingsData settings){
        var defaults = new SettingsData();
        if(!Enum.IsDefined(settings.DetectionMode)) settings.DetectionMode = defaults.DetectionMode;
        settings.DetectionInterval = Math.Clamp(settings.DetectionInterval, 500, 10000);

        var ids = new HashSet<string>();
        foreach(var profile in settings.Profiles) Sanitize(profile, ids);
    }

    private static void Sanitize(ThreeFingerDragProfile profile, HashSet<string> ids){
        var defaults = new ThreeFingerDragProfile();
        if(string.IsNullOrWhiteSpace(profile.Id) || !ids.Add(profile.Id)){
            profile.Id = defaults.Id;
            ids.Add(profile.Id);
        }
        if(string.IsNullOrWhiteSpace(profile.Name)) profile.Name = defaults.Name;

        profile.AssociatedPrograms = (profile.AssociatedPrograms ?? new())
            .Where(p => !string.IsNullOrWhiteSpace(p)).ToList();

        if(!Enum.IsDefined(profile.ThreeFingerDragButton)) profile.ThreeFingerDragButton = defaults.ThreeFingerDragButton;
        profile.ThreeFingerDragReleaseDelay = Math.Clamp(profile.ThreeFingerDragReleaseDelay, 0, 2000);
        profile.ThreeFingerDragOneFingerMinSpeed = Math.Clamp(profile.ThreeFingerDragOneFingerMinSpeed, 0, 1000);
        profile.ThreeFingerDragCursorAveraging = Math.Clamp(profile.ThreeFingerDragCursorAveraging, 1, 10);
        profile.ThreeFingerDragMaxFingerMoveDistance = Math.Clamp(profile.ThreeFingerDragMaxFingerMoveDistance, 0, 10000);
        profile.ThreeFingerDragStartThreshold = Math.Clamp(profile.ThreeFingerDragStartThreshold, 0, 1000);
        profile.ThreeFingerDragStopThreshold =
            Math.Clamp(profile.ThreeFingerDragStopThreshold, 0, profile.ThreeFingerDragStartThreshold);

        profile.ThreeFingerDeviceDragCursorConfigs = (profile.ThreeFingerDeviceDragCursorConfigs ?? new())
            .Where(c => c.Value != null).ToDictionary(c => c.Key, c => c.Value);
        foreach(var config in profile.ThreeFingerDeviceDragCursorConfigs.Values){
            config.ThreeFingerDragCursorSpeed = Math.Clamp(config.ThreeFingerDragCursorSpeed, 0, 100000);
            config.ThreeFingerDragCursorAcceleration = Math.Clamp(config.ThreeFingerDragCursorAcceleration, 0, 1000);
            config.MinPressure = Math.Max(0, config.MinPressure);
        }
    }
}
