using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace ThreeFingerDragOnWindows.utils;

/// <summary>Writes the log file users attach to their issues.</summary>
public static class LogExport{
    /// <returns>The path of the written file, in the Downloads folder.</returns>
    public static async Task<string> ExportAsync(){
        var path = Path.Combine(KnownFolders.GetPath(KnownFolder.Downloads),
            $"ThreeFingerDragOnWindows_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log");
        await Logger.ExportLogsAsync(path, BuildHeader());
        return path;
    }

    /// <summary>The context needed to read the logs. Program paths are left out on purpose.</summary>
    private static string BuildHeader(){
        var settings = App.SettingsData;
        var header = new StringBuilder();
        header.AppendLine("ThreeFingerDragOnWindows log");
        header.AppendLine($"Exported:      {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
        header.AppendLine($"App version:   {Assembly.GetExecutingAssembly().GetName().Version}");
        header.AppendLine($"Windows:       {Environment.OSVersion.Version} ({RuntimeInformation.OSArchitecture})");
        header.AppendLine($"Administrator: {Utils.IsAppRunningAsAdministrator()}");
        header.AppendLine($"Detailed logs: {settings.RecordLogs}");

        header.AppendLine();
        header.AppendLine("Touchpads");
        var devices = TouchpadHelper.GetAllDeivceInfos();
        if(devices.Count == 0) header.AppendLine("  none detected");
        foreach(var device in devices){
            header.AppendLine($"  {device}  {device.DescribeSize()}, {device.DescribeContactData()}");
        }

        var profile = settings.ActiveProfile;
        header.AppendLine();
        header.AppendLine($"Active profile: {profile.Name} ({settings.Profiles.Count} in total)");
        header.AppendLine($"  Three finger drag: {profile.ThreeFingerDrag}, button: {profile.ThreeFingerDragButton}");
        header.AppendLine($"  Release and restart: {profile.ThreeFingerDragAllowReleaseAndRestart}, delay: {profile.ThreeFingerDragReleaseDelay} ms");
        header.AppendLine($"  Continue with one finger: {profile.ThreeFingerDragAllowOneFinger}, minimum speed: {profile.ThreeFingerDragOneFingerMinSpeed} px/s");
        header.AppendLine($"  Start threshold: {profile.ThreeFingerDragStartThreshold}, stop threshold: {profile.ThreeFingerDragStopThreshold}");
        header.AppendLine($"  Max finger move: {profile.ThreeFingerDragMaxFingerMoveDistance}, averaging: {profile.ThreeFingerDragCursorAveraging}");
        foreach(var device in devices){
            var cursor = profile.GetCursorConfig(device);
            header.AppendLine($"  Cursor for {device.deviceId}: move {cursor.ThreeFingerDragCursorMove}, " +
                              $"speed {cursor.ThreeFingerDragCursorSpeed}, acceleration {cursor.ThreeFingerDragCursorAcceleration}, minimum pressure {cursor.MinPressure}");
        }

        return header.ToString().TrimEnd();
    }
}
