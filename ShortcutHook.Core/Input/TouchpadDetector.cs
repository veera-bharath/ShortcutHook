using System;
using System.Runtime.InteropServices;

namespace ShortcutHookCore.Input;

public static class TouchpadDetector
{
    private const uint RIM_TYPEHID = 2;
    private const uint RIDI_DEVICEINFO = 0x2000000B;
    private const ushort HID_USAGE_PAGE_DIGITIZER = 0x0D;
    private const ushort HID_USAGE_DIGITIZER_TOUCH_PAD = 0x05;

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICELIST
    {
        public IntPtr hDevice;
        public uint dwType;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct RID_DEVICE_INFO
    {
        [FieldOffset(0)] public uint cbSize;
        [FieldOffset(4)] public uint dwType;
        // RID_DEVICE_INFO_HID (starts at offset 8)
        [FieldOffset(8)] public uint dwVendorId;
        [FieldOffset(12)] public uint dwProductId;
        [FieldOffset(16)] public uint dwVersionNumber;
        [FieldOffset(20)] public ushort usUsagePage;
        [FieldOffset(22)] public ushort usUsage;
        // Ensure struct size is 32 bytes (matches C union with RID_DEVICE_INFO_KEYBOARD)
        [FieldOffset(28)] private uint _keyboardPadding;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceList(IntPtr pRawInputDeviceList, ref uint puiNumDevices, uint cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, ref RID_DEVICE_INFO pData, ref uint pcbSize);

    /// <summary>
    /// Detects whether a Windows Precision Touchpad (HID Digitizer Usage Page 0x0D, Usage 0x05)
    /// is currently attached and exposed via Raw Input.
    /// </summary>
    public static bool IsPrecisionTouchpadAvailable()
    {
        try
        {
            uint numDevices = 0;
            uint itemSize = (uint)Marshal.SizeOf<RAWINPUTDEVICELIST>();

            if (GetRawInputDeviceList(IntPtr.Zero, ref numDevices, itemSize) != 0 && Marshal.GetLastWin32Error() != 0)
            {
                return false;
            }
            if (numDevices == 0) return false;

            IntPtr buffer = Marshal.AllocHGlobal((int)(numDevices * itemSize));
            try
            {
                uint count = GetRawInputDeviceList(buffer, ref numDevices, itemSize);
                if (count == uint.MaxValue) return false;

                uint infoSize = (uint)Marshal.SizeOf<RID_DEVICE_INFO>();
                for (int i = 0; i < count; i++)
                {
                    var item = Marshal.PtrToStructure<RAWINPUTDEVICELIST>(IntPtr.Add(buffer, i * (int)itemSize));
                    if (item.dwType != RIM_TYPEHID) continue;

                    var info = new RID_DEVICE_INFO { cbSize = infoSize };
                    uint pcbSize = infoSize;
                    uint res = GetRawInputDeviceInfo(item.hDevice, RIDI_DEVICEINFO, ref info, ref pcbSize);
                    if (res != uint.MaxValue &&
                        info.dwType == RIM_TYPEHID &&
                        info.usUsagePage == HID_USAGE_PAGE_DIGITIZER &&
                        info.usUsage == HID_USAGE_DIGITIZER_TOUCH_PAD)
                    {
                        return true;
                    }
                }
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            return false;
        }
    }
}
