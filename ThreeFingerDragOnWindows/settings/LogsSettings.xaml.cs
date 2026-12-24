using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using Windows.ApplicationModel.DataTransfer;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.settings;

public class LogRow {
    public LogRow(LogEntry entry, bool split){
        Entry = entry;
        Split = split;
        LevelBrush = (Brush) Application.Current.Resources[entry.Level switch{
            LogLevel.Error => "SystemFillColorCriticalBrush",
            LogLevel.Warning => "SystemFillColorCautionBrush",
            _ => "TextFillColorSecondaryBrush"
        }];
    }

    public LogEntry Entry{ get; }
    public Brush LevelBrush{ get; }

    /// <summary>Whether a separator is drawn above the row.</summary>
    public bool Split{ get; }
}

public sealed partial class LogsSettings {
    private const int MaxRows = 3000; // The export is not limited by this.

    private readonly ObservableCollection<LogRow> _rows = new();
    private readonly DispatcherTimer _timer = new(){ Interval = TimeSpan.FromMilliseconds(250) };
    private long _lastSequence;
    private bool _pendingSplit;
    private string _exportedPath;

    public LogsSettings(){
        InitializeComponent();
        LogList.ItemsSource = _rows;
        RecordDebug.IsOn = App.SettingsData.RecordLogs;
        LevelFilter.SelectedIndex = (int) (App.SettingsData.RecordLogs ? LogLevel.Debug : LogLevel.Info);
        _timer.Tick += (_, _) => AppendNewEntries();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e){
        Reload();
        _timer.Start();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e) => _timer.Stop();

    private void Reload(){
        _rows.Clear();
        _lastSequence = 0;
        _pendingSplit = false;
        AppendNewEntries();
    }

    private void AppendNewEntries(){
        var entries = Logger.GetEntries(_lastSequence);
        if(entries.Count == 0) return;
        _lastSequence = entries[^1].Sequence;

        var level = (LogLevel) Math.Max(0, LevelFilter.SelectedIndex);
        var search = Search.Text;
        var added = false;
        foreach(var entry in entries){
            // Kept until a row is shown, as the first entry of a report can be filtered out by the search.
            _pendingSplit |= entry.StartsReport;
            if(entry.Level < level) continue;
            if(search.Length > 0 && !entry.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) continue;

            // Without the detailed entries there is nothing to group.
            _rows.Add(new LogRow(entry, _pendingSplit && level == LogLevel.Debug));
            _pendingSplit = false;
            added = true;
        }
        if(!added) return;

        while(_rows.Count > MaxRows) _rows.RemoveAt(0);

        if(Follow.IsChecked == true) LogList.ScrollIntoView(_rows[^1]);
    }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e){
        if(IsLoaded) Reload();
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e){
        if(IsLoaded) Reload();
    }

    private void RecordDebug_Toggled(object sender, RoutedEventArgs e){
        if(App.SettingsData.RecordLogs == RecordDebug.IsOn) return;
        App.SettingsData.RecordLogs = RecordDebug.IsOn;
        App.SettingsData.save();
        Logger.Info("Detailed input logs " + (RecordDebug.IsOn ? "enabled" : "disabled"));
        if(RecordDebug.IsOn) LevelFilter.SelectedIndex = (int) LogLevel.Debug;
    }

    /// <summary>Copies the selected lines, or all the shown ones when nothing is selected.</summary>
    private void Copy_Click(object sender, RoutedEventArgs e){
        var selected = LogList.SelectedItems.Cast<LogRow>().ToList();
        var rows = selected.Count > 0 ? selected.OrderBy(r => r.Entry.Sequence).ToList() : _rows.ToList();

        var data = new DataPackage();
        data.SetText(string.Join(Environment.NewLine,
            rows.Select(r => (r.Split ? Environment.NewLine : "") + r.Entry)));
        try{
            Clipboard.SetContent(data);
        } catch(Exception ex){
            // Another program can be holding the clipboard.
            Logger.Error($"Could not copy the logs: {ex.Message}");
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e){
        Logger.Clear();
        _rows.Clear();
    }

    private async void Export_Click(object sender, RoutedEventArgs e){
        try{
            _exportedPath = await LogExport.ExportAsync();
            ExportStatus.Severity = InfoBarSeverity.Success;
            ExportStatus.Message = Localization.Format("Logs_Exported", _exportedPath);
            ShowInFolder.Visibility = Visibility.Visible;
        } catch(Exception ex){
            Logger.Error($"Could not export the logs: {ex.Message}");
            ExportStatus.Severity = InfoBarSeverity.Error;
            ExportStatus.Message = Localization.Format("Logs_ExportFailed", ex.Message);
            ShowInFolder.Visibility = Visibility.Collapsed;
        }
        ExportStatus.IsOpen = true;
    }

    private void ShowInFolder_Click(object sender, RoutedEventArgs e){
        Process.Start("explorer.exe", $"/select,\"{_exportedPath}\"");
    }
}
