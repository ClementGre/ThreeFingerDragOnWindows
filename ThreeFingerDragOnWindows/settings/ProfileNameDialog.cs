using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ThreeFingerDragOnWindows.settings.profiles;
using ThreeFingerDragOnWindows.utils;
using WinUICommunity;

namespace ThreeFingerDragOnWindows.settings;

internal static class ProfileNameDialog{
    /// <summary>Asks for a profile name not used by another profile. Returns null if cancelled.</summary>
    public static async Task<string> Show(XamlRoot xamlRoot, string title, string action, string suggestion, ThreeFingerDragProfile renamed = null){
        var textBox = new TextBox{ Text = suggestion };
        textBox.Loaded += (_, _) => textBox.SelectAll();
        var error = new TextBlock{ Text = Localization.Get("Profile_NameTaken") };
        var dialog = new ContentDialog{
            XamlRoot = xamlRoot,
            Title = title,
            Content = new StackPanel{ Spacing = 8, Children = { textBox, error } },
            PrimaryButtonText = action,
            CloseButtonText = Localization.Get("Profile_Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        void Validate(){
            var name = textBox.Text.Trim();
            var taken = App.SettingsData.Profiles.Any(p =>
                p != renamed && string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
            error.Visibility = taken ? Visibility.Visible : Visibility.Collapsed;
            dialog.IsPrimaryButtonEnabled = name.Length > 0 && !taken;
        }

        textBox.TextChanged += (_, _) => Validate();
        Validate();

        return await dialog.ShowAsyncDraggable() == ContentDialogResult.Primary ? textBox.Text.Trim() : null;
    }
}
