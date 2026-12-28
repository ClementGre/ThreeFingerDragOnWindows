using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Navigation;
using ThreeFingerDragOnWindows.settings.profiles;
using ThreeFingerDragOnWindows.touchpad;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.settings;

/// <summary>Edits the three finger drag settings of one profile, whether or not it is the applied one.</summary>
public sealed partial class ThreeFingerDragSettings : INotifyPropertyChanged{
    private ThreeFingerDragProfile _profile;

    public ThreeFingerDragProfile Profile => _profile;

    public ThreeFingerDragSettings(){
        InitializeComponent();
    }

    // Runs before the x:Bind bindings are first evaluated.
    protected override void OnNavigatedTo(NavigationEventArgs e){
        base.OnNavigatedTo(e);
        _profile = (ThreeFingerDragProfile) e.Parameter;
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e){
        base.OnNavigatedFrom(e);
        App.SettingsData.save();
    }

    private void OpenSettings(object sender, RoutedEventArgs e){
        _ = Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:devices-touchpad"));
    }


    public event PropertyChangedEventHandler PropertyChanged;

    private void OnPropertyChanged(string propertyName){
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }


    /// <summary>A NumberBox gives NaN when it is emptied: its previous value is shown again.</summary>
    private bool TryGetNumber(double value, string propertyName, out int number){
        number = double.IsNaN(value) ? 0 : (int) value;
        if(!double.IsNaN(value)) return true;
        OnPropertyChanged(propertyName);
        return false;
    }

    public bool EnabledProperty {
        get{ return _profile.ThreeFingerDrag; }
        set{ _profile.ThreeFingerDrag = value; }
    }

    public int ButtonTypeProperty {
        get{ return (int) _profile.ThreeFingerDragButton; }
        set{ _profile.ThreeFingerDragButton = (ThreeFingerDragProfile.ThreeFingerDragButtonType) value; }
    }

    public bool AllowReleaseAndRestartProperty {
        get{ return _profile.ThreeFingerDragAllowReleaseAndRestart; }
        set{ _profile.ThreeFingerDragAllowReleaseAndRestart = value; }
    }

    public double ReleaseDelayProperty {
        get{ return _profile.ThreeFingerDragReleaseDelay; }
        set{
            if(TryGetNumber(value, nameof(ReleaseDelayProperty), out var number)) _profile.ThreeFingerDragReleaseDelay = number;
        }
    }

    public bool AllowOneFingerProperty {
        get{ return _profile.ThreeFingerDragAllowOneFinger; }
        set{ _profile.ThreeFingerDragAllowOneFinger = value; }
    }

    public double OneFingerMinSpeedProperty {
        get{ return _profile.ThreeFingerDragOneFingerMinSpeed; }
        set{
            if(!TryGetNumber(value, nameof(OneFingerMinSpeedProperty), out var number)) return;
            if(_profile.ThreeFingerDragOneFingerMinSpeed != number){
                _profile.ThreeFingerDragOneFingerMinSpeed = number;
                OnPropertyChanged(nameof(OneFingerMinSpeedProperty));
            }
        }
    }
    
    public ObservableCollection<MouseSpeedSettings> MouseSpeedSettingItems =>
        new(TouchpadHelper.GetAllDeivceInfos().Select(device => new MouseSpeedSettings(_profile, device)));

    public double CursorAveragingProperty {
        get{ return _profile.ThreeFingerDragCursorAveraging; }
        set{
            if(!TryGetNumber(value, nameof(CursorAveragingProperty), out var number)) return;
            if(_profile.ThreeFingerDragCursorAveraging != number){
                _profile.ThreeFingerDragCursorAveraging = number;
            }
        }
    }

    public double StartDragThresholdProperty {
        get{ return _profile.ThreeFingerDragStartThreshold; }
        set{
            if(!TryGetNumber(value, nameof(StartDragThresholdProperty), out var number)) return;
            if(_profile.ThreeFingerDragStartThreshold != number){
                _profile.ThreeFingerDragStartThreshold = number;
                OnPropertyChanged(nameof(StartDragThresholdProperty));

                if(number < _profile.ThreeFingerDragStopThreshold){
                    _profile.ThreeFingerDragStopThreshold = number;
                    OnPropertyChanged(nameof(StopDragThresholdProperty));
                }
            }
        }
    }
    public double StopDragThresholdProperty {
        get{ return _profile.ThreeFingerDragStopThreshold; }
        set{
            if(!TryGetNumber(value, nameof(StopDragThresholdProperty), out var number)) return;
            if(_profile.ThreeFingerDragStopThreshold != number){
                _profile.ThreeFingerDragStopThreshold = number;
                OnPropertyChanged(nameof(StopDragThresholdProperty));

                if(number > _profile.ThreeFingerDragStartThreshold){
                    _profile.ThreeFingerDragStartThreshold = number;
                    OnPropertyChanged(nameof(StartDragThresholdProperty));
                }
            }
        }
    }
    public double MaxFingerMoveDistanceProperty {
        get{ return _profile.ThreeFingerDragMaxFingerMoveDistance; }
        set{
            if(!TryGetNumber(value, nameof(MaxFingerMoveDistanceProperty), out var number)) return;
            if(_profile.ThreeFingerDragMaxFingerMoveDistance != number){
                _profile.ThreeFingerDragMaxFingerMoveDistance = number;
                OnPropertyChanged(nameof(MaxFingerMoveDistanceProperty));
            }
        }
    }
}
