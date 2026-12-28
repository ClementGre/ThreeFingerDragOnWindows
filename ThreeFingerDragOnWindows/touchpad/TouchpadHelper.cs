using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ThreeFingerDragEngine.utils;
using ThreeFingerDragOnWindows.touchpad;

namespace ThreeFingerDragOnWindows.utils;

// Code from emoacht/RawInput.Touchpad, edited by Clément Grennerat
internal static class TouchpadHelper {
    public const int WM_INPUT = 0x00FF;
    public const int WM_INPUT_DEVICE_CHANGE = 0x00FE;
    public const int RIM_INPUT = 0;
    public const int RIM_INPUTSINK = 1;
    
    private static Dictionary<IntPtr, TouchpadDeviceInfo> availableDeviceInfos = new Dictionary<IntPtr, TouchpadDeviceInfo>(2);
    private static readonly Dictionary<IntPtr, DateTime> deviceLastSeenTime = new Dictionary<IntPtr, DateTime>(2);
    private static readonly Dictionary<IntPtr, bool> deviceHasSentInput = new Dictionary<IntPtr, bool>(2);
    private static readonly TimeSpan DeviceRemovalGracePeriod = TimeSpan.FromSeconds(1);

    private static TouchpadDeviceInfo GetDeviceInfoFromHid(IntPtr hwnd)
    {
        TouchpadDeviceInfo touchpadDevice = new TouchpadDeviceInfo();
        touchpadDevice.hid = hwnd;
        
        uint nameSize = 0;
        if (GetRawInputDeviceInfo(hwnd, RIDI_DEVICENAME, IntPtr.Zero, ref nameSize) == unchecked((uint)-1))
        {
            touchpadDevice.deviceId = "default";
            return touchpadDevice;
        }
        
        var ptr = Marshal.AllocHGlobal((int)nameSize);
        try
        {
            if (GetRawInputDeviceInfo(hwnd, RIDI_DEVICENAME, ptr, ref nameSize) != unchecked((uint)-1))
            {
                var deviceName = Marshal.PtrToStringAnsi(ptr);
                touchpadDevice.deviceId = ComputeMD5(deviceName);
                
                // Store the raw device name for connection type detection
                // Device name format: \\?\HID#VID_xxxx&PID_yyyy&...
                // Bluetooth devices typically have different patterns in their device paths
                touchpadDevice.deviceName = deviceName;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }

        ReadCapabilities(touchpadDevice);

        return touchpadDevice;
    }
    
    private static void ReadCapabilities(TouchpadDeviceInfo touchpadDevice)
    {
        uint size = 0;
        if (GetRawInputDeviceInfo(touchpadDevice.hid, RIDI_PREPARSEDDATA, IntPtr.Zero, ref size) != 0 || size == 0)
            return;

        var preparsedData = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputDeviceInfo(touchpadDevice.hid, RIDI_PREPARSEDDATA, preparsedData, ref size) != size) return;
            if (HidP_GetCaps(preparsedData, out var caps) != HIDP_STATUS_SUCCESS) return;

            var length = caps.NumberInputValueCaps;
            var valueCaps = new HIDP_VALUE_CAPS[length];
            if (HidP_GetValueCaps(HIDP_REPORT_TYPE.HidP_Input, valueCaps, ref length, preparsedData) != HIDP_STATUS_SUCCESS)
                return;

            // Every contact collection declares the same X and Y axes: the first one is enough.
            foreach (var cap in valueCaps.Where(c => c.LinkCollection != 0 && c.UsagePage == 0x01))
            {
                if (cap.Usage == 0x30) touchpadDevice.X ??= ToAxis(cap);
                else if (cap.Usage == 0x31) touchpadDevice.Y ??= ToAxis(cap);
            }

            var contactUsages = valueCaps.Where(c => c.LinkCollection != 0 && c.UsagePage == 0x0D)
                .Select(c => c.Usage).ToHashSet();
            touchpadDevice.ReportsContactSize = contactUsages.Contains(0x48) || contactUsages.Contains(0x49);
            touchpadDevice.ReportsPressure = contactUsages.Contains(0x30);
            touchpadDevice.MaxPressure = valueCaps.Where(c => c.LinkCollection != 0 && c.UsagePage == 0x0D && c.Usage == 0x30)
                .Select(c => c.LogicalMax).DefaultIfEmpty(0).Max();

            var buttonLength = caps.NumberInputButtonCaps;
            var buttonCaps = new HIDP_BUTTON_CAPS[buttonLength];
            if (HidP_GetButtonCaps(HIDP_REPORT_TYPE.HidP_Input, buttonCaps, ref buttonLength, preparsedData) != HIDP_STATUS_SUCCESS)
                return;
            var contactFlags = buttonCaps.Where(c => c.LinkCollection != 0 && c.UsagePage == 0x0D).ToList();
            touchpadDevice.ReportsPalms = contactFlags.Any(c => c.Contains(USAGE_CONFIDENCE));
            touchpadDevice.ReportsTouching = contactFlags.Any(c => c.Contains(USAGE_TIP));
        }
        finally
        {
            Marshal.FreeHGlobal(preparsedData);
        }
    }

    private static TouchpadAxis ToAxis(HIDP_VALUE_CAPS cap)
    {
        // HID units: 0x11 is centimeters, 0x13 is inches. The exponent is a signed 4 bits number.
        double unitMm = cap.Units switch { 0x11 => 10, 0x13 => 25.4, _ => 0 };
        var exponent = (int)(cap.UnitsExp & 0xF);
        if (exponent > 7) exponent -= 16;
        var lengthMm = Math.Max(0, cap.PhysicalMax - cap.PhysicalMin) * unitMm * Math.Pow(10, exponent);

        return new TouchpadAxis(cap.LogicalMin, cap.LogicalMax, lengthMm);
    }

    public static bool Exists(IntPtr hwnd)
    {
        uint deviceInfoSize = 0;

        if (GetRawInputDeviceInfo(
                hwnd,
                RIDI_DEVICEINFO,
                IntPtr.Zero,
                ref deviceInfoSize) != 0)
            return false;

        var deviceInfo = new RID_DEVICE_INFO { cbSize = deviceInfoSize };

        if (GetRawInputDeviceInfo(
                hwnd,
                RIDI_DEVICEINFO,
                ref deviceInfo,
                ref deviceInfoSize) == unchecked((uint)-1))
            return false;

        if (deviceInfo.hid.usUsagePage == 0x000D &&
            deviceInfo.hid.usUsage == 0x0005)
        {
            bool isNewDevice = !availableDeviceInfos.ContainsKey(hwnd);
            
            if (isNewDevice)
            {
                var newDeviceInfo = GetDeviceInfoFromHid(hwnd);
                newDeviceInfo.vendorId = deviceInfo.hid.dwVendorId.ToString();
                newDeviceInfo.productId = deviceInfo.hid.dwProductId.ToString();
                
                
                availableDeviceInfos[hwnd] = newDeviceInfo;
                // Only set timestamp for NEW devices
                deviceLastSeenTime[hwnd] = DateTime.Now;
                deviceHasSentInput[hwnd] = false; // New devices haven't sent input yet
                Logger.Log($"Added device: {hwnd}, deviceId: {newDeviceInfo.deviceId}, VID/PID: {newDeviceInfo.vendorId}/{newDeviceInfo.productId}, {newDeviceInfo.DescribeSize()}, {newDeviceInfo.DescribeContactData()}");
            }
            // Note: We don't update timestamp for existing devices during enumeration
            // Timestamps should only be updated when devices actually send input
            
            return true;
        }
        return false;
    }
    
    public static bool Exists() {
        uint deviceListCount = 0;
        var rawInputDeviceListSize = (uint) Marshal.SizeOf<RAWINPUTDEVICELIST>();
        
        
        if(GetRawInputDeviceList(
               null,
               ref deviceListCount,
               rawInputDeviceListSize) != 0)
            return false;

        var devices = new RAWINPUTDEVICELIST[deviceListCount];

        if(GetRawInputDeviceList(
               devices,
               ref deviceListCount,
               rawInputDeviceListSize) != deviceListCount)
            return false;

        foreach (var device in devices.Where(x => x.dwType == RIM_TYPEHID))
        {
            if (Exists(device.hDevice))
            {
                return true;
            }
        }
        return false;
    }
    
    public static string ComputeMD5(string input)
    {
        if (string.IsNullOrEmpty(input))
            return null;

        using (MD5 md5 = MD5.Create())
        {
            byte[] inputBytes = Encoding.UTF8.GetBytes(input);
            byte[] hashBytes = md5.ComputeHash(inputBytes);

            // 转换为十六进制字符串
            StringBuilder sb = new StringBuilder();
            foreach (byte b in hashBytes)
            {
                sb.Append(b.ToString("x2")); // 小写十六进制，如 "a1b2c3"
                // 或使用 sb.Append(b.ToString("X2")); // 大写，如 "A1B2C3"
            }
            return sb.ToString();
        }
    }

    public static TouchpadDeviceInfo GetDeivceInfo(IntPtr currentDevice)
    {
        if (availableDeviceInfos.ContainsKey(currentDevice))
        {
            return availableDeviceInfos[currentDevice];
        }
        return null;
    }

    /// <summary>
    /// Validates that a device handle is still valid by checking if it still exists in the system
    /// </summary>
    private static bool IsDeviceStillValid(IntPtr hDevice)
    {
        uint deviceInfoSize = 0;
        // Try to get device info - if it fails, the device is no longer valid
        return GetRawInputDeviceInfo(hDevice, RIDI_DEVICEINFO, IntPtr.Zero, ref deviceInfoSize) == 0;
    }

    /// <summary>
    /// Removes disconnected devices from the cache, but only after a grace period
    /// to handle device reconnections during mode switches (e.g., Bluetooth to wired)
    /// </summary>
    public static void CleanupDisconnectedDevices()
    {
        lock (deviceLastSeenTime)
        {
            var now = DateTime.Now;
            var devicesToRemove = new List<IntPtr>();

            foreach (var kvp in availableDeviceInfos)
            {
                var device = kvp.Key;
                
                // Check if device is still valid
                if (!IsDeviceStillValid(device))
                {
                    // If we haven't tracked this device's last seen time, set it now
                    if (!deviceLastSeenTime.ContainsKey(device))
                    {
                        deviceLastSeenTime[device] = now;
                    }
                    // Only remove if grace period has elapsed
                    else if (now - deviceLastSeenTime[device] > DeviceRemovalGracePeriod)
                    {
                        devicesToRemove.Add(device);
                    }
                }
                else
                {
                    // Device is valid, update last seen time
                    deviceLastSeenTime[device] = now;
                }
            }

            foreach (var device in devicesToRemove)
            {
                var deviceInfo = availableDeviceInfos[device];
                availableDeviceInfos.Remove(device);
                deviceLastSeenTime.Remove(device);
                deviceHasSentInput.Remove(device);
                Logger.Log($"Removed disconnected device after grace period: {device}, deviceId: {deviceInfo.deviceId}");
            }
        }
    }

    public static List<TouchpadDeviceInfo> GetAllDeivceInfos()
    {
        // Clean up stale entries before returning
        CleanupDisconnectedDevices();
        return availableDeviceInfos.Values.ToList();
    }

    /// <summary>
    /// Extracts a normalized hardware identifier from the device name to match Bluetooth and wired connections
    /// of the same physical device. Returns the VID and PID extracted from the device path.
    /// </summary>
    private static string GetNormalizedHardwareId(string deviceName, string vendorId, string productId)
    {
        if (string.IsNullOrEmpty(deviceName))
            return $"{vendorId}_{productId}";
        
        // Try to extract VID and PID from device name path
        // Format examples:
        // \\?\HID#VID_046D&PID_B036&MI_01&Col02#...  (USB/wired)
        // \\?\HID#VID_046D&PID_B036&...  (Bluetooth)
        // We want to extract the VID_xxxx&PID_yyyy part as the hardware identifier
        
        var vidIndex = deviceName.IndexOf("VID_", StringComparison.OrdinalIgnoreCase);
        var pidIndex = deviceName.IndexOf("PID_", StringComparison.OrdinalIgnoreCase);
        
        if (vidIndex >= 0 && pidIndex >= 0)
        {
            // Extract VID (4 hex digits after VID_)
            var vid = deviceName.Substring(vidIndex + 4, 4);
            // Extract PID (4 hex digits after PID_)
            var pid = deviceName.Substring(pidIndex + 4, 4);
            return $"VID_{vid}_PID_{pid}";
        }
        
        // Fallback to vendorId + productId
        return $"{vendorId}_{productId}";
    }
    
    /// <summary>
    /// Re-enumerates all touchpad devices. Should be called when WM_INPUT_DEVICE_CHANGE is received
    /// to handle device reconnections (e.g., switching between Bluetooth and wired mode)
    /// </summary>
    public static void RefreshDevices()
    {
        Logger.Log("Refreshing device list...");
        
        uint deviceListCount = 0;
        var rawInputDeviceListSize = (uint)Marshal.SizeOf<RAWINPUTDEVICELIST>();
        
        if (GetRawInputDeviceList(null, ref deviceListCount, rawInputDeviceListSize) != 0)
        {
            Logger.Error("Failed to get device count");
            return;
        }

        var devices = new RAWINPUTDEVICELIST[deviceListCount];

        if (GetRawInputDeviceList(devices, ref deviceListCount, rawInputDeviceListSize) != deviceListCount)
        {
            Logger.Error("Failed to enumerate devices");
            return;
        }

        // Track which handles are currently valid in the system and which are new
        var currentHandles = new HashSet<IntPtr>();
        var newlyAddedHandles = new HashSet<IntPtr>();
        
        // Check each HID device to see if it's a touchpad
        foreach (var device in devices.Where(x => x.dwType == RIM_TYPEHID))
        {
            bool wasNew = !availableDeviceInfos.ContainsKey(device.hDevice);
            if (Exists(device.hDevice)) // This will add/update the device in our cache
            {
                currentHandles.Add(device.hDevice);
                if (wasNew)
                {
                    newlyAddedHandles.Add(device.hDevice);
                }
            }
        }
        
        // Remove any devices from our cache that are not in the current enumeration
        // This ensures we don't keep stale devices when hardware disconnects
        var devicesToRemove = availableDeviceInfos.Keys.Where(handle => !currentHandles.Contains(handle)).ToList();
        
        foreach (var handle in devicesToRemove)
        {
            var deviceInfo = availableDeviceInfos[handle];
            availableDeviceInfos.Remove(handle);
            deviceLastSeenTime.Remove(handle);
            deviceHasSentInput.Remove(handle);
            Logger.Log($"Removed device not found in enumeration: {handle}, deviceId: {deviceInfo.deviceId}, VID/PID: {deviceInfo.vendorId}/{deviceInfo.productId}");
        }
        
        // Deduplicate devices with the same hardware ID (extracted from device name)
        // This handles Bluetooth vs wired connections which may have different VID/PID reported by Windows
        // but share the same hardware identifiers in their device path
        var devicesByHardwareId = availableDeviceInfos
            .GroupBy(kvp => GetNormalizedHardwareId(kvp.Value.deviceName, kvp.Value.vendorId, kvp.Value.productId))
            .Where(g => g.Count() > 1)
            .ToList();
        
        foreach (var group in devicesByHardwareId)
        {
            // Three-tier sorting priority:
            // 1. Devices that have sent actual input (active devices)
            // 2. Newly added devices (likely the new connection)
            // 3. Most recent timestamp (fallback)
            var sortedDevices = group.OrderByDescending(kvp => deviceHasSentInput.TryGetValue(kvp.Key, out var hasSent) && hasSent ? 1 : 0)
                                     .ThenByDescending(kvp => newlyAddedHandles.Contains(kvp.Key) ? 1 : 0)
                                     .ThenByDescending(kvp => deviceLastSeenTime.TryGetValue(kvp.Key, out var lastSeen) ? lastSeen : DateTime.MinValue)
                                     .ToList();
            
            var keepDevice = sortedDevices.First();
            var hasSentInput = deviceHasSentInput.TryGetValue(keepDevice.Key, out var keepHasSent) && keepHasSent;
            var wasNewDevice = newlyAddedHandles.Contains(keepDevice.Key);
            
            string reason = hasSentInput ? "has sent input" : (wasNewDevice ? "newly added" : "most recent");
            Logger.Log($"Found {group.Count()} devices with hardware ID: {group.Key}, keeping ({reason}): {keepDevice.Key}");
            
            // Remove all except the first one
            foreach (var device in sortedDevices.Skip(1))
            {
                var deviceHadSentInput = deviceHasSentInput.TryGetValue(device.Key, out var hadSent) && hadSent;
                Logger.Log($"Removing duplicate device: {device.Key}, deviceId: {device.Value.deviceId}, VID/PID: {device.Value.vendorId}/{device.Value.productId}, hadSentInput: {deviceHadSentInput}");
                availableDeviceInfos.Remove(device.Key);
                deviceLastSeenTime.Remove(device.Key);
                deviceHasSentInput.Remove(device.Key);
            }
        }
        
        Logger.Log($"Refresh complete. Active devices: {availableDeviceInfos.Count}");
    }

    public static bool RegisterInput(IntPtr hwndTarget){
        // Precision Touchpad (PTP) in HID Clients Supported in Windows
        // https://docs.microsoft.com/en-us/windows-hardware/drivers/hid/hid-architecture#hid-clients-supported-in-windows
        var device = new RAWINPUTDEVICE{
            usUsagePage = 0x000D,
            usUsage = 0x0005,
            dwFlags = 0x00002100, // Messages come even if the window is in the background/foreground.
            hwndTarget = hwndTarget
        };

        return RegisterRawInputDevices(new[]{ device }, 1, (uint) Marshal.SizeOf<RAWINPUTDEVICE>());
    }

    // Messages already logged by LogOnce.
    private static readonly HashSet<string> loggedKeys = new();

    /// <summary>Logs a message only the first time its key is used, as touchpads send about 100 reports per second.</summary>
    private static void LogOnce(LogLevel level, string message, string key){
        if(!loggedKeys.Add(key)) return;
        if(level == LogLevel.Warning) Logger.Warning(message);
        else Logger.Info(message);
    }

    /// <summary>
    /// Reads a WM_INPUT message, in which Windows can group several reports of the touchpad.
    /// </summary>
    /// <returns>The device, and the contacts, contact count and scan time of each report, oldest first</returns>
    public static (IntPtr, List<(List<TouchpadContact> contacts, uint count, uint scanTime)>) ParseInput(IntPtr lParam){
        var reports = new List<(List<TouchpadContact>, uint, uint)>();

        // Get RAWINPUT.
        uint rawInputSize = 0;
        var rawInputHeaderSize = (uint) Marshal.SizeOf<RAWINPUTHEADER>();
        
        IntPtr currentDevice = IntPtr.Zero;

        (IntPtr, List<(List<TouchpadContact>, uint, uint)>) Fail(string reason, int? error = null){
            var details = error == null ? "" : $", error {error}";
            LogOnce(LogLevel.Warning, $"Touchpad input ignored, {reason} (device {currentDevice}{details})", $"{currentDevice} {reason}");
            return (currentDevice, reports);
        }

        if(GetRawInputData(
               lParam,
               RID_INPUT,
               IntPtr.Zero,
               ref rawInputSize,
               rawInputHeaderSize) != 0)
            return Fail("the size of the raw input could not be read", Marshal.GetLastWin32Error());

        RAWINPUT rawInput;
        byte[] rawHidRawData;

        var rawInputPointer = IntPtr.Zero;
        try{
            rawInputPointer = Marshal.AllocHGlobal((int) rawInputSize);

            if(GetRawInputData(
                   lParam,
                   RID_INPUT,
                   rawInputPointer,
                   ref rawInputSize,
                   rawInputHeaderSize) != rawInputSize)
                return Fail("the raw input could not be read", Marshal.GetLastWin32Error());

            rawInput = Marshal.PtrToStructure<RAWINPUT>(rawInputPointer);

            currentDevice = rawInput.Header.hDevice;
            
            var rawInputData = new byte[rawInputSize];
            Marshal.Copy(rawInputPointer, rawInputData, 0, rawInputData.Length);

            rawHidRawData = new byte[rawInput.Hid.dwSizeHid * rawInput.Hid.dwCount];
            var rawInputOffset = (int) rawInputSize - rawHidRawData.Length;
            Buffer.BlockCopy(rawInputData, rawInputOffset, rawHidRawData, 0, rawHidRawData.Length);
        } finally{
            Marshal.FreeHGlobal(rawInputPointer);
        }

        // Parse RAWINPUT.
        var rawHidRawDataPointer = Marshal.AllocHGlobal(rawHidRawData.Length);
        Marshal.Copy(rawHidRawData, 0, rawHidRawDataPointer, rawHidRawData.Length);

        var preparsedDataPointer = IntPtr.Zero;
        try{
            uint preparsedDataSize = 0;

            if(GetRawInputDeviceInfo(
                   rawInput.Header.hDevice,
                   RIDI_PREPARSEDDATA,
                   IntPtr.Zero,
                   ref preparsedDataSize) != 0)
                return Fail("the size of the device description could not be read", Marshal.GetLastWin32Error());
            
            
            preparsedDataPointer = Marshal.AllocHGlobal((int) preparsedDataSize);

            if(GetRawInputDeviceInfo(
                   rawInput.Header.hDevice,
                   RIDI_PREPARSEDDATA,
                   preparsedDataPointer,
                   ref preparsedDataSize) != preparsedDataSize)
                return Fail("the device description could not be read", Marshal.GetLastWin32Error());

            if(HidP_GetCaps(
                   preparsedDataPointer,
                   out var caps) != HIDP_STATUS_SUCCESS)
                return Fail("the capabilities of the device could not be read");

            var valueCapsLength = caps.NumberInputValueCaps;
            var valueCaps = new HIDP_VALUE_CAPS[valueCapsLength];

            if(HidP_GetValueCaps(
                   HIDP_REPORT_TYPE.HidP_Input,
                   valueCaps,
                   ref valueCapsLength,
                   preparsedDataPointer) != HIDP_STATUS_SUCCESS)
                return Fail("the values of the device could not be read");

            // RefreshDevices only keeps one of the touchpads of the same model, which may not be the one that is used.
            if(!availableDeviceInfos.ContainsKey(currentDevice)) Exists(currentDevice); // Adds it to the known devices

            var deviceInfo = GetDeivceInfo(currentDevice);
            for(int i = 0; i < rawInput.Hid.dwCount; i++){
                reports.Add(ParseReport(valueCaps, deviceInfo, preparsedDataPointer,
                    IntPtr.Add(rawHidRawDataPointer, (int) rawInput.Hid.dwSizeHid * i), rawInput.Hid.dwSizeHid));
            }

            foreach(var (contacts, _, _) in reports) deviceInfo?.ObserveContacts(contacts);

            LogOnce(LogLevel.Info, $"First input received from touchpad {currentDevice} ({deviceInfo?.deviceId ?? "unknown"}): " +
                                   $"{rawInput.Hid.dwCount} report(s) of {rawInput.Hid.dwSizeHid} bytes", $"{currentDevice} first");
            if(reports.Any(r => r.Item1.Count == 0 && r.Item2 != 0)){
                LogOnce(LogLevel.Warning, $"No finger could be read in a report of touchpad {currentDevice}", $"{currentDevice} no finger");
            }

            // Update the timestamp for this device since it just sent input
            if (availableDeviceInfos.ContainsKey(currentDevice))
            {
                lock (deviceLastSeenTime)
                {
                    deviceLastSeenTime[currentDevice] = DateTime.Now;
                    deviceHasSentInput[currentDevice] = true; // Mark that this device has sent actual input
                }
            }

            return (currentDevice, reports);
        } finally{
            Marshal.FreeHGlobal(rawHidRawDataPointer);
            Marshal.FreeHGlobal(preparsedDataPointer);
        }
    }

    /// <summary>
    /// Reads the contacts of a single report, its contact count (0 when it continues the previous report), and its scan time.
    /// </summary>
    private static (List<TouchpadContact>, uint, uint) ParseReport(HIDP_VALUE_CAPS[] valueCaps, TouchpadDeviceInfo deviceInfo,
        IntPtr preparsedData, IntPtr report, uint reportLength){
        uint scanTime = 0;
        uint contactCount = 99;
        List<TouchpadContact> contacts = new();

        // Iterating through each value (scanTime, contactCount, contactId, x, y), grouped by contact.
        // A contact is only created once its whole collection is read, as the order of the values is not specified.
        foreach(var collection in valueCaps.GroupBy(x => x.LinkCollection).OrderBy(x => x.Key)){
            var creator = new TouchpadContactCreator();
            foreach(var valueCap in collection){
                if(HidP_GetUsageValue(
                       HIDP_REPORT_TYPE.HidP_Input,
                       valueCap.UsagePage,
                       valueCap.LinkCollection,
                       valueCap.Usage,
                       out var value,
                       preparsedData,
                       report,
                       reportLength) != HIDP_STATUS_SUCCESS)
                    continue;

                // Usage Page and ID in Windows Precision Touchpad input reports
                // https://docs.microsoft.com/en-us/windows-hardware/design/component-guidelines/windows-precision-touchpad-required-hid-top-level-collections#windows-precision-touchpad-input-reports
                switch(valueCap.LinkCollection){
                    case 0:
                        switch(valueCap.UsagePage, valueCap.Usage){
                            case (0x0D, 0x56): // Scan Time
                                scanTime = value;
                                break;

                            case (0x0D, 0x54): // Contact Count
                                contactCount = value;
                                break;
                        }

                        break;

                    default:
                        switch(valueCap.UsagePage, valueCap.Usage){
                            case (0x0D, 0x51): // Contact ID
                                creator.ContactId = (int) value;
                                break;

                            case (0x01, 0x30): // X
                                creator.X = (int) value;
                                break;

                            case (0x01, 0x31): // Y
                                creator.Y = (int) value;
                                break;

                            case (0x0D, 0x48): // Width
                                creator.Width = (int) value;
                                break;

                            case (0x0D, 0x49): // Height
                                creator.Height = (int) value;
                                break;

                            case (0x0D, 0x30): // Tip pressure
                                creator.Pressure = (int) value;
                                break;
                        }

                        break;
                }
            }

            if(collection.Key != 0 && deviceInfo != null){
                var flags = GetContactFlags(collection.Key, preparsedData, report, reportLength);
                if(flags != null){
                    // A missing flag only has a meaning if the touchpad declares it.
                    creator.IsPalm = deviceInfo.ReportsPalms && !flags.Contains(USAGE_CONFIDENCE);
                    creator.IsTouching = !deviceInfo.ReportsTouching || flags.Contains(USAGE_TIP);
                }
            }

            if((contactCount == 0 || contacts.Count < contactCount) && creator.TryCreate(out var contact)){
                contacts.Add(contact);
            }
            if(contactCount != 0 && contacts.Count >= contactCount) break;
        }

        Logger.Report($"Report: scanTime={scanTime}, contactCount={contactCount}, parsed={contacts.Count}");
        return (contacts, contactCount, scanTime);
    }

    /// <summary>
    /// The digitizer flags that are set for a contact, or null if they can't be read.
    /// </summary>
    private static ushort[] GetContactFlags(ushort linkCollection, IntPtr preparsedData, IntPtr report, uint reportLength){
        var usages = new ushort[16];
        var count = (uint) usages.Length;
        return HidP_GetUsages(HIDP_REPORT_TYPE.HidP_Input, 0x0D, linkCollection, usages, ref count,
            preparsedData, report, reportLength) == HIDP_STATUS_SUCCESS
            ? usages.Take((int) count).ToArray()
            : null;
    }

    #region Win32

    private const ushort USAGE_TIP = 0x42; // The contact is on the surface
    private const ushort USAGE_CONFIDENCE = 0x47; // The contact is a finger, not a palm

    [DllImport("User32", SetLastError = true)]
    private static extern uint GetRawInputDeviceList(
        [Out] RAWINPUTDEVICELIST[] pRawInputDeviceList,
        ref uint puiNumDevices,
        uint cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICELIST {
        public readonly IntPtr hDevice;
        public readonly uint dwType; // RIM_TYPEMOUSE or RIM_TYPEKEYBOARD or RIM_TYPEHID
    }

    private const uint RIM_TYPEMOUSE = 0;
    private const uint RIM_TYPEKEYBOARD = 1;
    private const uint RIM_TYPEHID = 2;

    [DllImport("User32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(
        RAWINPUTDEVICE[] pRawInputDevices,
        uint uiNumDevices,
        uint cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags; // RIDEV_INPUTSINK
        public IntPtr hwndTarget;
    }

    private const uint RIDEV_INPUTSINK = 0x00000100;

    [DllImport("User32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(
        IntPtr hRawInput, // lParam in WM_INPUT
        uint uiCommand, // RID_HEADER
        IntPtr pData,
        ref uint pcbSize,
        uint cbSizeHeader);

    private const uint RID_INPUT = 0x10000003;

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUT {
        public readonly RAWINPUTHEADER Header;
        public readonly RAWHID Hid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER {
        public readonly uint dwType; // RIM_TYPEMOUSE or RIM_TYPEKEYBOARD or RIM_TYPEHID
        public readonly uint dwSize;
        public readonly IntPtr hDevice;
        public readonly IntPtr wParam; // wParam in WM_INPUT
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWHID {
        public readonly uint dwSizeHid;
        public readonly uint dwCount;
        public readonly IntPtr bRawData; // This is not for use.
    }

    [DllImport("User32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceInfo(
        IntPtr hDevice, // hDevice by RAWINPUTHEADER
        uint uiCommand, // RIDI_PREPARSEDDATA
        IntPtr pData,
        ref uint pcbSize);

    [DllImport("User32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceInfo(
        IntPtr hDevice, // hDevice by RAWINPUTDEVICELIST
        uint uiCommand, // RIDI_DEVICEINFO
        ref RID_DEVICE_INFO pData,
        ref uint pcbSize);

    private const uint RIDI_PREPARSEDDATA = 0x20000005;
    private const uint RIDI_DEVICEINFO = 0x2000000b;
    private const uint RIDI_DEVICENAME = 0x20000007;

    [StructLayout(LayoutKind.Sequential)]
    internal struct RID_DEVICE_INFO {
        public uint cbSize; // This is determined to accommodate RID_DEVICE_INFO_KEYBOARD.
        public readonly uint dwType;
        public readonly RID_DEVICE_INFO_HID hid;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RID_DEVICE_INFO_HID {
        public readonly uint dwVendorId;
        public readonly uint dwProductId;
        public readonly uint dwVersionNumber;
        public readonly ushort usUsagePage;
        public readonly ushort usUsage;
    }

    [DllImport("Hid.dll", SetLastError = true)]
    private static extern uint HidP_GetCaps(
        IntPtr PreparsedData,
        out HIDP_CAPS Capabilities);


    [DllImport("hid.dll", SetLastError = true)]
    private static extern uint HidP_GetButtonCaps(
        HIDP_REPORT_TYPE reportType,
        [Out] HIDP_BUTTON_CAPS[] buttonCaps,
        ref ushort buttonCapsLength,
        IntPtr preparsedData
    );

    [DllImport("hid.dll", SetLastError = true)]
    private static extern uint HidP_GetUsages(
        HIDP_REPORT_TYPE reportType,
        ushort usagePage,
        ushort linkCollection,
        [Out] ushort[] usageList,
        ref uint usageLength,
        IntPtr preparsedData,
        IntPtr report,
        uint reportLength
    );


    private const uint HIDP_STATUS_SUCCESS = 0x00110000;

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS {
        public readonly ushort Usage;
        public readonly ushort UsagePage;
        public readonly ushort InputReportByteLength;
        public readonly ushort OutputReportByteLength;
        public readonly ushort FeatureReportByteLength;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public readonly ushort[] Reserved;

        public readonly ushort NumberLinkCollectionNodes;
        public readonly ushort NumberInputButtonCaps;
        public readonly ushort NumberInputValueCaps;
        public readonly ushort NumberInputDataIndices;
        public readonly ushort NumberOutputButtonCaps;
        public readonly ushort NumberOutputValueCaps;
        public readonly ushort NumberOutputDataIndices;
        public readonly ushort NumberFeatureButtonCaps;
        public readonly ushort NumberFeatureValueCaps;
        public readonly ushort NumberFeatureDataIndices;
    }

    // Same size as the native structure, only the needed fields are declared.
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    private struct HIDP_BUTTON_CAPS {
        [FieldOffset(0)] public readonly ushort UsagePage;
        [FieldOffset(6)] public readonly ushort LinkCollection;
        [FieldOffset(12)] private readonly byte _isRange;
        [FieldOffset(56)] private readonly ushort _usageMin; // The usage itself when this is not a range
        [FieldOffset(58)] private readonly ushort _usageMax;

        public bool Contains(ushort usage) =>
            _isRange != 0 ? usage >= _usageMin && usage <= _usageMax : usage == _usageMin;
    }

    [DllImport("Hid.dll", CharSet = CharSet.Auto)]
    private static extern uint HidP_GetValueCaps(
        HIDP_REPORT_TYPE ReportType,
        [Out] HIDP_VALUE_CAPS[] ValueCaps,
        ref ushort ValueCapsLength,
        IntPtr PreparsedData);

    private enum HIDP_REPORT_TYPE {
        HidP_Input,
        HidP_Output,
        HidP_Feature
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_VALUE_CAPS {
        public readonly ushort UsagePage;
        public readonly byte ReportID;

        [MarshalAs(UnmanagedType.U1)] public readonly bool IsAlias;

        public readonly ushort BitField;
        public readonly ushort LinkCollection;
        public readonly ushort LinkUsage;
        public readonly ushort LinkUsagePage;

        [MarshalAs(UnmanagedType.U1)] public readonly bool IsRange;
        [MarshalAs(UnmanagedType.U1)] public readonly bool IsStringRange;
        [MarshalAs(UnmanagedType.U1)] public readonly bool IsDesignatorRange;
        [MarshalAs(UnmanagedType.U1)] public readonly bool IsAbsolute;
        [MarshalAs(UnmanagedType.U1)] public readonly bool HasNull;

        public readonly byte Reserved;
        public readonly ushort BitSize;
        public readonly ushort ReportCount;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 5)]
        public readonly ushort[] Reserved2;

        public readonly uint UnitsExp;
        public readonly uint Units;
        public readonly int LogicalMin;
        public readonly int LogicalMax;
        public readonly int PhysicalMin;
        public readonly int PhysicalMax;

        // Range
        public readonly ushort UsageMin;
        public readonly ushort UsageMax;
        public readonly ushort StringMin;
        public readonly ushort StringMax;
        public readonly ushort DesignatorMin;
        public readonly ushort DesignatorMax;
        public readonly ushort DataIndexMin;
        public readonly ushort DataIndexMax;

        // NotRange
        public ushort Usage => UsageMin;

        // ushort Reserved1;
        public ushort StringIndex => StringMin;

        // ushort Reserved2;
        public ushort DesignatorIndex => DesignatorMin;

        // ushort Reserved3;
        public ushort DataIndex => DataIndexMin;
        // ushort Reserved4;
    }

    [DllImport("Hid.dll", CharSet = CharSet.Auto)]
    private static extern uint HidP_GetUsageValue(
        HIDP_REPORT_TYPE ReportType,
        ushort UsagePage,
        ushort LinkCollection,
        ushort Usage,
        out uint UsageValue,
        IntPtr PreparsedData,
        IntPtr Report,
        uint ReportLength);

    #endregion
}
