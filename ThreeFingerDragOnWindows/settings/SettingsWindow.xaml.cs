using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Windows.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ThreeFingerDragOnWindows.settings.profiles;
using ThreeFingerDragOnWindows.utils;
using Windows.ApplicationModel;
using Windows.Foundation.Metadata;
using System.Reflection;
using ThreeFingerDragEngine.utils;

namespace ThreeFingerDragOnWindows.settings;

public sealed partial class SettingsWindow {
    private readonly App _app;

    /*private void NumberValidationTextBox(object sender, TextCompositionEventArgs e)
    {
        var regex = new Regex("[^0-9]+");
        e.Handled = regex.IsMatch(e.Text);
    }*/

    public SettingsWindow(App app, bool openOtherSettings){
        _app = app;
        Logger.Log("Starting SettingsWindow...");


        InitializeComponent();
        Title = Localization.Get("AppDisplayName");
        TitleBarText.Text = Title;
        AppWindow.Resize(new SizeInt32(1700, 1000));

        ExtendsContentIntoTitleBar = true; // enable custom titlebar
        SetTitleBar(TitleBar); // set TitleBar element as titlebar

        ShowProfileItems();
        App.SettingsData.ProfilesChanged += ShowProfileItems;
        App.SettingsData.ActiveProfileChanged += ShowAppliedProfile;

        NavigationView.SelectedItem = openOtherSettings ? OtherSettings : Touchpad;
    }


    private void NavigationView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs e){
        if(e.SelectedItem.Equals(Touchpad)){
            sender.Header = Touchpad.Content;
            ContentFrame.Navigate(typeof(TouchpadSettings));

        } else if(e.SelectedItem.Equals(Profiles)){
            sender.Header = Profiles.Content;
            ContentFrame.Navigate(typeof(ProfilesSettings));

        } else if((e.SelectedItem as NavigationViewItem)?.Tag is ThreeFingerDragProfile profile){
            sender.Header = $"{ThreeFingerDragHeader.Content} · {Localization.Format("Profile_ConfigName", profile.Name)}";
            ContentFrame.Navigate(typeof(ThreeFingerDragSettings), profile);

        } else if(e.SelectedItem.Equals(OtherSettings)){
            sender.Header = OtherSettings.Content;
            ContentFrame.Navigate(typeof(OtherSettings));

        } else if(e.SelectedItem.Equals(Logs)){
            sender.Header = Logs.Content;
            ContentFrame.Navigate(typeof(LogsSettings));
        }
    }


    ////////// Profile items //////////

    /// <summary>
    /// Moves a section title to the bottom of its row, to separate it from the items above.
    /// The WinUI template centers it and offers no property to change that.
    /// </summary>
    private void SectionHeader_Loaded(object sender, RoutedEventArgs e){
        if(FindTextBlock((DependencyObject) sender) is not { } title) return;
        title.VerticalAlignment = VerticalAlignment.Bottom;
        title.Margin = new Thickness(0, 0, 0, 4);
    }

    private static TextBlock FindTextBlock(DependencyObject parent){
        for(var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++){
            var child = VisualTreeHelper.GetChild(parent, i);
            if((child as TextBlock ?? FindTextBlock(child)) is { } found) return found;
        }

        return null;
    }

    private void ShowProfileItems(){
        var firstProfileItem = NavigationView.MenuItems.IndexOf(ThreeFingerDragHeader) + 1;
        while(NavigationView.MenuItems.Count > firstProfileItem) NavigationView.MenuItems.RemoveAt(firstProfileItem);

        foreach(var profile in App.SettingsData.Profiles){
            NavigationView.MenuItems.Add(new NavigationViewItem{
                Content = Localization.Format("Profile_ConfigName", profile.Name),
                Tag = profile,
                Icon = new FontIcon{ Glyph = "\uE759" }
            });
        }

        ShowAppliedProfile();
    }

    /// <summary>Puts a check mark on the profile currently applied.</summary>
    private void ShowAppliedProfile(){
        foreach(var item in NavigationView.MenuItems.OfType<NavigationViewItem>()){
            if(item.Tag is not ThreeFingerDragProfile profile) continue;
            var applied = profile == App.SettingsData.ActiveProfile;
            item.InfoBadge = applied ? new InfoBadge{ IconSource = new FontIconSource{ Glyph = "\uE73E" } } : null;
            ToolTipService.SetToolTip(item, applied ? Localization.Get("Profile_StatusActive") : null);
        }
    }


    ////////// Close & quit //////////

    private void CloseButton_Click(object sender, RoutedEventArgs e){
        Close();
    }

    private void QuitButton_Click(object sender, RoutedEventArgs e){
        Logger.Log("Quitting SettingsWindow...");
        _app.Quit();
    }

    private void Window_Closed(object sender, WindowEventArgs e){
        Logger.Log("Hiding SettingsWindow, saving data...");
        App.SettingsData.save();
        App.SettingsData.ProfilesChanged -= ShowProfileItems;
        App.SettingsData.ActiveProfileChanged -= ShowAppliedProfile;

        // Navigate to another page, so the "OnNavigatedFrom()" of OtherSettings gets called (for the timer).
        ContentFrame.Navigate(typeof(TouchpadSettings));

        _app.OnClosePrefsWindow();
    }

    private int _inputCount;
    private long _lastContact;
    private long _lastEventSpeed;
    public void OnTouchpadContact(IntPtr currentDevice, TouchpadContact[] contacts){
        _inputCount++;

        // Event speed is an average over 20 inputs calls (usually about 200 ms)
        if(_inputCount >= 20){
            _inputCount = 0;
            _lastEventSpeed = (Ctms() - _lastContact) / 20;
            _lastContact = Ctms();
        }
        Page currentPage = ContentFrame.Content as Page;
        if(currentPage is TouchpadSettings touchpadSettings){
            touchpadSettings.ShowContacts(TouchpadHelper.GetDeivceInfo(currentDevice), contacts, _lastEventSpeed);
        }
    }
    public void OnTouchpadInitialized(){
        Page currentPage = ContentFrame.Content as Page;
        if(currentPage is TouchpadSettings touchpadSettings){
            touchpadSettings.OnTouchpadInitialized();
        } else if(currentPage is ThreeFingerDragSettings threeFingerDragSettings){
            // Rebuild the page, which lists the connected touchpads.
            ContentFrame.Navigate(typeof(ThreeFingerDragSettings), threeFingerDragSettings.Profile);
        }
    }

    private long Ctms(){
        return new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
    }
}
