using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ThreeFingerDragOnWindows.settings.profiles;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.touchpad;

public class MouseSpeedSettings : INotifyPropertyChanged
{
    private bool _cursorMoveProperty;
    private float _cursorSpeedProperty;
    private float _cursorAccelerationProperty;
    private readonly ThreeFingerDragProfile _profile;
    public TouchpadDeviceInfo TouchpadDevice { get; set; }
    public string Header { get; }
    
    public MouseSpeedSettings(ThreeFingerDragProfile profile, TouchpadDeviceInfo device)
    {
        _profile = profile;
        TouchpadDevice = device;
        Header = Localization.Format("ThreeFingerDrag_CursorMoveHeader", TouchpadDevice);

        var config = profile.GetCursorConfig(device);
        _cursorMoveProperty = config.ThreeFingerDragCursorMove;
        _cursorSpeedProperty = config.ThreeFingerDragCursorSpeed;
        _cursorAccelerationProperty = config.ThreeFingerDragCursorAcceleration;
    }

    private void UpdateDragConfig()
    {
        _profile.ThreeFingerDeviceDragCursorConfigs[TouchpadDevice.deviceId] = new ThreeFingerDragProfile.ThreeFingerDragConfig
        {
            ThreeFingerDragCursorMove = _cursorMoveProperty,
            ThreeFingerDragCursorSpeed = _cursorSpeedProperty,
            ThreeFingerDragCursorAcceleration = _cursorAccelerationProperty,
            IsSpeedNormalized = true
        };
    }

    public bool CursorMoveProperty
    {
        get => _cursorMoveProperty;
        set
        {
            if (_cursorMoveProperty != value)
            {
                _cursorMoveProperty = value;
                
                OnPropertyChanged(nameof(CursorMoveProperty));
            }
            
        }
    }

    public float CursorSpeedProperty
    {
        get => _cursorSpeedProperty;
        set
        {
            if (_cursorSpeedProperty != value)
            {
                _cursorSpeedProperty = value;
                OnPropertyChanged(nameof(CursorSpeedProperty));
            }
        }
    }

    public float CursorAccelerationProperty
    {
        get => _cursorAccelerationProperty;
        set
        {
            if (_cursorAccelerationProperty != value)
            {
                _cursorAccelerationProperty = value; 
                OnPropertyChanged(nameof(CursorAccelerationProperty));
            }
            
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    
    private void OnPropertyChanged(string propertyName){
        UpdateDragConfig();
        
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}