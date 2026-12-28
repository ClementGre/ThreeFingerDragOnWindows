using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ThreeFingerDragOnWindows.touchpad;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.settings.profiles;

/// <summary>
/// A set of three finger drag settings. Property names match the ones preferences.json used before
/// profiles existed, so that old settings can be read directly into a profile.
/// </summary>
public class ThreeFingerDragProfile{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Default";

    // Smart profile switching
    public bool SmartSwitchingEnabled { get; set; } = false;
    public List<string> AssociatedPrograms { get; set; } = new();

    // Three finger drag settings
    public bool ThreeFingerDrag { get; set; } = true;

    public enum ThreeFingerDragButtonType{
        NONE,
        PRIMARY,
        SECONDARY,
        MIDDLE,
    }

    public ThreeFingerDragButtonType ThreeFingerDragButton { get; set; } = ThreeFingerDragButtonType.PRIMARY;
    public bool ThreeFingerDragAllowReleaseAndRestart { get; set; } = true;
    public int ThreeFingerDragReleaseDelay { get; set; } = 500;

    // Continuing the drag with one finger, if the cursor was moving at this speed (px/s) when the others were lifted
    public bool ThreeFingerDragAllowOneFinger { get; set; } = false;
    public int ThreeFingerDragOneFingerMinSpeed { get; set; } = 100;

    public class ThreeFingerDragConfig{
        public bool ThreeFingerDragCursorMove { get; set; } = true;
        public float ThreeFingerDragCursorSpeed { get; set; } = 30;
        public float ThreeFingerDragCursorAcceleration { get; set; } = 10;

        /// <summary>
        /// Pressure a finger needs to start a drag and to move the cursor. 0 for no minimum.
        /// Per touchpad, as the pressure has no standard unit.
        /// </summary>
        public int MinPressure { get; set; }

        /// <summary>
        /// Whether the speed is independent of the touchpad resolution. False for the settings saved
        /// before it was, which are converted when their touchpad is detected.
        /// </summary>
        public bool IsSpeedNormalized { get; set; }
    }

    // Cursor movement settings, per touchpad device id
    public Dictionary<string, ThreeFingerDragConfig> ThreeFingerDeviceDragCursorConfigs { get; set; } = new();

    public int ThreeFingerDragCursorAveraging { get; set; } = 1;
    public int ThreeFingerDragMaxFingerMoveDistance { get; set; } = 0;
    public int ThreeFingerDragStartThreshold { get; set; } = 100;
    public int ThreeFingerDragStopThreshold { get; set; } = 10;

    public ThreeFingerDragConfig GetCursorConfig(TouchpadDeviceInfo device){
        if(device?.deviceId == null || !ThreeFingerDeviceDragCursorConfigs.TryGetValue(device.deviceId, out var config))
            return new ThreeFingerDragConfig{ IsSpeedNormalized = true };

        // The resolution is needed to convert: wait for it to be known.
        if(!config.IsSpeedNormalized && device.X != null){
            // Dividing by the factor keeps the cursor moving at the same speed as before.
            var speed = MathF.Max(1, MathF.Round(config.ThreeFingerDragCursorSpeed / device.SpeedFactor));
            Logger.Info($"Profile {Name}: cursor speed converted from {config.ThreeFingerDragCursorSpeed} to {speed}");
            config.ThreeFingerDragCursorSpeed = speed;
            config.IsSpeedNormalized = true;
        }

        return config;
    }

    public bool IsAssociatedWith(string programPath){
        return SmartSwitchingEnabled && programPath != null
            && AssociatedPrograms.Any(p => IsSameProgram(p, programPath));
    }

    /// <summary>
    /// Compares two program paths without their version numbers: the folder of some programs contains their version,
    /// such as the Store apps, and changes with each update.
    /// </summary>
    public static bool IsSameProgram(string path, string otherPath){
        return string.Equals(WithoutVersions(path), WithoutVersions(otherPath), StringComparison.OrdinalIgnoreCase);
    }

    private static string WithoutVersions(string path) => VersionRegex.Replace(path, "*");

    // At least two numbers separated by dots, such as 1.0.9164
    private static readonly Regex VersionRegex = new(@"\d+(\.\d+)+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Copies every setting. Program associations are copied too.</summary>
    public ThreeFingerDragProfile Duplicate(string name){
        var copy = JsonSerializer.Deserialize<ThreeFingerDragProfile>(JsonSerializer.Serialize(this))!;
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = name;
        return copy;
    }

    /// <summary>Whether a preferences.json was written before profiles existed.</summary>
    public static bool IsLegacySettings(string json){
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty(nameof(ThreeFingerDrag), out _);
    }

    /// <summary>Reads the settings of a preferences.json written before profiles existed.</summary>
    public static ThreeFingerDragProfile FromLegacySettings(string json){
        var profile = JsonSerializer.Deserialize<ThreeFingerDragProfile>(json) ?? new ThreeFingerDragProfile();
        profile.ThreeFingerDeviceDragCursorConfigs ??= new();
        profile.AssociatedPrograms ??= new();
        return profile;
    }

    /// <summary>
    /// The profile to use while the given program is in the foreground. When several profiles list it,
    /// the default profile wins, then the first one. When none does, the default profile is used.
    /// </summary>
    public static ThreeFingerDragProfile Resolve(IReadOnlyList<ThreeFingerDragProfile> profiles,
        ThreeFingerDragProfile defaultProfile, string programPath){
        if(defaultProfile.IsAssociatedWith(programPath)) return defaultProfile;
        return profiles.FirstOrDefault(p => p.IsAssociatedWith(programPath)) ?? defaultProfile;
    }
}
