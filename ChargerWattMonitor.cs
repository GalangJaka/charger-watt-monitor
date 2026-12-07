using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ChargerWattMonitor
{
    internal static class NativeMethods
    {
        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HTCAPTION = 0x2;

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int nvmlInit_v2();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int nvmlShutdown();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int nvmlDeviceGetCount_v2(out uint deviceCount);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint powerMilliwatts);

        public static readonly Guid GUID_DEVCLASS_BATTERY = new Guid("72631e54-78a4-11d0-bcf7-00aa00b7b32a");
        public const uint DIGCF_PRESENT = 0x02;
        public const uint DIGCF_DEVICEINTERFACE = 0x10;
        public const uint GENERIC_READ = 0x80000000;
        public const uint FILE_SHARE_READ = 0x01;
        public const uint FILE_SHARE_WRITE = 0x02;
        public const uint OPEN_EXISTING = 3;
        public const uint IOCTL_BATTERY_QUERY_TAG = 0x294040;
        public const uint IOCTL_BATTERY_QUERY_INFORMATION = 0x294044;
        public const uint IOCTL_BATTERY_QUERY_STATUS = 0x29404C;
        public const uint BATTERY_POWER_ON_LINE = 0x00000001;
        public const uint BATTERY_DISCHARGING = 0x00000002;
        public const uint BATTERY_CHARGING = 0x00000004;

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BATTERY_WAIT_STATUS
        {
            public uint BatteryTag;
            public uint Timeout;
            public uint PowerState;
            public uint LowCapacity;
            public uint HighCapacity;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BATTERY_STATUS
        {
            public uint PowerState;
            public uint Capacity;
            public uint Voltage;
            public int Rate;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BATTERY_QUERY_INFORMATION
        {
            public uint BatteryTag;
            public int InformationLevel;
            public int AtRate;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BATTERY_INFORMATION
        {
            public uint Capabilities;
            public byte Technology;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
            public byte[] Reserved;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
            public byte[] Chemistry;
            public uint DesignedCapacity;
            public uint FullChargedCapacity;
            public uint DefaultAlert1;
            public uint DefaultAlert2;
            public uint CriticalBias;
            public uint CycleCount;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, int deviceInterfaceDetailDataSize, out int requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(IntPtr hDevice, uint ioControlCode, IntPtr inBuffer, int inBufferSize, IntPtr outBuffer, int outBufferSize, out int bytesReturned, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);
    }

    internal sealed class PowerReading
    {
        public bool PowerOnline;
        public bool Charging;
        public bool Discharging;
        public int BatteryPercent;
        public double CpuPkgWatts;
        public double GpuWatts;
        public bool GpuPolled;
        public double DisplayWatts;
        public double BaseBoardWatts;
        public double OtherWatts;
        public double SystemLoadWatts;
        public double ChargeWatts;
        public double DischargeWatts;
        public double BatteryNetWatts;
        public double RawChargerWatts;
        public double ChargerWatts;
        public int Brightness;
        public DateTime Timestamp;
    }

    internal sealed class AppConfig
    {
        public double BaseBoardWatts = 5.0;
        public bool TopMost = true;
        public int WindowX = int.MinValue;
        public int WindowY = int.MinValue;

        private readonly string _path;

        public AppConfig(string path)
        {
            _path = path;
            Load();
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(_path)) return;
                string[] lines = File.ReadAllLines(_path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    if (key.Equals("BaseBoardWatts", StringComparison.OrdinalIgnoreCase))
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                        {
                            if (d >= 1.0 && d <= 25.0) BaseBoardWatts = d;
                        }
                    }
                    else if (key.Equals("TopMost", StringComparison.OrdinalIgnoreCase))
                    {
                        bool b;
                        if (bool.TryParse(val, out b)) TopMost = b;
                    }
                    else if (key.Equals("WindowX", StringComparison.OrdinalIgnoreCase))
                    {
                        int x;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out x)) WindowX = x;
                    }
                    else if (key.Equals("WindowY", StringComparison.OrdinalIgnoreCase))
                    {
                        int y;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out y)) WindowY = y;
                    }
                }
            }
            catch
            {
            }
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("BaseBoardWatts=" + BaseBoardWatts.ToString("0.00", CultureInfo.InvariantCulture));
                sb.AppendLine("TopMost=" + TopMost.ToString());
                if (WindowX != int.MinValue && WindowY != int.MinValue)
                {
                    sb.AppendLine("WindowX=" + WindowX.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("WindowY=" + WindowY.ToString(CultureInfo.InvariantCulture));
                }
                File.WriteAllText(_path, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
            }
        }
    }

    internal sealed class PowerSensorReader : IDisposable
    {
        private readonly AppConfig _config;
        private PerformanceCounter _cpuPkgCounter;
        private bool _nvmlInitialized;
        private bool _nvmlUnavailable;
        private IntPtr _batteryHandle = IntPtr.Zero;
        private uint _batteryTag;
        private int _cachedBrightness = 50;
        private DateTime _lastBrightnessRead = DateTime.MinValue;
        private double _cachedFullCapacityMwh;
        private DateTime _lastFullCapRead = DateTime.MinValue;
        private bool _hasPrevCharger;
        private bool _prevPowerOnline;
        private double _smoothedChargerWatts;
        private bool _disposed;

        public PowerSensorReader(AppConfig config)
        {
            _config = config;
            InitCpuCounter();
        }

        private void InitCpuCounter()
        {
            try
            {
                string instanceName = "RAPL_Package0_PKG";
                try
                {
                    PerformanceCounterCategory cat = new PerformanceCounterCategory("Energy Meter");
                    string[] instances = cat.GetInstanceNames();
                    for (int i = 0; i < instances.Length; i++)
                    {
                        if (instances[i].EndsWith("_PKG", StringComparison.OrdinalIgnoreCase))
                        {
                            instanceName = instances[i];
                            break;
                        }
                    }
                }
                catch
                {
                }

                _cpuPkgCounter = new PerformanceCounter("Energy Meter", "Power", instanceName, true);
                _cpuPkgCounter.NextValue();
            }
            catch
            {
                if (_cpuPkgCounter != null)
                {
                    _cpuPkgCounter.Dispose();
                    _cpuPkgCounter = null;
                }
            }
        }

        private double ReadCpuPkgWatts()
        {
            if (_cpuPkgCounter == null) return 0.0;
            try
            {
                float mw = _cpuPkgCounter.NextValue();
                if (float.IsNaN(mw) || float.IsInfinity(mw) || mw < 0f || mw > 500000f) return 0.0;
                return mw / 1000.0;
            }
            catch
            {
                return 0.0;
            }
        }

        private void EnsureNvmlShutdown()
        {
            if (_nvmlInitialized)
            {
                try
                {
                    NativeMethods.nvmlShutdown();
                }
                catch
                {
                }
                _nvmlInitialized = false;
            }
        }

        private double ReadGpuWatts()
        {
            if (_nvmlUnavailable) return 0.0;
            try
            {
                if (!_nvmlInitialized)
                {
                    int initRes = NativeMethods.nvmlInit_v2();
                    if (initRes != 0)
                    {
                        return 0.0;
                    }
                    _nvmlInitialized = true;
                }

                uint count = 0;
                if (NativeMethods.nvmlDeviceGetCount_v2(out count) != 0 || count == 0)
                {
                    return 0.0;
                }

                double totalMw = 0.0;
                for (uint i = 0; i < count; i++)
                {
                    IntPtr handle;
                    if (NativeMethods.nvmlDeviceGetHandleByIndex_v2(i, out handle) == 0 && handle != IntPtr.Zero)
                    {
                        uint mw;
                        if (NativeMethods.nvmlDeviceGetPowerUsage(handle, out mw) == 0 && mw < 500000)
                        {
                            totalMw += mw;
                        }
                    }
                }
                return totalMw / 1000.0;
            }
            catch (DllNotFoundException)
            {
                _nvmlUnavailable = true;
                return 0.0;
            }
            catch (BadImageFormatException)
            {
                _nvmlUnavailable = true;
                return 0.0;
            }
            catch
            {
                EnsureNvmlShutdown();
                return 0.0;
            }
        }

        private void CloseBatteryHandle()
        {
            if (_batteryHandle != IntPtr.Zero && _batteryHandle != new IntPtr(-1))
            {
                try { NativeMethods.CloseHandle(_batteryHandle); } catch { }
            }
            _batteryHandle = IntPtr.Zero;
            _batteryTag = 0;
        }

        private bool EnsureBatteryHandle()
        {
            if (_batteryHandle != IntPtr.Zero && _batteryHandle != new IntPtr(-1) && _batteryTag != 0)
            {
                return true;
            }
            CloseBatteryHandle();

            Guid battGuid = NativeMethods.GUID_DEVCLASS_BATTERY;
            IntPtr hdev = NativeMethods.SetupDiGetClassDevs(
                ref battGuid, IntPtr.Zero, IntPtr.Zero,
                NativeMethods.DIGCF_PRESENT | NativeMethods.DIGCF_DEVICEINTERFACE);

            if (hdev == IntPtr.Zero || hdev == new IntPtr(-1)) return false;

            try
            {
                NativeMethods.SP_DEVICE_INTERFACE_DATA did = new NativeMethods.SP_DEVICE_INTERFACE_DATA();
                did.cbSize = Marshal.SizeOf(typeof(NativeMethods.SP_DEVICE_INTERFACE_DATA));

                if (!NativeMethods.SetupDiEnumDeviceInterfaces(hdev, IntPtr.Zero, ref battGuid, 0, ref did))
                {
                    return false;
                }

                int requiredSize = 0;
                NativeMethods.SetupDiGetDeviceInterfaceDetail(hdev, ref did, IntPtr.Zero, 0, out requiredSize, IntPtr.Zero);
                if (requiredSize <= 0) return false;

                IntPtr detailPtr = Marshal.AllocHGlobal(requiredSize);
                try
                {
                    Marshal.WriteInt32(detailPtr, IntPtr.Size == 8 ? 8 : 6);
                    int dummy;
                    if (!NativeMethods.SetupDiGetDeviceInterfaceDetail(hdev, ref did, detailPtr, requiredSize, out dummy, IntPtr.Zero))
                    {
                        return false;
                    }

                    string devicePath = Marshal.PtrToStringUni(new IntPtr(detailPtr.ToInt64() + 4));
                    IntPtr h = NativeMethods.CreateFile(
                        devicePath,
                        NativeMethods.GENERIC_READ,
                        NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                        IntPtr.Zero,
                        NativeMethods.OPEN_EXISTING,
                        0,
                        IntPtr.Zero);

                    if (h == IntPtr.Zero || h == new IntPtr(-1)) return false;

                    uint tag = 0;
                    int bytesRet = 0;
                    IntPtr waitBuf = Marshal.AllocHGlobal(4);
                    IntPtr tagBuf = Marshal.AllocHGlobal(4);
                    try
                    {
                        Marshal.WriteInt32(waitBuf, 0);
                        if (NativeMethods.DeviceIoControl(h, NativeMethods.IOCTL_BATTERY_QUERY_TAG, waitBuf, 4, tagBuf, 4, out bytesRet, IntPtr.Zero))
                        {
                            tag = (uint)Marshal.ReadInt32(tagBuf);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(waitBuf);
                        Marshal.FreeHGlobal(tagBuf);
                    }

                    if (tag == 0)
                    {
                        NativeMethods.CloseHandle(h);
                        return false;
                    }

                    _batteryHandle = h;
                    _batteryTag = tag;
                    return true;
                }
                finally
                {
                    Marshal.FreeHGlobal(detailPtr);
                }
            }
            catch
            {
                CloseBatteryHandle();
                return false;
            }
            finally
            {
                NativeMethods.SetupDiDestroyDeviceInfoList(hdev);
            }
        }

        private bool TryReadBatteryIoctl(
            out bool powerOnline,
            out bool charging,
            out bool discharging,
            out double chargeWatts,
            out double dischargeWatts,
            out int batteryPercent)
        {
            powerOnline = false;
            charging = false;
            discharging = false;
            chargeWatts = 0.0;
            dischargeWatts = 0.0;
            batteryPercent = 0;

            if (!EnsureBatteryHandle()) return false;

            try
            {
                if (_cachedFullCapacityMwh <= 0.0 || (DateTime.UtcNow - _lastFullCapRead).TotalSeconds >= 60.0)
                {
                    NativeMethods.BATTERY_QUERY_INFORMATION bqi = new NativeMethods.BATTERY_QUERY_INFORMATION();
                    bqi.BatteryTag = _batteryTag;
                    bqi.InformationLevel = 0;
                    bqi.AtRate = 0;

                    int inSize = Marshal.SizeOf(typeof(NativeMethods.BATTERY_QUERY_INFORMATION));
                    int outSize = Marshal.SizeOf(typeof(NativeMethods.BATTERY_INFORMATION));
                    IntPtr inPtr = Marshal.AllocHGlobal(inSize);
                    IntPtr outPtr = Marshal.AllocHGlobal(outSize);
                    try
                    {
                        Marshal.StructureToPtr(bqi, inPtr, false);
                        int bytesRet;
                        if (NativeMethods.DeviceIoControl(_batteryHandle, NativeMethods.IOCTL_BATTERY_QUERY_INFORMATION, inPtr, inSize, outPtr, outSize, out bytesRet, IntPtr.Zero))
                        {
                            NativeMethods.BATTERY_INFORMATION bi = (NativeMethods.BATTERY_INFORMATION)Marshal.PtrToStructure(outPtr, typeof(NativeMethods.BATTERY_INFORMATION));
                            if (bi.FullChargedCapacity > 0 && bi.FullChargedCapacity < 500000)
                            {
                                _cachedFullCapacityMwh = bi.FullChargedCapacity;
                                _lastFullCapRead = DateTime.UtcNow;
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(inPtr);
                        Marshal.FreeHGlobal(outPtr);
                    }
                }

                NativeMethods.BATTERY_WAIT_STATUS bws = new NativeMethods.BATTERY_WAIT_STATUS();
                bws.BatteryTag = _batteryTag;

                int waitSize = Marshal.SizeOf(typeof(NativeMethods.BATTERY_WAIT_STATUS));
                int statSize = Marshal.SizeOf(typeof(NativeMethods.BATTERY_STATUS));
                IntPtr waitPtr = Marshal.AllocHGlobal(waitSize);
                IntPtr statPtr = Marshal.AllocHGlobal(statSize);
                try
                {
                    Marshal.StructureToPtr(bws, waitPtr, false);
                    int bytesRet;
                    if (!NativeMethods.DeviceIoControl(_batteryHandle, NativeMethods.IOCTL_BATTERY_QUERY_STATUS, waitPtr, waitSize, statPtr, statSize, out bytesRet, IntPtr.Zero))
                    {
                        CloseBatteryHandle();
                        return false;
                    }

                    NativeMethods.BATTERY_STATUS bs = (NativeMethods.BATTERY_STATUS)Marshal.PtrToStructure(statPtr, typeof(NativeMethods.BATTERY_STATUS));
                    powerOnline = (bs.PowerState & NativeMethods.BATTERY_POWER_ON_LINE) != 0;
                    charging = (bs.PowerState & NativeMethods.BATTERY_CHARGING) != 0;
                    discharging = (bs.PowerState & NativeMethods.BATTERY_DISCHARGING) != 0;

                    if (bs.Rate != int.MinValue)
                    {
                        if (bs.Rate > 0 && bs.Rate < 500000)
                        {
                            chargeWatts = bs.Rate / 1000.0;
                        }
                        else if (bs.Rate < 0 && bs.Rate > -500000)
                        {
                            dischargeWatts = (-bs.Rate) / 1000.0;
                        }
                    }

                    if (_cachedFullCapacityMwh > 0.0 && bs.Capacity < 500000)
                    {
                        int pct = (int)Math.Round((bs.Capacity / _cachedFullCapacityMwh) * 100.0);
                        if (pct < 0) pct = 0;
                        if (pct > 100) pct = 100;
                        batteryPercent = pct;
                    }
                    else
                    {
                        PowerStatus ps = SystemInformation.PowerStatus;
                        batteryPercent = ps.BatteryLifePercent <= 1.0f ? (int)Math.Round(ps.BatteryLifePercent * 100.0) : 0;
                    }
                    return true;
                }
                finally
                {
                    Marshal.FreeHGlobal(waitPtr);
                    Marshal.FreeHGlobal(statPtr);
                }
            }
            catch
            {
                CloseBatteryHandle();
                return false;
            }
        }

        private void ReadBatteryFast(
            out bool powerOnline,
            out bool charging,
            out bool discharging,
            out double chargeWatts,
            out double dischargeWatts,
            out int batteryPercent)
        {
            if (TryReadBatteryIoctl(out powerOnline, out charging, out discharging, out chargeWatts, out dischargeWatts, out batteryPercent))
            {
                return;
            }

            PowerStatus ps = SystemInformation.PowerStatus;
            powerOnline = (ps.PowerLineStatus == PowerLineStatus.Online);
            charging = (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0;
            discharging = !powerOnline;
            chargeWatts = 0.0;
            dischargeWatts = 0.0;
            batteryPercent = ps.BatteryLifePercent <= 1.0f ? (int)Math.Round(ps.BatteryLifePercent * 100.0) : 0;

            double remainingMwh = -1.0;

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\wmi",
                    "SELECT PowerOnline, Charging, Discharging, ChargeRate, DischargeRate, RemainingCapacity FROM BatteryStatus"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        using (obj)
                        {
                            if (obj["PowerOnline"] != null) powerOnline = Convert.ToBoolean(obj["PowerOnline"]);
                            if (obj["Charging"] != null) charging = Convert.ToBoolean(obj["Charging"]);
                            if (obj["Discharging"] != null) discharging = Convert.ToBoolean(obj["Discharging"]);

                            double cr = obj["ChargeRate"] != null ? Convert.ToDouble(obj["ChargeRate"]) : 0.0;
                            double dr = obj["DischargeRate"] != null ? Convert.ToDouble(obj["DischargeRate"]) : 0.0;

                            if (cr >= 500000.0 || cr < 0.0) cr = 0.0;
                            if (dr >= 500000.0 || dr < 0.0) dr = 0.0;

                            chargeWatts = cr / 1000.0;
                            dischargeWatts = dr / 1000.0;

                            if (obj["RemainingCapacity"] != null)
                            {
                                double rem = Convert.ToDouble(obj["RemainingCapacity"]);
                                if (rem >= 0.0 && rem < 500000.0) remainingMwh = rem;
                            }
                            break;
                        }
                    }
                }
            }
            catch
            {
            }

            if ((DateTime.UtcNow - _lastFullCapRead).TotalSeconds >= 60.0 || _cachedFullCapacityMwh <= 0.0)
            {
                try
                {
                    using (ManagementObjectSearcher capSearcher = new ManagementObjectSearcher(
                        "root\\wmi",
                        "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity"))
                    {
                        foreach (ManagementObject obj in capSearcher.Get())
                        {
                            using (obj)
                            {
                                if (obj["FullChargedCapacity"] != null)
                                {
                                    double fc = Convert.ToDouble(obj["FullChargedCapacity"]);
                                    if (fc > 0.0 && fc < 500000.0)
                                    {
                                        _cachedFullCapacityMwh = fc;
                                        _lastFullCapRead = DateTime.UtcNow;
                                    }
                                }
                                break;
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            if (remainingMwh >= 0.0 && _cachedFullCapacityMwh > 0.0)
            {
                int pct = (int)Math.Round((remainingMwh / _cachedFullCapacityMwh) * 100.0);
                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;
                batteryPercent = pct;
            }
        }

        private int ReadBrightness()
        {
            if ((DateTime.UtcNow - _lastBrightnessRead).TotalSeconds < 15.0)
            {
                return _cachedBrightness;
            }
            _lastBrightnessRead = DateTime.UtcNow;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\wmi",
                    "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        using (obj)
                        {
                            if (obj["CurrentBrightness"] != null)
                            {
                                int b = Convert.ToInt32(obj["CurrentBrightness"]);
                                if (b >= 0 && b <= 100)
                                {
                                    _cachedBrightness = b;
                                    return b;
                                }
                            }
                            break;
                        }
                    }
                }
            }
            catch
            {
            }
            return _cachedBrightness;
        }

        public PowerReading Read(bool forceGpu)
        {
            bool powerOnline;
            bool charging;
            bool discharging;
            double chargeWatts;
            double dischargeWatts;
            int batteryPercent;
            ReadBatteryFast(out powerOnline, out charging, out discharging, out chargeWatts, out dischargeWatts, out batteryPercent);

            double cpuPkgWatts = ReadCpuPkgWatts();
            int brightness = ReadBrightness();
            double displayWatts = 1.5 + (brightness / 100.0) * 5.5;
            double baseBoardWatts = _config.BaseBoardWatts;
            double otherWatts = baseBoardWatts + displayWatts;

            double gpuWatts = 0.0;
            bool gpuPolled = false;
            if (powerOnline || forceGpu)
            {
                gpuWatts = ReadGpuWatts();
                gpuPolled = true;
            }
            else
            {
                EnsureNvmlShutdown();
            }

            double batteryNetWatts = chargeWatts - dischargeWatts;
            double systemLoadWatts;
            double rawChargerWatts;

            if (powerOnline)
            {
                systemLoadWatts = cpuPkgWatts + gpuWatts + otherWatts;
                rawChargerWatts = Math.Max(0.0, systemLoadWatts + batteryNetWatts);
            }
            else
            {
                systemLoadWatts = dischargeWatts > 0.0 ? dischargeWatts : (cpuPkgWatts + otherWatts);
                rawChargerWatts = 0.0;
            }

            if (!_hasPrevCharger || _prevPowerOnline != powerOnline)
            {
                _smoothedChargerWatts = rawChargerWatts;
                _hasPrevCharger = true;
                _prevPowerOnline = powerOnline;
            }
            else if (!powerOnline)
            {
                _smoothedChargerWatts = 0.0;
            }
            else
            {
                _smoothedChargerWatts = (0.65 * rawChargerWatts) + (0.35 * _smoothedChargerWatts);
            }

            PowerReading reading = new PowerReading();
            reading.PowerOnline = powerOnline;
            reading.Charging = charging;
            reading.Discharging = discharging;
            reading.BatteryPercent = batteryPercent;
            reading.CpuPkgWatts = cpuPkgWatts;
            reading.GpuWatts = gpuWatts;
            reading.GpuPolled = gpuPolled;
            reading.DisplayWatts = displayWatts;
            reading.BaseBoardWatts = baseBoardWatts;
            reading.OtherWatts = otherWatts;
            reading.SystemLoadWatts = systemLoadWatts;
            reading.ChargeWatts = chargeWatts;
            reading.DischargeWatts = dischargeWatts;
            reading.BatteryNetWatts = batteryNetWatts;
            reading.RawChargerWatts = rawChargerWatts;
            reading.ChargerWatts = _smoothedChargerWatts;
            reading.Brightness = brightness;
            reading.Timestamp = DateTime.Now;
            return reading;
        }

        public bool CalibrateOnBattery(out double calibratedBaseBoard, out string message)
        {
            PowerReading r = Read(true);
            calibratedBaseBoard = _config.BaseBoardWatts;

            if (r.PowerOnline)
            {
                message = "Cabut charger terlebih dahulu agar kalibrasi bisa mengukur pemakaian baterai murni.";
                return false;
            }

            if (r.DischargeWatts <= 0.5)
            {
                message = "Sensor discharge baterai sedang bernilai 0 W. Tunggu beberapa detik lalu coba lagi.";
                return false;
            }

            double measuredBase = r.DischargeWatts - r.CpuPkgWatts - r.GpuWatts - r.DisplayWatts;
            if (measuredBase < 1.0) measuredBase = 1.0;
            if (measuredBase > 25.0) measuredBase = 25.0;

            _config.BaseBoardWatts = Math.Round(measuredBase, 2);
            _config.Save();
            calibratedBaseBoard = _config.BaseBoardWatts;

            message = string.Format(
                CultureInfo.InvariantCulture,
                "Kalibrasi berhasil! Daya dasar board diset ke {0:0.0} W (Total Lainnya ~{1:0.0} W).",
                _config.BaseBoardWatts,
                _config.BaseBoardWatts + r.DisplayWatts);
            return true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CloseBatteryHandle();
            EnsureNvmlShutdown();
            if (_cpuPkgCounter != null)
            {
                _cpuPkgCounter.Dispose();
                _cpuPkgCounter = null;
            }
        }
    }

    internal sealed class MonitorForm : Form
    {
        private readonly AppConfig _config;
        private readonly PowerSensorReader _reader;
        private readonly NotifyIcon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ContextMenuStrip _gearMenu;
        private readonly ToolStripMenuItem _pinMenuItem;
        private readonly ToolStripMenuItem _trayPinMenuItem;

        private Thread _pollThread;
        private volatile bool _stopping;
        private readonly ManualResetEvent _wakeEvent = new ManualResetEvent(false);

        private PowerReading _latest;
        private double _peakWatts;
        private IntPtr _currentTrayHIcon = IntPtr.Zero;
        private string _lastTrayKey;
        private bool _reallyClose;

        // UI Controls
        private Label _lblTitle;
        private Button _btnPin;
        private Button _btnMin;
        private Button _btnClose;
        private Label _lblHeroWatt;
        private Label _lblMode;
        private Label _lblSystemLine;
        private Label _lblBatteryLine;
        private Label _lblPeak;
        private LinkLabel _lnkReset;
        private Button _btnGear;
        private Color _statusDotColor = Color.FromArgb(148, 163, 184);

        private float _scale = 1.0f;

        private static readonly Color BgColor = Color.FromArgb(20, 24, 32);
        private static readonly Color BorderColor = Color.FromArgb(43, 52, 69);
        private static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
        private static readonly Color TextMuted = Color.FromArgb(100, 116, 139);
        private static readonly Color AccentGreen = Color.FromArgb(52, 211, 153);
        private static readonly Color AccentBlue = Color.FromArgb(56, 189, 248);
        private static readonly Color AccentAmber = Color.FromArgb(251, 191, 36);
        private static readonly Color AccentGray = Color.FromArgb(148, 163, 184);

        public MonitorForm(AppConfig config, PowerSensorReader reader)
        {
            _config = config;
            _reader = reader;

            using (Graphics g = CreateGraphics())
            {
                _scale = g.DpiX / 96.0f;
            }

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = _config.TopMost;
            BackColor = BgColor;
            DoubleBuffered = true;
            Size = new Size(S(352), S(162));

            InitLocation();
            BuildUi();

            _trayMenu = BuildTrayMenu(out _trayPinMenuItem);
            _gearMenu = BuildGearMenu(out _pinMenuItem);

            _trayIcon = new NotifyIcon();
            _trayIcon.Text = "Charger Watt Monitor";
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.MouseClick += TrayIcon_MouseClick;
            UpdateTrayIcon(0.0, false);

            MouseDown += DragSurface_MouseDown;
            Paint += MonitorForm_Paint;
        }

        private int S(int px)
        {
            return (int)Math.Round(px * _scale);
        }

        private void InitLocation()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = _config.WindowX;
            int y = _config.WindowY;

            if (x == int.MinValue || y == int.MinValue || !IsVisibleOnAnyScreen(x, y))
            {
                x = wa.Right - Width - S(18);
                y = wa.Bottom - Height - S(18);
            }
            Location = new Point(x, y);
        }

        private bool IsVisibleOnAnyScreen(int x, int y)
        {
            Rectangle rect = new Rectangle(x, y, Width, Height);
            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                if (screens[i].WorkingArea.IntersectsWith(rect)) return true;
            }
            return false;
        }

        private void BuildUi()
        {
            Font titleFont = new Font("Segoe UI Semibold", 9.0f, FontStyle.Bold);
            Font btnFont = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            Font heroFont = new Font("Segoe UI", 26.0f, FontStyle.Bold);
            Font modeFont = new Font("Segoe UI Semibold", 8.8f, FontStyle.Regular);
            Font detailFont = new Font("Segoe UI", 8.6f, FontStyle.Regular);
            Font footerFont = new Font("Segoe UI", 8.3f, FontStyle.Regular);

            _lblTitle = new Label();
            _lblTitle.Text = "Charger Watt Monitor";
            _lblTitle.Font = titleFont;
            _lblTitle.ForeColor = TextSecondary;
            _lblTitle.BackColor = Color.Transparent;
            _lblTitle.AutoSize = true;
            _lblTitle.Location = new Point(S(26), S(10));
            _lblTitle.MouseDown += DragSurface_MouseDown;
            Controls.Add(_lblTitle);

            _btnPin = MakeHeaderButton("Pin", btnFont, S(248), S(7), S(34), S(22));
            _btnPin.Click += delegate { ToggleTopMost(); };
            Controls.Add(_btnPin);

            _btnMin = MakeHeaderButton("_", btnFont, S(286), S(7), S(26), S(22));
            _btnMin.Click += delegate { Hide(); };
            Controls.Add(_btnMin);

            _btnClose = MakeHeaderButton("X", btnFont, S(316), S(7), S(26), S(22));
            _btnClose.Click += delegate { CloseApp(); };
            Controls.Add(_btnClose);

            _lblHeroWatt = new Label();
            _lblHeroWatt.Text = "Membaca...";
            _lblHeroWatt.Font = heroFont;
            _lblHeroWatt.ForeColor = TextPrimary;
            _lblHeroWatt.BackColor = Color.Transparent;
            _lblHeroWatt.AutoSize = false;
            _lblHeroWatt.Size = new Size(S(328), S(44));
            _lblHeroWatt.Location = new Point(S(12), S(32));
            _lblHeroWatt.TextAlign = ContentAlignment.MiddleLeft;
            _lblHeroWatt.MouseDown += DragSurface_MouseDown;
            Controls.Add(_lblHeroWatt);

            _lblMode = new Label();
            _lblMode.Text = "Menghubungkan ke sensor daya...";
            _lblMode.Font = modeFont;
            _lblMode.ForeColor = AccentGray;
            _lblMode.BackColor = Color.Transparent;
            _lblMode.AutoSize = false;
            _lblMode.Size = new Size(S(328), S(20));
            _lblMode.Location = new Point(S(14), S(77));
            _lblMode.MouseDown += DragSurface_MouseDown;
            Controls.Add(_lblMode);

            _lblSystemLine = new Label();
            _lblSystemLine.Text = "Sistem: -- W";
            _lblSystemLine.Font = detailFont;
            _lblSystemLine.ForeColor = TextSecondary;
            _lblSystemLine.BackColor = Color.Transparent;
            _lblSystemLine.AutoSize = false;
            _lblSystemLine.Size = new Size(S(328), S(18));
            _lblSystemLine.Location = new Point(S(14), S(99));
            _lblSystemLine.MouseDown += DragSurface_MouseDown;
            Controls.Add(_lblSystemLine);

            _lblBatteryLine = new Label();
            _lblBatteryLine.Text = "Baterai: --%";
            _lblBatteryLine.Font = detailFont;
            _lblBatteryLine.ForeColor = TextSecondary;
            _lblBatteryLine.BackColor = Color.Transparent;
            _lblBatteryLine.AutoSize = false;
            _lblBatteryLine.Size = new Size(S(328), S(18));
            _lblBatteryLine.Location = new Point(S(14), S(117));
            _lblBatteryLine.MouseDown += DragSurface_MouseDown;
            Controls.Add(_lblBatteryLine);

            _lblPeak = new Label();
            _lblPeak.Text = "Peak: 0.0 W";
            _lblPeak.Font = footerFont;
            _lblPeak.ForeColor = TextMuted;
            _lblPeak.BackColor = Color.Transparent;
            _lblPeak.AutoSize = true;
            _lblPeak.Location = new Point(S(14), S(138));
            _lblPeak.MouseDown += DragSurface_MouseDown;
            Controls.Add(_lblPeak);

            _lnkReset = new LinkLabel();
            _lnkReset.Text = "Reset";
            _lnkReset.Font = footerFont;
            _lnkReset.LinkColor = AccentBlue;
            _lnkReset.ActiveLinkColor = TextPrimary;
            _lnkReset.VisitedLinkColor = AccentBlue;
            _lnkReset.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkReset.BackColor = Color.Transparent;
            _lnkReset.AutoSize = true;
            _lnkReset.Location = new Point(S(96), S(138));
            _lnkReset.LinkClicked += delegate
            {
                _peakWatts = _latest != null ? _latest.ChargerWatts : 0.0;
                _lblPeak.Text = string.Format(CultureInfo.InvariantCulture, "Peak: {0:0.0} W", _peakWatts);
            };
            Controls.Add(_lnkReset);

            _btnGear = MakeHeaderButton("Opsi", footerFont, S(296), S(135), S(46), S(21));
            _btnGear.Click += delegate
            {
                _gearMenu.Show(_btnGear, new Point(0, _btnGear.Height));
            };
            Controls.Add(_btnGear);

            RefreshPinUi();
        }

        private Button MakeHeaderButton(string text, Font font, int x, int y, int w, int h)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Font = font;
            btn.ForeColor = TextSecondary;
            btn.BackColor = Color.FromArgb(30, 36, 48);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(47, 57, 74);
            btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(60, 72, 94);
            btn.Location = new Point(x, y);
            btn.Size = new Size(w, h);
            btn.TabStop = false;
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        private ContextMenuStrip BuildGearMenu(out ToolStripMenuItem pinItem)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            pinItem = new ToolStripMenuItem("Always on Top (Pin)");
            pinItem.Checked = _config.TopMost;
            pinItem.Click += delegate { ToggleTopMost(); };
            menu.Items.Add(pinItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem incItem = new ToolStripMenuItem("Tambah Daya Dasar +1 W");
            incItem.Click += delegate { AdjustBaseBoard(1.0); };
            menu.Items.Add(incItem);

            ToolStripMenuItem decItem = new ToolStripMenuItem("Kurangi Daya Dasar -1 W");
            decItem.Click += delegate { AdjustBaseBoard(-1.0); };
            menu.Items.Add(decItem);

            ToolStripMenuItem resetBaseItem = new ToolStripMenuItem("Reset Daya Dasar (5 W)");
            resetBaseItem.Click += delegate
            {
                _config.BaseBoardWatts = 5.0;
                _config.Save();
                _wakeEvent.Set();
            };
            menu.Items.Add(resetBaseItem);

            ToolStripMenuItem calItem = new ToolStripMenuItem("Kalibrasi Otomatis (saat baterai)");
            calItem.Click += delegate { RunCalibration(); };
            menu.Items.Add(calItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem aboutItem = new ToolStripMenuItem("Tentang Rumus Sensor");
            aboutItem.Click += delegate { ShowAboutFormula(); };
            menu.Items.Add(aboutItem);

            return menu;
        }

        private ContextMenuStrip BuildTrayMenu(out ToolStripMenuItem trayPinItem)
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            ToolStripMenuItem showItem = new ToolStripMenuItem("Tampilkan / Sembunyikan Widget");
            showItem.Click += delegate { ToggleVisibility(); };
            menu.Items.Add(showItem);

            trayPinItem = new ToolStripMenuItem("Always on Top (Pin)");
            trayPinItem.Checked = _config.TopMost;
            trayPinItem.Click += delegate { ToggleTopMost(); };
            menu.Items.Add(trayPinItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Keluar");
            exitItem.Click += delegate { CloseApp(); };
            menu.Items.Add(exitItem);

            return menu;
        }

        private void AdjustBaseBoard(double delta)
        {
            double next = _config.BaseBoardWatts + delta;
            if (next < 1.0) next = 1.0;
            if (next > 25.0) next = 25.0;
            _config.BaseBoardWatts = Math.Round(next, 2);
            _config.Save();
            _wakeEvent.Set();
        }

        private void RunCalibration()
        {
            double calibrated;
            string msg;
            bool ok = _reader.CalibrateOnBattery(out calibrated, out msg);
            MessageBox.Show(
                this,
                msg,
                "Kalibrasi Sensor",
                MessageBoxButtons.OK,
                ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            _wakeEvent.Set();
        }

        private void ShowAboutFormula()
        {
            string info =
                "Charger Watt Monitor menghitung daya masuk charger secara real-time bahkan saat baterai penuh (AC Passthrough):\r\n\r\n" +
                "  Daya Charger = CPU (Intel RAPL) + GPU (NVIDIA NVML) + Lainnya + Netto Baterai\r\n\r\n" +
                "- CPU: Hardware Energy Meter (RAPL_Package0_PKG)\r\n" +
                "- GPU: NVIDIA NVML langsung (idle/sleep otomatis saat baterai)\r\n" +
                "- Lainnya: Daya dasar board (" + _config.BaseBoardWatts.ToString("0.0", CultureInfo.InvariantCulture) + " W) + layar sesuai brightness\r\n" +
                "- Netto Baterai: (+) jika mengisi, (0) jika passthrough/penuh, (-) jika baterai ikut menyuplai\r\n\r\n" +
                "Catatan: Efisiensi adaptor AC-DC di kepala charger (~85-90%) berarti daya listrik dari colokan dinding (AC) sedikit lebih tinggi dari daya DC yang masuk ke laptop.";
            MessageBox.Show(this, info, "Tentang Rumus Sensor", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ToggleTopMost()
        {
            _config.TopMost = !_config.TopMost;
            _config.Save();
            TopMost = _config.TopMost;
            RefreshPinUi();
        }

        private void RefreshPinUi()
        {
            if (_config.TopMost)
            {
                _btnPin.ForeColor = AccentBlue;
                _btnPin.BackColor = Color.FromArgb(24, 48, 68);
            }
            else
            {
                _btnPin.ForeColor = TextMuted;
                _btnPin.BackColor = Color.FromArgb(30, 36, 48);
            }
            if (_pinMenuItem != null) _pinMenuItem.Checked = _config.TopMost;
            if (_trayPinMenuItem != null) _trayPinMenuItem.Checked = _config.TopMost;
        }

        private void ToggleVisibility()
        {
            if (Visible)
            {
                Hide();
            }
            else
            {
                Show();
                Activate();
            }
        }

        private void CloseApp()
        {
            _reallyClose = true;
            Close();
        }

        private void TrayIcon_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ToggleVisibility();
            }
        }

        private void DragSurface_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, NativeMethods.HTCAPTION, 0);
                _config.WindowX = Location.X;
                _config.WindowY = Location.Y;
                _config.Save();
            }
        }

        private void MonitorForm_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (Pen borderPen = new Pen(BorderColor, 1f))
            {
                g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }

            int dotSize = S(8);
            using (SolidBrush dotBrush = new SolidBrush(_statusDotColor))
            {
                g.FillEllipse(dotBrush, S(12), S(14), dotSize, dotSize);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_pollThread == null)
            {
                _pollThread = new Thread(PollLoop);
                _pollThread.IsBackground = true;
                _pollThread.Start();
            }
        }

        private void PollLoop()
        {
            while (!_stopping)
            {
                try
                {
                    PowerReading r = _reader.Read(false);
                    if (!_stopping && IsHandleCreated)
                    {
                        BeginInvoke(new Action<PowerReading>(ApplyReading), r);
                    }
                }
                catch
                {
                }
                _wakeEvent.WaitOne(1500);
                _wakeEvent.Reset();
            }
        }

        private void ApplyReading(PowerReading r)
        {
            if (IsDisposed) return;
            _latest = r;

            if (r.PowerOnline && r.ChargerWatts > _peakWatts)
            {
                _peakWatts = r.ChargerWatts;
            }

            string modeText;
            Color dotColor;
            if (r.PowerOnline)
            {
                if (r.ChargeWatts > 0.5)
                {
                    modeText = "Daya Masuk Charger • Mengisi + Beban Sistem";
                    dotColor = AccentGreen;
                }
                else if (r.DischargeWatts > 0.5)
                {
                    modeText = "Daya Masuk Charger • Beban > Charger (Hybrid)";
                    dotColor = AccentAmber;
                }
                else
                {
                    modeText = "Daya Masuk Charger • Sumber Utama (AC Passthrough)";
                    dotColor = AccentBlue;
                }

                _lblHeroWatt.Text = string.Format(CultureInfo.InvariantCulture, "~{0:0.0} W", r.ChargerWatts);
                _lblHeroWatt.ForeColor = TextPrimary;
                _lblSystemLine.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Sistem: {0:0.0} W  (CPU {1:0.0} • GPU {2:0.0} • Lain ~{3:0.0})",
                    r.SystemLoadWatts, r.CpuPkgWatts, r.GpuWatts, r.OtherWatts);
            }
            else
            {
                modeText = string.Format(CultureInfo.InvariantCulture, "Charger Terlepas • Baterai ({0:0.0} W)", r.SystemLoadWatts);
                dotColor = AccentGray;

                _lblHeroWatt.Text = "0.0 W";
                _lblHeroWatt.ForeColor = AccentGray;
                _lblSystemLine.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Sistem: {0:0.0} W  (CPU {1:0.0} • GPU: hemat • Lain ~{2:0.0})",
                    r.SystemLoadWatts, r.CpuPkgWatts, r.OtherWatts);
            }

            _lblMode.Text = modeText;
            _lblMode.ForeColor = dotColor;

            if (dotColor != _statusDotColor)
            {
                _statusDotColor = dotColor;
                Invalidate(new Rectangle(S(10), S(12), S(14), S(14)));
            }

            string battFlow;
            if (r.BatteryNetWatts > 0.2)
            {
                battFlow = string.Format(CultureInfo.InvariantCulture, "+{0:0.0} W mengisi", r.BatteryNetWatts);
            }
            else if (r.BatteryNetWatts < -0.2)
            {
                battFlow = string.Format(CultureInfo.InvariantCulture, "{0:0.0} W terpakai", r.BatteryNetWatts);
            }
            else
            {
                battFlow = "0.0 W (standby/penuh)";
            }

            _lblBatteryLine.Text = string.Format(
                CultureInfo.InvariantCulture,
                "Baterai: {0}%  ({1})",
                r.BatteryPercent, battFlow);

            _lblPeak.Text = string.Format(CultureInfo.InvariantCulture, "Peak: {0:0.0} W", _peakWatts);

            string trayTip = r.PowerOnline
                ? string.Format(CultureInfo.InvariantCulture, "Charger: ~{0:0.0} W | Sistem: {1:0.0} W | Bat: {2}%", r.ChargerWatts, r.SystemLoadWatts, r.BatteryPercent)
                : string.Format(CultureInfo.InvariantCulture, "Baterai: {0:0.0} W | {1}% (Charger terlepas)", r.SystemLoadWatts, r.BatteryPercent);

            if (trayTip.Length > 63) trayTip = trayTip.Substring(0, 63);
            _trayIcon.Text = trayTip;

            UpdateTrayIcon(r.PowerOnline ? r.ChargerWatts : r.SystemLoadWatts, r.PowerOnline);
        }

        private void UpdateTrayIcon(double watts, bool pluggedIn)
        {
            int val = (int)Math.Round(watts);
            string text = pluggedIn ? val.ToString(CultureInfo.InvariantCulture) : "BAT";
            if (text.Length > 3) text = "99+";
            string key = (pluggedIn ? "1:" : "0:") + text;
            if (key == _lastTrayKey) return;
            _lastTrayKey = key;

            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.Transparent);

                Color bg = pluggedIn ? Color.FromArgb(16, 130, 96) : Color.FromArgb(71, 85, 105);
                using (SolidBrush b = new SolidBrush(bg))
                {
                    g.FillRectangle(b, 1, 1, 30, 30);
                }

                float fontSize = text.Length <= 2 ? 14.0f : 10.5f;
                using (Font f = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(text, f, tb, new RectangleF(0, 0, 32, 32), sf);
                }

                IntPtr newHIcon = bmp.GetHicon();
                Icon icon = Icon.FromHandle(newHIcon);
                _trayIcon.Icon = icon;

                if (_currentTrayHIcon != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(_currentTrayHIcon);
                }
                _currentTrayHIcon = newHIcon;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            _stopping = true;
            _wakeEvent.Set();
            if (_pollThread != null && _pollThread.IsAlive)
            {
                _pollThread.Join(1500);
            }

            _config.WindowX = Location.X;
            _config.WindowY = Location.Y;
            _config.Save();

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_currentTrayHIcon != IntPtr.Zero)
            {
                NativeMethods.DestroyIcon(_currentTrayHIcon);
                _currentTrayHIcon = IntPtr.Zero;
            }

            base.OnFormClosing(e);
        }
    }

    internal static class Program
    {
        private static void EnableDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                NativeMethods.SetProcessDpiAwarenessContext((IntPtr)(-4));
            }
            catch
            {
                try
                {
                    NativeMethods.SetProcessDPIAware();
                }
                catch
                {
                }
            }
        }

        private static string GetSnapshotArg(string[] args)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals("--snapshot", StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }

        private static void WriteSnapshot(string path, PowerReading r)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"powerOnline\": " + (r.PowerOnline ? "true" : "false") + ",");
            sb.AppendLine("  \"charging\": " + (r.Charging ? "true" : "false") + ",");
            sb.AppendLine("  \"discharging\": " + (r.Discharging ? "true" : "false") + ",");
            sb.AppendLine("  \"batteryPercent\": " + r.BatteryPercent.ToString(CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"cpuPkgWatts\": " + r.CpuPkgWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"gpuWatts\": " + r.GpuWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"gpuPolled\": " + (r.GpuPolled ? "true" : "false") + ",");
            sb.AppendLine("  \"brightness\": " + r.Brightness.ToString(CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"displayWatts\": " + r.DisplayWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"baseBoardWatts\": " + r.BaseBoardWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"otherWatts\": " + r.OtherWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"systemLoadWatts\": " + r.SystemLoadWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"chargeWatts\": " + r.ChargeWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"dischargeWatts\": " + r.DischargeWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"batteryNetWatts\": " + r.BatteryNetWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"rawChargerWatts\": " + r.RawChargerWatts.ToString("0.000", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"chargerWatts\": " + r.ChargerWatts.ToString("0.000", CultureInfo.InvariantCulture));
            sb.AppendLine("}");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            AppConfig config = new AppConfig(Path.Combine(exeDir, "config.ini"));

            string snapshotPath = GetSnapshotArg(args);
            if (!string.IsNullOrEmpty(snapshotPath))
            {
                using (PowerSensorReader reader = new PowerSensorReader(config))
                {
                    Thread.Sleep(1100);
                    PowerReading r = reader.Read(false);
                    WriteSnapshot(snapshotPath, r);
                }
                return 0;
            }

            EnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew;
            using (Mutex singleInstance = new Mutex(true, "Local\\ChargerWattMonitor_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    return 0;
                }

                using (PowerSensorReader reader = new PowerSensorReader(config))
                using (MonitorForm form = new MonitorForm(config, reader))
                {
                    Application.Run(form);
                }
            }
            return 0;
        }
    }
}
