using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using ThreeFingerDragOnWindows.utils;

namespace ThreeFingerDragOnWindows.touchpad;

/// <summary>
/// Tells when a key is pressed in any application, only between Start and Stop. The keys are not stored nor logged.
/// Uses raw input rather than a keyboard hook, as a hook would delay every key press.
/// </summary>
public class KeyPressListener{
    // Keys used during a drag: Escape cancels it, Shift changes the drop action, and the others switch windows.
    private static readonly HashSet<int> IgnoredKeys = [
        0x09, // Tab
        0x10, 0xA0, 0xA1, // Shift
        0x12, 0xA4, 0xA5, // Alt
        0x1B, // Escape
        0x5B, 0x5C, // Windows
        0xFF // Not a key: part of an escape sequence
    ];

    private readonly IntPtr _hwnd;
    private readonly object _lock = new();
    private readonly HashSet<int> _heldKeys = new(); // Held keys send repeated presses

    public KeyPressListener(IntPtr hwnd){
        _hwnd = hwnd;
    }

    public void Start(){
        lock(_lock){
            _heldKeys.Clear();
            for(int key = 1; key < 0xFF; key++){
                if((GetAsyncKeyState(key) & 0x8000) != 0) _heldKeys.Add(key);
            }
        }

        Register(RIDEV_INPUTSINK, _hwnd);
    }

    public void Stop() => Register(RIDEV_REMOVE, IntPtr.Zero);

    /// <summary>Reads a WM_INPUT message.</summary>
    /// <param name="isKeyPress">Whether a key that is not ignored has just been pressed</param>
    /// <returns>False if the message does not come from a keyboard</returns>
    public bool TryRead(IntPtr lParam, out bool isKeyPress){
        isKeyPress = false;

        var headerSize = (uint) Marshal.SizeOf<RawInputHeader>();
        var size = headerSize;
        if(GetRawInputData(lParam, RID_HEADER, out RawInputHeader header, ref size, headerSize) != headerSize
           || header.Type != RIM_TYPEKEYBOARD) return false;

        size = (uint) Marshal.SizeOf<RawKeyboardInput>();
        if(GetRawInputData(lParam, RID_INPUT, out RawKeyboardInput input, ref size, headerSize) == unchecked((uint) -1)) return true;

        lock(_lock){
            if((input.Flags & RI_KEY_BREAK) != 0) _heldKeys.Remove(input.VKey);
            else isKeyPress = _heldKeys.Add(input.VKey) && !IgnoredKeys.Contains(input.VKey);
        }

        return true;
    }

    private static void Register(uint flags, IntPtr hwnd){
        var device = new RawInputDevice{ UsagePage = 0x01, Usage = 0x06, Flags = flags, Target = hwnd };
        if(!RegisterRawInputDevices([device], 1, (uint) Marshal.SizeOf<RawInputDevice>())){
            Logger.Warning($"Could not {(flags == RIDEV_REMOVE ? "stop" : "start")} listening to key presses, error {Marshal.GetLastWin32Error()}");
        }
    }

    private const uint RIDEV_REMOVE = 0x00000001;
    private const uint RIDEV_INPUTSINK = 0x00000100; // Messages come even if the window is in the background.
    private const uint RID_INPUT = 0x10000003;
    private const uint RID_HEADER = 0x10000005;
    private const uint RIM_TYPEKEYBOARD = 1;
    private const ushort RI_KEY_BREAK = 1; // The key is released

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice{
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader{
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawKeyboardInput{
        public RawInputHeader Header;
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VKey;
        public uint Message;
        public uint ExtraInformation;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(RawInputDevice[] devices, uint count, uint size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr rawInput, uint command, out RawInputHeader data, ref uint size, uint headerSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr rawInput, uint command, out RawKeyboardInput data, ref uint size, uint headerSize);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}
