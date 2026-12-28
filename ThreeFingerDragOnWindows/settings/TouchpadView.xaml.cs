using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.touchpad;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.settings;

/// <summary>A drawing of the touchpad showing the fingers that are currently touching it.</summary>
public sealed partial class TouchpadView {
    private const double MaxSurfaceWidth = 640;
    private const double FingerSize = 36;
    private const double LabelWidth = 100;
    private const double LabelHeight = 18;
    private const double PressureHeight = 16;

    // The touchpad sends contacts about every 10ms while touched, and nothing once the fingers are lifted.
    private readonly DispatcherTimer _releaseTimer = new(){ Interval = TimeSpan.FromMilliseconds(150) };

    private readonly List<(Ellipse Circle, TextBlock Label, TextBlock Pressure)> _fingers = new();
    private int _minPressure;
    private TouchpadContact[] _contacts = Array.Empty<TouchpadContact>();
    private TouchpadDeviceInfo _device;

    // Used when the touchpad does not report its coordinate ranges: grows with the received contacts.
    private int _seenMaxX = 1600;
    private int _seenMaxY = 1000;

    private (TouchpadAxis, TouchpadAxis) _shownAxes;

    public TouchpadView(){
        InitializeComponent();
        _releaseTimer.Tick += (_, _) => {
            _releaseTimer.Stop();
            _contacts = Array.Empty<TouchpadContact>();
            DrawFingers();
        };
    }

    /// <summary>Sets the touchpad to draw, which gives the shape of the surface.</summary>
    public void SetDevice(TouchpadDeviceInfo device){
        if(device == null || device == _device) return;
        _device = device;
        Resize();
    }

    /// <summary>Contacts under the minimum pressure are greyed out.</summary>
    public void ShowContacts(TouchpadContact[] contacts, int minPressure){
        _contacts = contacts;
        _minPressure = minPressure;
        foreach(var contact in contacts){
            _seenMaxX = Math.Max(_seenMaxX, contact.X);
            _seenMaxY = Math.Max(_seenMaxY, contact.Y);
        }

        // The ranges can change while the touchpad is used, if they are estimated.
        if(_shownAxes != (AxisX, AxisY)) Resize();
        else DrawFingers();
        _releaseTimer.Stop();
        _releaseTimer.Start();
    }

    private TouchpadAxis AxisX => _device?.X ?? new TouchpadAxis(0, _seenMaxX, 0);
    private TouchpadAxis AxisY => _device?.Y ?? new TouchpadAxis(0, _seenMaxY, 0);

    private void Area_SizeChanged(object sender, SizeChangedEventArgs e) => Resize();

    private void View_Unloaded(object sender, RoutedEventArgs e) => _releaseTimer.Stop();

    private void Resize(){
        if(Area.ActualWidth <= 0 || Area.ActualHeight <= 0) return;
        var (x, y) = _shownAxes = (AxisX, AxisY);
        // The physical size gives the true shape: the two axes can have different resolutions.
        var ratio = x.LengthMm > 0 && y.LengthMm > 0
            ? y.LengthMm / x.LengthMm
            : (double) (y.Max - y.Min) / (x.Max - x.Min);

        var width = Math.Min(Math.Min(Area.ActualWidth, MaxSurfaceWidth), Area.ActualHeight / ratio);
        Surface.Width = width;
        Surface.Height = width * ratio;
        Fingers.Width = width - 2;
        Fingers.Height = Math.Max(0, width * ratio - 2);
        DrawFingers();
    }

    private void DrawFingers(){
        while(_fingers.Count < _contacts.Length) AddFinger();

        var (x, y) = (AxisX, AxisY);
        for(var i = 0; i < _fingers.Count; i++){
            var (circle, label, pressure) = _fingers[i];
            var visibility = i < _contacts.Length ? Visibility.Visible : Visibility.Collapsed;
            circle.Visibility = visibility;
            label.Visibility = visibility;
            pressure.Visibility = visibility;
            if(i >= _contacts.Length) continue;

            var contact = _contacts[i];
            var left = (double) (contact.X - x.Min) / (x.Max - x.Min) * Fingers.Width;
            var top = (double) (contact.Y - y.Min) / (y.Max - y.Min) * Fingers.Height;

            Canvas.SetLeft(circle, left - FingerSize / 2);
            Canvas.SetTop(circle, top - FingerSize / 2);

            // Empty when the touchpad does not report the pressure.
            pressure.Text = contact.Pressure?.ToString() ?? "";
            Canvas.SetLeft(pressure, left - FingerSize / 2);
            Canvas.SetTop(pressure, top - PressureHeight / 2);

            var isTooLight = !contact.IsPalm && !contact.IsPressed(_minPressure);
            circle.Fill = GetBrush(contact.IsPalm ? "SystemFillColorCriticalBrush"
                : isTooLight ? "ControlStrongFillColorDisabledBrush"
                : "AccentFillColorDefaultBrush");
            pressure.Foreground = GetBrush(isTooLight ? "TextFillColorPrimaryBrush" : "TextOnAccentFillColorPrimaryBrush");
            label.Text = contact.IsPalm ? Localization.Get("Touchpad_Palm") : $"{contact.X}, {contact.Y}";
            // Above the finger, or below it near the top edge. Kept inside the surface.
            var labelTop = top - FingerSize / 2 - LabelHeight;
            if(labelTop < 0) labelTop = top + FingerSize / 2;
            Canvas.SetLeft(label, Math.Clamp(left - LabelWidth / 2, 0, Math.Max(0, Fingers.Width - LabelWidth)));
            Canvas.SetTop(label, labelTop);
        }
    }

    private static Brush GetBrush(string key) => (Brush) Application.Current.Resources[key];

    private void AddFinger(){
        var circle = new Ellipse{
            Width = FingerSize,
            Height = FingerSize,
            Opacity = 0.8
        };
        var label = new TextBlock{
            Width = LabelWidth,
            FontSize = 12,
            TextAlignment = TextAlignment.Center
        };
        var pressure = new TextBlock{
            Width = FingerSize,
            Height = PressureHeight,
            FontSize = 11,
            TextAlignment = TextAlignment.Center
        };
        Fingers.Children.Add(circle);
        Fingers.Children.Add(label);
        Fingers.Children.Add(pressure);
        _fingers.Add((circle, label, pressure));
    }
}
