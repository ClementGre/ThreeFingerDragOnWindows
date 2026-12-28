using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace ThreeFingerDragOnWindows.utils;

public enum LogLevel{
    Debug,
    Info,
    Warning,
    Error
}

/// <param name="StartsReport">Whether the entry is the first one about a new touchpad report.</param>
public record LogEntry(long Sequence, DateTime Time, LogLevel Level, string Source, string Message,
    bool StartsReport = false){
    public string TimeText => Time.ToString("HH:mm:ss.fff");
    public string LevelText => Level.ToString().ToUpperInvariant();

    public override string ToString(){
        // Continuation lines (stack traces) are indented to stay attached to their entry.
        var message = Message.ReplaceLineEndings(Environment.NewLine + "    ");
        return $"{Time:yyyy-MM-dd HH:mm:ss.fff}  {LevelText,-7}  {Source,-20}  {message}";
    }
}

/// <summary>
/// Keeps the logs in memory. Events (Info and above) are always recorded. Debug entries, which
/// describe every touchpad input, are only recorded when the user enables them. They have their own
/// buffer so that they never push the events out.
/// </summary>
public static class Logger{
    private const int MaxEventCount = 2000;
    private const int MaxDebugCount = 10000;

    private static readonly object _lock = new();
    private static readonly Queue<LogEntry> _events = new();
    private static readonly Queue<LogEntry> _debug = new();
    private static long _sequence;
    private static readonly string _userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static bool RecordsDebug => App.SettingsData?.RecordLogs ?? false;

    public static void Debug(string message, [CallerFilePath] string file = ""){
        System.Diagnostics.Debug.WriteLine(message);
        if(RecordsDebug) Add(LogLevel.Debug, message, file);
    }

    /// <summary>A Debug entry which starts a group: the following ones are about the same touchpad report.</summary>
    public static void Report(string message, [CallerFilePath] string file = ""){
        System.Diagnostics.Debug.WriteLine(message);
        if(RecordsDebug) Add(LogLevel.Debug, message, file, true);
    }

    public static void Info(string message, [CallerFilePath] string file = "") => Write(LogLevel.Info, message, file);
    public static void Log(string message, [CallerFilePath] string file = "") => Write(LogLevel.Info, message, file);
    public static void Warning(string message, [CallerFilePath] string file = "") => Write(LogLevel.Warning, message, file);
    public static void Error(string message, [CallerFilePath] string file = "") => Write(LogLevel.Error, message, file);

    private static void Write(LogLevel level, string message, string file){
        System.Diagnostics.Debug.WriteLine(message);
        Add(level, message, file);
    }

    private static void Add(LogLevel level, string message, string file, bool startsReport = false){
        // "C:\...\TouchpadHelper.cs" or "...\HandlerWindow.xaml.cs" -> the class name
        var source = Path.GetFileName(file).Split('.')[0];
        // Paths are logged in a few places: keep the Windows user name out of the logs, which are meant to be shared.
        if(_userProfile.Length > 0) message = message.Replace(_userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        lock(_lock){
            var buffer = level == LogLevel.Debug ? _debug : _events;
            if(buffer.Count >= (level == LogLevel.Debug ? MaxDebugCount : MaxEventCount)) buffer.Dequeue();
            buffer.Enqueue(new LogEntry(++_sequence, DateTime.Now, level, source, message, startsReport));
        }
    }

    /// <summary>The entries recorded after the given sequence number, oldest first.</summary>
    public static List<LogEntry> GetEntries(long afterSequence = 0){
        lock(_lock){
            return _events.Concat(_debug)
                .Where(e => e.Sequence > afterSequence)
                .OrderBy(e => e.Sequence)
                .ToList();
        }
    }

    public static void Clear(){
        lock(_lock){
            _events.Clear();
            _debug.Clear();
        }
    }

    public static Task ExportLogsAsync(string path, string header){
        var lines = new[]{ header, "" }.Concat(GetEntries().Select(e =>
            (e.StartsReport ? Environment.NewLine : "") + e));
        return File.WriteAllLinesAsync(path, lines);
    }
}
