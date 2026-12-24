using System;
using Microsoft.Windows.ApplicationModel.Resources;
// Use Windows.Globalization directly because Microsoft.Windows.Globalization rejects "" when clearing the override (WindowsAppSDK #5335).
using Windows.Globalization;

namespace ThreeFingerDragOnWindows.utils;

internal static class Localization {
    private static readonly Lazy<ResourceManager> Manager = new(() => new ResourceManager());
    private static ResourceMap _resourcesMap;
    private static ResourceContext _resourceContext;

    public static string ActiveLanguage { get; private set; } = string.Empty;

    public static void ApplyLanguage(string language) {
        var normalized = NormalizeLanguage(language);
        ActiveLanguage = normalized;
        SetStartupLanguage(normalized);

        try {
            var context = Manager.Value.CreateResourceContext();
            if (!string.IsNullOrEmpty(normalized)) {
                context.QualifierValues["Language"] = normalized;
            }
            _resourceContext = context;
        } catch (Exception ex) {
            Logger.Error($"Failed to create ResourceContext for '{normalized}': {ex}");
            _resourceContext = null;
        }
    }

    public static void SetStartupLanguage(string language) {
        var normalized = NormalizeLanguage(language);
        try {
            ApplicationLanguages.PrimaryLanguageOverride = normalized;
        } catch (Exception ex) {
            Logger.Error($"Failed to set PrimaryLanguageOverride to '{normalized}': {ex}");
        }
    }

    public static string Get(string key) {
        try {
            _resourcesMap ??= Manager.Value.MainResourceMap.GetSubtree("Resources");
            var candidate = _resourceContext != null
                ? _resourcesMap.TryGetValue(key, _resourceContext)
                : _resourcesMap.TryGetValue(key);

            if (candidate != null && !string.IsNullOrEmpty(candidate.ValueAsString)) {
                return candidate.ValueAsString;
            }
        } catch (Exception ex) {
            Logger.Error($"Failed to load localized string '{key}': {ex}");
        }

        return key;
    }

    public static string Format(string key, params object[] args) {
        return string.Format(Get(key), args);
    }

    private static string NormalizeLanguage(string language) {
        return string.IsNullOrWhiteSpace(language) ? string.Empty : language.Trim();
    }
}
