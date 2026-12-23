using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace ThreeFingerDragOnWindows.utils;

public static class ProcessUtils{
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    public static uint GetWindowProcessId(IntPtr window){
        GetWindowThreadProcessId(window, out var processId);
        return processId;
    }

    /// <summary>
    /// Path of the program owning a window, or null. Also works for programs running as administrator.
    /// </summary>
    public static string GetWindowProgramPath(IntPtr window){
        var processId = GetWindowProcessId(window);
        var path = GetProgramPath(processId);
        if(!"ApplicationFrameHost.exe".Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)) return path;

        // Store apps are hosted in a frame window: the app itself owns one of its child windows.
        EnumChildWindows(window, (child, _) => {
            var childProcessId = GetWindowProcessId(child);
            if(childProcessId == processId) return true;
            path = GetProgramPath(childProcessId) ?? path;
            return false;
        }, IntPtr.Zero);
        return path;
    }

    private static string GetProgramPath(uint processId){
        var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if(process == IntPtr.Zero) return null;
        try{
            var path = new StringBuilder(32768);
            var size = (uint) path.Capacity;
            return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : null;
        } finally{
            CloseHandle(process);
        }
    }

    /// <summary>Paths of the programs that currently have a window, sorted by program name.</summary>
    public static List<string> GetRunningPrograms(){
        var programs = new List<string>();
        foreach(var process in Process.GetProcesses()){
            using(process){
                if(process.Id == Environment.ProcessId || process.MainWindowHandle == IntPtr.Zero
                   || string.IsNullOrEmpty(process.MainWindowTitle)) continue;
                var path = GetWindowProgramPath(process.MainWindowHandle);
                if(path != null) programs.Add(path);
            }
        }

        return programs.Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
