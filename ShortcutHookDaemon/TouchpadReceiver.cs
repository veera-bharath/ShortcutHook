using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace ShortcutHookDaemon;

public sealed class TouchpadReceiver : IDisposable
{
    private const int WM_INPUT = 0x00FF;
    private const uint RID_INPUT = 0x10000003;
    private const uint RIDI_PREPARSEDDATA = 0x20000005;
    private const uint RIM_TYPEHID = 2;
    private const uint RIDEV_INPUTSINK = 0x00000100;
    private const uint RIDEV_REMOVE = 0x00000001;

    private const ushort HID_USAGE_PAGE_GENERIC = 0x01;
    private const ushort HID_USAGE_GENERIC_X = 0x30;
    private const ushort HID_USAGE_GENERIC_Y = 0x31;

    private const ushort HID_USAGE_PAGE_DIGITIZER = 0x0D;
    private const ushort HID_USAGE_DIGITIZER_TOUCH_PAD = 0x05;
    private const ushort HID_USAGE_DIGITIZER_FINGER = 0x22;
    private const ushort HID_USAGE_DIGITIZER_TIP_SWITCH = 0x42;
    private const ushort HID_USAGE_DIGITIZER_CONTACT_ID = 0x51;
    private const ushort HID_USAGE_DIGITIZER_CONTACT_COUNT = 0x54;

    private static readonly IntPtr HWND_MESSAGE = new(-3);

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWHID
    {
        public uint dwSizeHid;
        public uint dwCount;
        public byte bRawData; // first byte of raw array
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WNDCLASSEX
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HIDP_CAPS
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct HIDP_VALUE_CAPS
    {
        [FieldOffset(0)] public ushort UsagePage;
        [FieldOffset(2)] public byte ReportID;
        [FieldOffset(3)] public byte IsAlias;
        [FieldOffset(4)] public ushort BitField;
        [FieldOffset(6)] public ushort LinkCollection;
        [FieldOffset(8)] public ushort LinkUsage;
        [FieldOffset(10)] public ushort LinkUsagePage;
        [FieldOffset(12), MarshalAs(UnmanagedType.I1)] public bool IsRange;
        [FieldOffset(13), MarshalAs(UnmanagedType.I1)] public bool IsStringRange;
        [FieldOffset(14), MarshalAs(UnmanagedType.I1)] public bool IsDesignatorRange;
        [FieldOffset(15), MarshalAs(UnmanagedType.I1)] public bool IsAbsolute;
        [FieldOffset(16), MarshalAs(UnmanagedType.I1)] public bool HasNull;
        [FieldOffset(17)] public byte Reserved;
        [FieldOffset(18)] public ushort BitSize;
        [FieldOffset(20)] public ushort ReportCount;
        [FieldOffset(22)] public ushort Reserved2a;
        [FieldOffset(24)] public ushort Reserved2b;
        [FieldOffset(26)] public ushort Reserved2c;
        [FieldOffset(28)] public ushort Reserved2d;
        [FieldOffset(30)] public ushort Reserved2e;
        [FieldOffset(32)] public uint UnitsExp;
        [FieldOffset(36)] public uint Units;
        [FieldOffset(40)] public int LogicalMin;
        [FieldOffset(44)] public int LogicalMax;
        [FieldOffset(48)] public int PhysicalMin;
        [FieldOffset(52)] public int PhysicalMax;
        // Non-range usage (when IsRange is false)
        [FieldOffset(56)] public ushort Usage;
        [FieldOffset(58)] public ushort Reserved1;
        [FieldOffset(60)] public ushort StringIndex;
        [FieldOffset(62)] public ushort Reserved2;
        [FieldOffset(64)] public ushort DesignatorIndex;
        [FieldOffset(66)] public ushort Reserved3;
        [FieldOffset(68)] public ushort DataIndex;
        [FieldOffset(70)] public ushort Reserved4;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct HIDP_BUTTON_CAPS
    {
        [FieldOffset(0)] public ushort UsagePage;
        [FieldOffset(2)] public byte ReportID;
        [FieldOffset(3)] public byte IsAlias;
        [FieldOffset(4)] public ushort BitField;
        [FieldOffset(6)] public ushort LinkCollection;
        [FieldOffset(8)] public ushort LinkUsage;
        [FieldOffset(10)] public ushort LinkUsagePage;
        [FieldOffset(12), MarshalAs(UnmanagedType.I1)] public bool IsRange;
        [FieldOffset(13), MarshalAs(UnmanagedType.I1)] public bool IsStringRange;
        [FieldOffset(14), MarshalAs(UnmanagedType.I1)] public bool IsDesignatorRange;
        [FieldOffset(15), MarshalAs(UnmanagedType.I1)] public bool IsAbsolute;
        // Non-range usage (when IsRange is false)
        [FieldOffset(56)] public ushort Usage;
    }

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, IntPtr pData, ref uint pcbSize);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClass(string lpClassName, IntPtr hInstance);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(
        uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetCaps(IntPtr PreparsedData, out HIDP_CAPS Capabilities);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetValueCaps(int ReportType, [In, Out] HIDP_VALUE_CAPS[] ValueCaps, ref ushort ValueCapsLength, IntPtr PreparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetButtonCaps(int ReportType, [In, Out] HIDP_BUTTON_CAPS[] ButtonCaps, ref ushort ButtonCapsLength, IntPtr PreparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetUsageValue(int ReportType, ushort UsagePage, ushort LinkCollection, ushort Usage, out uint UsageValue, IntPtr PreparsedData, IntPtr Report, uint ReportLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetUsages(int ReportType, ushort UsagePage, ushort LinkCollection, [In, Out] ushort[] UsageList, ref uint UsageLength, IntPtr PreparsedData, IntPtr Report, uint ReportLength);

    private sealed class DeviceTouchInfo
    {
        public IntPtr PreparsedData;
        public uint PreparsedDataSize;
        public int MaxX = 32767;
        public int MaxY = 32767;
        public readonly List<ushort> ContactLinkCollections = new();
    }

    private readonly TouchpadGestureRecognizer _recognizer;
    private readonly ConcurrentDictionary<IntPtr, DeviceTouchInfo> _deviceInfoCache = new();

    private IntPtr _hwnd = IntPtr.Zero;
    private WndProcDelegate? _wndProcDelegate;
    private string _className = "";
    private bool _disposed;

    public TouchpadGestureRecognizer Recognizer => _recognizer;

    public TouchpadReceiver(TouchpadGestureRecognizer recognizer)
    {
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
    }

    public bool Start()
    {
        try
        {
            IntPtr hInstance = GetModuleHandle(null);
            _className = "ShortcutHook_TouchpadSink_" + Guid.NewGuid().ToString("N");

            _wndProcDelegate = WndProc;
            var wcx = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
                hInstance = hInstance,
                lpszClassName = _className
            };

            ushort regRes = RegisterClassEx(ref wcx);
            if (regRes == 0) return false;

            _hwnd = CreateWindowEx(0, _className, "TouchpadSinkWindow", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, hInstance, IntPtr.Zero);
            if (_hwnd == IntPtr.Zero) return false;

            RAWINPUTDEVICE[] rid = new RAWINPUTDEVICE[1];
            rid[0].usUsagePage = HID_USAGE_PAGE_DIGITIZER;
            rid[0].usUsage = HID_USAGE_DIGITIZER_TOUCH_PAD;
            rid[0].dwFlags = RIDEV_INPUTSINK;
            rid[0].hwndTarget = _hwnd;

            bool registered = RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
            return registered;
        }
        catch
        {
            return false;
        }
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_INPUT)
        {
            try
            {
                ProcessRawInput(lParam);
            }
            catch { }
        }
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void ProcessRawInput(IntPtr hRawInput)
    {
        uint headerSize = (uint)Marshal.SizeOf<RAWINPUTHEADER>();
        uint size = 0;

        if (GetRawInputData(hRawInput, RID_INPUT, IntPtr.Zero, ref size, headerSize) != 0 || size == 0)
            return;

        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(hRawInput, RID_INPUT, buffer, ref size, headerSize) != size)
                return;

            RAWINPUTHEADER header = Marshal.PtrToStructure<RAWINPUTHEADER>(buffer);
            if (header.dwType != RIM_TYPEHID) return;

            IntPtr pHid = IntPtr.Add(buffer, (int)headerSize);
            RAWHID rawHid = Marshal.PtrToStructure<RAWHID>(pHid);

            if (rawHid.dwSizeHid == 0 || rawHid.dwCount == 0) return;

            IntPtr pReport = IntPtr.Add(pHid, Marshal.OffsetOf<RAWHID>("bRawData").ToInt32());
            uint reportSize = rawHid.dwSizeHid;

            DeviceTouchInfo? devInfo = GetOrLoadDeviceInfo(header.hDevice);
            if (devInfo == null || devInfo.PreparsedData == IntPtr.Zero) return;

            var contacts = new List<TouchpadContact>();
            long timestampMs = Environment.TickCount64;

            for (int i = 0; i < devInfo.ContactLinkCollections.Count; i++)
            {
                ushort linkCol = devInfo.ContactLinkCollections[i];

                // Check Tip Switch
                bool isTipDown = false;
                ushort[] buttonList = new ushort[8];
                uint buttonCount = (uint)buttonList.Length;
                if (HidP_GetUsages(0 /* HidP_Input */, HID_USAGE_PAGE_DIGITIZER, linkCol, buttonList, ref buttonCount, devInfo.PreparsedData, pReport, reportSize) >= 0)
                {
                    for (int b = 0; b < buttonCount; b++)
                    {
                        if (buttonList[b] == HID_USAGE_DIGITIZER_TIP_SWITCH)
                        {
                            isTipDown = true;
                            break;
                        }
                    }
                }

                if (!isTipDown)
                {
                    if (HidP_GetUsageValue(0 /* HidP_Input */, HID_USAGE_PAGE_DIGITIZER, linkCol, HID_USAGE_DIGITIZER_TIP_SWITCH, out uint tipVal, devInfo.PreparsedData, pReport, reportSize) >= 0)
                    {
                        if (tipVal != 0) isTipDown = true;
                    }
                }

                if (isTipDown)
                {
                    uint contactId = (uint)i;
                    HidP_GetUsageValue(0, HID_USAGE_PAGE_DIGITIZER, linkCol, HID_USAGE_DIGITIZER_CONTACT_ID, out contactId, devInfo.PreparsedData, pReport, reportSize);

                    if (HidP_GetUsageValue(0, HID_USAGE_PAGE_GENERIC, linkCol, HID_USAGE_GENERIC_X, out uint xVal, devInfo.PreparsedData, pReport, reportSize) >= 0 &&
                        HidP_GetUsageValue(0, HID_USAGE_PAGE_GENERIC, linkCol, HID_USAGE_GENERIC_Y, out uint yVal, devInfo.PreparsedData, pReport, reportSize) >= 0)
                    {
                        double normX = devInfo.MaxX > 0 ? (double)xVal / devInfo.MaxX : 0.0;
                        double normY = devInfo.MaxY > 0 ? (double)yVal / devInfo.MaxY : 0.0;

                        contacts.Add(new TouchpadContact((int)contactId, normX, normY, (int)xVal, (int)yVal));
                    }
                }
            }

            _recognizer.ProcessContacts(contacts, timestampMs);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private DeviceTouchInfo? GetOrLoadDeviceInfo(IntPtr hDevice)
    {
        if (hDevice == IntPtr.Zero) return null;

        if (_deviceInfoCache.TryGetValue(hDevice, out var info))
            return info;

        uint pcbSize = 0;
        GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, IntPtr.Zero, ref pcbSize);
        if (pcbSize == 0) return null;

        IntPtr pData = Marshal.AllocHGlobal((int)pcbSize);
        if (GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, pData, ref pcbSize) == uint.MaxValue)
        {
            Marshal.FreeHGlobal(pData);
            return null;
        }

        if (HidP_GetCaps(pData, out HIDP_CAPS caps) < 0)
        {
            Marshal.FreeHGlobal(pData);
            return null;
        }

        var devInfo = new DeviceTouchInfo
        {
            PreparsedData = pData,
            PreparsedDataSize = pcbSize
        };

        if (caps.NumberInputValueCaps > 0)
        {
            ushort numValCaps = caps.NumberInputValueCaps;
            var valCaps = new HIDP_VALUE_CAPS[numValCaps];
            if (HidP_GetValueCaps(0 /* HidP_Input */, valCaps, ref numValCaps, pData) >= 0)
            {
                var collectionsWithX = new HashSet<ushort>();
                var collectionsWithY = new HashSet<ushort>();

                for (int i = 0; i < numValCaps; i++)
                {
                    ref var vc = ref valCaps[i];
                    if (vc.UsagePage == HID_USAGE_PAGE_GENERIC)
                    {
                        if (vc.Usage == HID_USAGE_GENERIC_X)
                        {
                            collectionsWithX.Add(vc.LinkCollection);
                            if (vc.LogicalMax > 0) devInfo.MaxX = Math.Max(devInfo.MaxX, vc.LogicalMax);
                        }
                        else if (vc.Usage == HID_USAGE_GENERIC_Y)
                        {
                            collectionsWithY.Add(vc.LinkCollection);
                            if (vc.LogicalMax > 0) devInfo.MaxY = Math.Max(devInfo.MaxY, vc.LogicalMax);
                        }
                    }
                }

                foreach (var col in collectionsWithX)
                {
                    if (collectionsWithY.Contains(col))
                    {
                        devInfo.ContactLinkCollections.Add(col);
                    }
                }
            }
        }

        _deviceInfoCache[hDevice] = devInfo;
        return devInfo;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            if (_hwnd != IntPtr.Zero)
            {
                RAWINPUTDEVICE[] rid = new RAWINPUTDEVICE[1];
                rid[0].usUsagePage = HID_USAGE_PAGE_DIGITIZER;
                rid[0].usUsage = HID_USAGE_DIGITIZER_TOUCH_PAD;
                rid[0].dwFlags = RIDEV_REMOVE;
                rid[0].hwndTarget = IntPtr.Zero;
                RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());

                DestroyWindow(_hwnd);
                _hwnd = IntPtr.Zero;
            }

            if (!string.IsNullOrEmpty(_className))
            {
                UnregisterClass(_className, GetModuleHandle(null));
            }

            foreach (var kvp in _deviceInfoCache)
            {
                if (kvp.Value.PreparsedData != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(kvp.Value.PreparsedData);
                    kvp.Value.PreparsedData = IntPtr.Zero;
                }
            }
            _deviceInfoCache.Clear();
        }
        catch { }
    }
}
