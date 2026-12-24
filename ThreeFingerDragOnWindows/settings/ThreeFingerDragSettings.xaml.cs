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

    public int ReleaseDelayProperty {
        get{ return _profile.ThreeFingerDragReleaseDelay; }
        set{ _profile.ThreeFingerDragReleaseDelay = value; }
    }

    public bool AllowOneFingerProperty {
        get{ return _profile.ThreeFingerDragAllowOneFinger; }
        set{ _profile.ThreeFingerDragAllowOneFinger = value; }
    }

    public int OneFingerMinSpeedProperty {
        get{ return _profile.ThreeFingerDragOneFingerMinSpeed; }
        set{
            if(_profile.ThreeFingerDragOneFingerMinSpeed != value){
                _profile.ThreeFingerDragOneFingerMinSpeed = value;
                OnPropertyChanged(nameof(OneFingerMinSpeedProperty));
            }
        }
    }
    
    public ObservableCollection<MouseSpeedSettings> MouseSpeedSettingItems =>
        new(TouchpadHelper.GetAllDeivceInfos().Select(device => new MouseSpeedSettings(_profile, device)));

    public int CursorAveragingProperty {
        get{ return _profile.ThreeFingerDragCursorAveraging; }
        set{
            if(_profile.ThreeFingerDragCursorAveraging != value){
                _profile.ThreeFingerDragCursorAveraging = value;
            }
        }
    }

    public int StartDragThresholdProperty {
        get{ return _profile.ThreeFingerDragStartThreshold; }
        set{
            if(_profile.ThreeFingerDragStartThreshold != value){
                _profile.ThreeFingerDragStartThreshold = value;
                OnPropertyChanged(nameof(StartDragThresholdProperty));

                if(value < _profile.ThreeFingerDragStopThreshold){
                    _profile.ThreeFingerDragStopThreshold = value;
                    OnPropertyChanged(nameof(StopDragThresholdProperty));
                }
            }
        }
    }
    public int StopDragThresholdProperty {
        get{ return _profile.ThreeFingerDragStopThreshold; }
        set{
            if(_profile.ThreeFingerDragStopThreshold != value){
                _profile.ThreeFingerDragStopThreshold = value;
                OnPropertyChanged(nameof(StopDragThresholdProperty));

                if(value > _profile.ThreeFingerDragStartThreshold){
                    _profile.ThreeFingerDragStartThreshold = value;
                    OnPropertyChanged(nameof(StartDragThresholdProperty));
                }
            }
        }
    }
    public int MaxFingerMoveDistanceProperty {
        get{ return _profile.ThreeFingerDragMaxFingerMoveDistance; }
        set{
            if(_profile.ThreeFingerDragMaxFingerMoveDistance != value){
                _profile.ThreeFingerDragMaxFingerMoveDistance = value;
                OnPropertyChanged(nameof(MaxFingerMoveDistanceProperty));
            }
        }
    }
}
