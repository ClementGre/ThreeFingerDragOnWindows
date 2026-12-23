using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Navigation;
using ThreeFingerDragOnWindows.settings.profiles;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.settings;

public sealed partial class ProfilesSettings{
    public ProfilesSettings(){
        InitializeComponent();
        ShowProfiles();
    }

    private IEnumerable<ProfileCard> ProfileCards => Cards.Children.OfType<ProfileCard>();

    protected override void OnNavigatedTo(NavigationEventArgs e){
        base.OnNavigatedTo(e);
        App.SettingsData.ProfilesChanged += ShowProfiles;
        App.SettingsData.ActiveProfileChanged += UpdateStatus;
        App.SettingsData.AssociationsChanged += UpdateStatus;
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e){
        base.OnNavigatedFrom(e);
        App.SettingsData.ProfilesChanged -= ShowProfiles;
        App.SettingsData.ActiveProfileChanged -= UpdateStatus;
        App.SettingsData.AssociationsChanged -= UpdateStatus;
    }

    private void ShowProfiles(){
        // Keep the cards open or closed as they were. New profiles start open.
        var expanded = ProfileCards.ToDictionary(card => card.Profile, card => card.IsExpanded);
        var firstDisplay = expanded.Count == 0;

        Cards.Children.Clear();
        foreach(var profile in App.SettingsData.Profiles){
            Cards.Children.Add(new ProfileCard(profile){
                IsExpanded = expanded.TryGetValue(profile, out var wasExpanded)
                    ? wasExpanded
                    : !firstDisplay || profile == App.SettingsData.ActiveProfile
            });
        }
    }

    private void UpdateStatus(){
        foreach(var card in ProfileCards) card.UpdateStatus();
    }

    private async void NewProfile_Click(object sender, RoutedEventArgs e){
        var name = await ProfileNameDialog.Show(XamlRoot, Localization.Get("Profile_CreateTitle"),
            Localization.Get("Profile_Create"), Localization.Get("Profile_NewName"));
        if(name != null) App.SettingsData.AddProfile(new ThreeFingerDragProfile{ Name = name });
    }
}
