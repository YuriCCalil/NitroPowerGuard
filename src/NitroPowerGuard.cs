using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NitroPowerGuardApp
{
    static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public ushort dmSpecVersion;
            public ushort dmDriverVersion;
            public ushort dmSize;
            public ushort dmDriverExtra;
            public uint dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public uint dmDisplayOrientation;
            public uint dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel;
            public uint dmPelsWidth;
            public uint dmPelsHeight;
            public uint dmDisplayFlags;
            public uint dmDisplayFrequency;
            public uint dmICMMethod;
            public uint dmICMIntent;
            public uint dmMediaType;
            public uint dmDitherType;
            public uint dmReserved1;
            public uint dmReserved2;
            public uint dmPanningWidth;
            public uint dmPanningHeight;
        }

        public const int ENUM_CURRENT_SETTINGS = -1;
        public const uint DM_DISPLAYFREQUENCY = 0x00400000;
        public const uint CDS_UPDATEREGISTRY = 0x00000001;

        [DllImport("kernel32.dll")]
        public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS sps);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplaySettingsEx(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, uint dwflags, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        public static int GetAcStatus()
        {
            SYSTEM_POWER_STATUS sps;
            if (!GetSystemPowerStatus(out sps))
            {
                return -1;
            }
            return (int)sps.ACLineStatus;
        }

        public static uint GetCurrentRefreshRate()
        {
            DEVMODE current = new DEVMODE();
            current.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
            if (!EnumDisplaySettingsEx(null, ENUM_CURRENT_SETTINGS, ref current, 0))
            {
                return 0;
            }
            return current.dmDisplayFrequency;
        }

        public static string SetRefreshRate(uint targetHz)
        {
            if (targetHz == 0)
            {
                return "skipped";
            }
            DEVMODE current = new DEVMODE();
            current.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
            if (!EnumDisplaySettingsEx(null, ENUM_CURRENT_SETTINGS, ref current, 0))
            {
                return "ReadErr";
            }
            if (current.dmDisplayFrequency == targetHz)
            {
                return targetHz + "Hz(kept)";
            }

            DEVMODE mode = new DEVMODE();
            mode.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
            bool found = false;
            for (int i = 0; EnumDisplaySettingsEx(null, i, ref mode, 0); i++)
            {
                if (mode.dmPelsWidth == current.dmPelsWidth &&
                    mode.dmPelsHeight == current.dmPelsHeight &&
                    mode.dmBitsPerPel == current.dmBitsPerPel &&
                    mode.dmDisplayFrequency == targetHz)
                {
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                return targetHz + "Hz(unsupported)";
            }

            current.dmDisplayFrequency = targetHz;
            current.dmFields = DM_DISPLAYFREQUENCY;
            int res = ChangeDisplaySettingsEx(null, ref current, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
            return targetHz + "Hz(res=" + res + ")";
        }
    }

    struct CurvePoint
    {
        public int TempC;
        public int SpeedPct;
        public CurvePoint(int tempC, int speedPct)
        {
            TempC = tempC;
            SpeedPct = speedPct;
        }
    }

    class TelemetrySnapshot
    {
        public bool Valid;
        public int CpuTempC;
        public int GpuTempC;
        public int SysTempC;
        public int CpuFanRpm;
        public int GpuFanRpm;
        public string Error;
    }

    static class AcerWmi
    {
        private const string Scope = @"root\wmi";
        private static readonly object WmiLock = new object();

        public const ulong FanBehaviorAuto = 0x00410009UL;
        public const ulong FanBehaviorMax = 0x00820009UL;
        public const ulong FanBehaviorCustom = 0x00C30009UL;

        private static ManagementObject GetFirstInstance(string className)
        {
            ManagementObjectSearcher searcher = new ManagementObjectSearcher(Scope, "SELECT * FROM " + className);
            try
            {
                ManagementObjectCollection col = searcher.Get();
                foreach (ManagementObject obj in col)
                {
                    return obj;
                }
            }
            finally
            {
                searcher.Dispose();
            }
            return null;
        }

        public static bool SetPowerMode(string mode, out string detail)
        {
            ulong[] codes;
            if (mode == "Turbo") codes = new ulong[] { 5UL, 4UL };
            else if (mode == "Performance") codes = new ulong[] { 4UL };
            else if (mode == "Balanced") codes = new ulong[] { 1UL };
            else if (mode == "Quiet") codes = new ulong[] { 0UL, 1UL };
            else
            {
                detail = "InvalidMode:" + mode;
                return false;
            }

            lock (WmiLock)
            {
                try
                {
                    using (ManagementObject obj = GetFirstInstance("AcerGamingFunction"))
                    {
                        if (obj == null)
                        {
                            detail = "AcerGamingFunctionNotFound";
                            return false;
                        }
                        string lastOut = "null";
                        ulong lastInput = 0UL;
                        for (int i = 0; i < codes.Length; i++)
                        {
                            ulong gmInput = (codes[i] << 8) | 0x0BUL;
                            lastInput = gmInput;
                            using (ManagementBaseObject inParams = obj.GetMethodParameters("SetGamingMiscSetting"))
                            {
                                inParams["gmInput"] = gmInput;
                                using (ManagementBaseObject outParams = obj.InvokeMethod("SetGamingMiscSetting", inParams, null))
                                {
                                    object gmOut = (outParams != null) ? outParams["gmOutput"] : null;
                                    lastOut = (gmOut != null) ? gmOut.ToString() : "null";
                                    if (gmOut != null && Convert.ToUInt32(gmOut) == 0u)
                                    {
                                        detail = string.Format("{0}(0x{1:X4},out=0)", mode, gmInput);
                                        return true;
                                    }
                                }
                            }
                        }
                        detail = string.Format("{0}(0x{1:X4},out={2})", mode, lastInput, lastOut);
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    detail = mode + "(err=" + ex.Message + ")";
                    return false;
                }
            }
        }

        private static bool InvokeGamingU64(ManagementObject obj, string methodName, ulong gmInput, out string outStr)
        {
            using (ManagementBaseObject inParams = obj.GetMethodParameters(methodName))
            {
                inParams["gmInput"] = gmInput;
                using (ManagementBaseObject outParams = obj.InvokeMethod(methodName, inParams, null))
                {
                    object gmOut = (outParams != null) ? outParams["gmOutput"] : null;
                    outStr = (gmOut != null) ? gmOut.ToString() : "null";
                    return true;
                }
            }
        }

        public static bool SetFanBehavior(ulong behavior, out string detail)
        {
            lock (WmiLock)
            {
                try
                {
                    using (ManagementObject obj = GetFirstInstance("AcerGamingFunction"))
                    {
                        if (obj == null)
                        {
                            detail = "AcerGamingFunctionNotFound";
                            return false;
                        }
                        string outStr;
                        InvokeGamingU64(obj, "SetGamingFanBehavior", behavior, out outStr);
                        detail = "0x" + behavior.ToString("X8") + "(out=" + outStr + ")";
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    detail = "err=" + ex.Message;
                    return false;
                }
            }
        }

        public static bool SetCustomFanSpeeds(int cpuPct, int gpuPct, bool sendBehaviorLatch, out string detail)
        {
            if (cpuPct < 2) cpuPct = 2;
            if (cpuPct > 100) cpuPct = 100;
            if (gpuPct < 2) gpuPct = 2;
            if (gpuPct > 100) gpuPct = 100;

            ulong cpuIn = (((ulong)cpuPct) << 8) | 1UL;
            ulong gpuIn = (((ulong)gpuPct) << 8) | 4UL;

            lock (WmiLock)
            {
                try
                {
                    using (ManagementObject obj = GetFirstInstance("AcerGamingFunction"))
                    {
                        if (obj == null)
                        {
                            detail = "AcerGamingFunctionNotFound";
                            return false;
                        }
                        string outB1 = "skip";
                        string outB2 = "skip";
                        string outC;
                        string outG;
                        if (sendBehaviorLatch)
                        {
                            InvokeGamingU64(obj, "SetGamingFanBehavior", FanBehaviorCustom, out outB1);
                        }
                        InvokeGamingU64(obj, "SetGamingFanSpeed", cpuIn, out outC);
                        InvokeGamingU64(obj, "SetGamingFanSpeed", gpuIn, out outG);
                        if (sendBehaviorLatch)
                        {
                            InvokeGamingU64(obj, "SetGamingFanBehavior", FanBehaviorCustom, out outB2);
                        }
                        detail = string.Format("C={0}%({1}) G={2}%({3}) L={4}/{5}", cpuPct, outC, gpuPct, outG, outB1, outB2);
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    detail = "err=" + ex.Message;
                    return false;
                }
            }
        }

        private static bool TryReadSysInfo(ManagementObject obj, uint input, out ulong rawVal)
        {
            rawVal = 0;
            using (ManagementBaseObject inParams = obj.GetMethodParameters("GetGamingSysInfo"))
            {
                inParams["gmInput"] = input;
                using (ManagementBaseObject outParams = obj.InvokeMethod("GetGamingSysInfo", inParams, null))
                {
                    if (outParams == null || outParams["gmOutput"] == null)
                    {
                        return false;
                    }
                    rawVal = Convert.ToUInt64(outParams["gmOutput"]);
                    return true;
                }
            }
        }

        public static TelemetrySnapshot ReadTelemetry()
        {
            TelemetrySnapshot snap = new TelemetrySnapshot();
            lock (WmiLock)
            {
                try
                {
                    using (ManagementObject obj = GetFirstInstance("AcerGamingFunction"))
                    {
                        if (obj == null)
                        {
                            snap.Error = "AcerGamingFunctionNotFound";
                            return snap;
                        }

                        ulong rawCpuT, rawGpuT, rawSysT, rawCpuF, rawGpuF;
                        bool okCpuT = TryReadSysInfo(obj, 0x0101u, out rawCpuT);
                        bool okCpuF = TryReadSysInfo(obj, 0x0201u, out rawCpuF);
                        bool okSysT = TryReadSysInfo(obj, 0x0301u, out rawSysT);
                        bool okGpuF = TryReadSysInfo(obj, 0x0601u, out rawGpuF);
                        bool okGpuT = TryReadSysInfo(obj, 0x0A01u, out rawGpuT);

                        if (okCpuT && (rawCpuT & 0xFFUL) == 0UL) snap.CpuTempC = (int)((rawCpuT >> 8) & 0xFFUL);
                        if (okGpuT && (rawGpuT & 0xFFUL) == 0UL) snap.GpuTempC = (int)((rawGpuT >> 8) & 0xFFUL);
                        if (okSysT && (rawSysT & 0xFFUL) == 0UL) snap.SysTempC = (int)((rawSysT >> 8) & 0xFFUL);
                        if (okCpuF && (rawCpuF & 0xFFUL) == 0UL) snap.CpuFanRpm = (int)((rawCpuF >> 8) & 0xFFFFUL);
                        if (okGpuF && (rawGpuF & 0xFFUL) == 0UL) snap.GpuFanRpm = (int)((rawGpuF >> 8) & 0xFFFFUL);

                        snap.Valid = (snap.CpuTempC > 0 && snap.CpuTempC < 120) && (snap.GpuTempC >= 0 && snap.GpuTempC < 120);
                        if (!snap.Valid)
                        {
                            snap.Error = string.Format("InvalidTemp(cpu={0},gpu={1},rawC=0x{2:X},rawG=0x{3:X})",
                                snap.CpuTempC, snap.GpuTempC, rawCpuT, rawGpuT);
                        }
                        return snap;
                    }
                }
                catch (Exception ex)
                {
                    snap.Error = ex.Message;
                    return snap;
                }
            }
        }

        public static bool SetBatteryChargeLimit(int pct, out string detail)
        {
            byte status = (pct == 80) ? (byte)1 : (byte)0;
            lock (WmiLock)
            {
                try
                {
                    using (ManagementObject obj = GetFirstInstance("BatteryControl"))
                    {
                        if (obj == null)
                        {
                            detail = "BatteryControlNotFound";
                            return false;
                        }
                        using (ManagementBaseObject inParams = obj.GetMethodParameters("SetBatteryHealthControl"))
                        {
                            inParams["uBatteryNo"] = (byte)1;
                            inParams["uFunctionMask"] = (byte)1;
                            inParams["uFunctionStatus"] = status;
                            inParams["uReservedIn"] = new byte[] { 0, 0, 0, 0, 0 };
                            using (ManagementBaseObject outParams = obj.InvokeMethod("SetBatteryHealthControl", inParams, null))
                            {
                                object ret = (outParams != null) ? outParams["uReturn"] : null;
                                detail = pct + "%(ret=" + (ret != null ? ret.ToString() : "null") + ")";
                                return true;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    detail = pct + "%(err=" + ex.Message + ")";
                    return false;
                }
            }
        }
    }

    class GuardContext : ApplicationContext
    {
        private const string GpuPrefsKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

        private static readonly CurvePoint[] CpuCurve = new CurvePoint[]
        {
            new CurvePoint(45, 15),
            new CurvePoint(58, 30),
            new CurvePoint(70, 52),
            new CurvePoint(80, 72),
            new CurvePoint(88, 88),
            new CurvePoint(93, 98)
        };

        private static readonly CurvePoint[] GpuCurve = new CurvePoint[]
        {
            new CurvePoint(45, 15),
            new CurvePoint(56, 30),
            new CurvePoint(66, 50),
            new CurvePoint(75, 70),
            new CurvePoint(82, 88),
            new CurvePoint(87, 98)
        };

        private readonly string baseDir;
        private readonly string cfgPath;
        private readonly string logPath;
        private readonly string statusPath;
        private readonly object logLock = new object();
        private readonly object abLock = new object();
        private readonly bool isAdmin;

        private NotifyIcon trayIcon;
        private ContextMenuStrip menu;
        private Control invoker;
        private System.Windows.Forms.Timer fanTimer;
        private Icon iconAc;
        private Icon iconDc;

        private ToolStripMenuItem miStatus;
        private ToolStripMenuItem miPowerAuto;
        private ToolStripMenuItem miPowerTurbo;
        private ToolStripMenuItem miPowerBalanced;
        private ToolStripMenuItem miPowerQuiet;
        private ToolStripMenuItem miFanSmart;
        private ToolStripMenuItem miFanAuto;
        private ToolStripMenuItem miFanMax;
        private ToolStripMenuItem miCharge80;
        private ToolStripMenuItem miCharge100;

        // Persisted settings
        private string powerPolicy = "Auto"; // Auto | Turbo | Balanced | Quiet
        private string fanPolicy = "Smart";  // Smart | Auto | Max
        private int chargeLimit = 80;        // 80 | 100
        private uint acRefreshHz = 144u;     // 0 = skip
        private uint dcRefreshHz = 60u;      // 0 = skip
        private string afterburnerAcProfile = "-profile1"; // empty = skip
        private string afterburnerDcProfile = "-profile3"; // empty = skip
        private string abProfileOverride = "";
        private bool obsAutoGpuSwitch = true;
        private string obsPath;
        private string afterburnerPath;

        // Live runtime state
        private int currentAc = -1;
        private string activeMode = "Unknown";
        private string activeObsPref = "";
        private string lastAbProfile = "";
        private bool lastAbAfterRunning = false;
        private int lastCpuPct = -1;
        private int lastGpuPct = -1;
        private int lastCpuTemp = 0;
        private int lastGpuTemp = 0;
        private int lastCpuRpm = 0;
        private int lastGpuRpm = 0;
        private bool fanCurveLatched = false;
        private DateTime lastLatchUtc = DateTime.MinValue;
        private DateTime lastStatusWriteUtc = DateTime.MinValue;
        private bool isExiting = false;

        public GuardContext()
        {
            baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            cfgPath = Path.Combine(baseDir, "NitroPowerGuard.cfg");
            logPath = Path.Combine(baseDir, "NitroPowerGuard.log");
            statusPath = Path.Combine(baseDir, "NitroPowerGuard-status.json");

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            obsPath = Path.Combine(pf, @"obs-studio\bin\64bit\obs64.exe");
            afterburnerPath = Path.Combine(pf86, @"MSI Afterburner\MSIAfterburner.exe");

            WindowsIdentity id = WindowsIdentity.GetCurrent();
            WindowsPrincipal wp = new WindowsPrincipal(id);
            isAdmin = wp.IsInRole(WindowsBuiltInRole.Administrator);

            invoker = new Control();
            invoker.CreateControl();

            LoadConfig();

            iconAc = CreateStatusIcon(Color.FromArgb(255, 110, 30), true);
            iconDc = CreateStatusIcon(Color.FromArgb(46, 204, 113), false);

            BuildTrayUi();

            fanTimer = new System.Windows.Forms.Timer();
            fanTimer.Interval = 2500;
            fanTimer.Tick += OnFanTimerTick;

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.SessionEnding += OnSessionEnding;

            Log("START | IsAdmin=" + isAdmin + " | PowerPolicy=" + powerPolicy + " | FanPolicy=" + fanPolicy + " | ChargeLimit=" + chargeLimit);

            string clDetail;
            bool clOk = AcerWmi.SetBatteryChargeLimit(chargeLimit, out clDetail);
            Log("CHARGE | ok=" + clOk + " | " + clDetail);

            ApplyAll("Startup", true);
        }

        private Icon CreateStatusIcon(Color fill, bool lightning)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush bg = new SolidBrush(fill))
                {
                    g.FillEllipse(bg, 1, 1, 14, 14);
                }
                using (Pen border = new Pen(Color.FromArgb(200, 20, 20, 20), 1f))
                {
                    g.DrawEllipse(border, 1, 1, 14, 14);
                }
                if (lightning)
                {
                    Point[] bolt = new Point[]
                    {
                        new Point(9, 3),
                        new Point(5, 8),
                        new Point(8, 8),
                        new Point(7, 13),
                        new Point(11, 7),
                        new Point(8, 7)
                    };
                    using (SolidBrush white = new SolidBrush(Color.White))
                    {
                        g.FillPolygon(white, bolt);
                    }
                }
                else
                {
                    Point[] leaf = new Point[]
                    {
                        new Point(8, 3),
                        new Point(12, 7),
                        new Point(10, 12),
                        new Point(6, 12),
                        new Point(4, 8)
                    };
                    using (SolidBrush white = new SolidBrush(Color.White))
                    {
                        g.FillPolygon(white, leaf);
                    }
                }
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        private void BuildTrayUi()
        {
            menu = new ContextMenuStrip();

            miStatus = new ToolStripMenuItem("NitroPowerGuard starting...");
            miStatus.Enabled = false;
            menu.Items.Add(miStatus);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem powerHeader = new ToolStripMenuItem("Power Mode");
            miPowerAuto = new ToolStripMenuItem("Auto (AC=Turbo / DC=Quiet)", null, delegate { SetPowerPolicy("Auto"); });
            miPowerTurbo = new ToolStripMenuItem("Force Turbo", null, delegate { SetPowerPolicy("Turbo"); });
            miPowerBalanced = new ToolStripMenuItem("Force Balanced", null, delegate { SetPowerPolicy("Balanced"); });
            miPowerQuiet = new ToolStripMenuItem("Force Quiet", null, delegate { SetPowerPolicy("Quiet"); });
            powerHeader.DropDownItems.AddRange(new ToolStripItem[] { miPowerAuto, miPowerTurbo, miPowerBalanced, miPowerQuiet });
            menu.Items.Add(powerHeader);

            ToolStripMenuItem fanHeader = new ToolStripMenuItem("Fan Control");
            miFanSmart = new ToolStripMenuItem("Smart Curve (AC) / EC Auto (DC)", null, delegate { SetFanPolicy("Smart"); });
            miFanAuto = new ToolStripMenuItem("EC Auto", null, delegate { SetFanPolicy("Auto"); });
            miFanMax = new ToolStripMenuItem("Max Fans", null, delegate { SetFanPolicy("Max"); });
            fanHeader.DropDownItems.AddRange(new ToolStripItem[] { miFanSmart, miFanAuto, miFanMax });
            menu.Items.Add(fanHeader);

            ToolStripMenuItem batHeader = new ToolStripMenuItem("Battery Limit");
            miCharge80 = new ToolStripMenuItem("80% Charge Cap", null, delegate { SetChargePolicy(80); });
            miCharge100 = new ToolStripMenuItem("100% Full Charge", null, delegate { SetChargePolicy(100); });
            batHeader.DropDownItems.AddRange(new ToolStripItem[] { miCharge80, miCharge100 });
            menu.Items.Add(batHeader);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Re-sync Now", null, delegate { ApplyAll("ManualResync", true); }));
            menu.Items.Add(new ToolStripMenuItem("Open Log", null, delegate { OpenLogFile(); }));
            menu.Items.Add(new ToolStripMenuItem("Exit (Restore EC Auto)", null, delegate { ExitCleanly(); }));

            trayIcon = new NotifyIcon();
            trayIcon.Icon = iconAc;
            trayIcon.Text = "NitroPowerGuard";
            trayIcon.ContextMenuStrip = menu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += delegate { ApplyAll("DoubleClick", true); };

            UpdateMenuChecks();
        }

        private void UpdateMenuChecks()
        {
            miPowerAuto.Checked = (powerPolicy == "Auto");
            miPowerTurbo.Checked = (powerPolicy == "Turbo");
            miPowerBalanced.Checked = (powerPolicy == "Balanced");
            miPowerQuiet.Checked = (powerPolicy == "Quiet");

            miFanSmart.Checked = (fanPolicy == "Smart");
            miFanAuto.Checked = (fanPolicy == "Auto");
            miFanMax.Checked = (fanPolicy == "Max");

            miCharge80.Checked = (chargeLimit == 80);
            miCharge100.Checked = (chargeLimit == 100);
        }

        private void SetPowerPolicy(string p)
        {
            powerPolicy = p;
            SaveConfig();
            UpdateMenuChecks();
            ApplyAll("MenuPower:" + p, false);
        }

        private void SetFanPolicy(string f)
        {
            fanPolicy = f;
            fanCurveLatched = false;
            lastCpuPct = -1;
            lastGpuPct = -1;
            SaveConfig();
            UpdateMenuChecks();
            ApplyAll("MenuFan:" + f, false);
        }

        private void SetChargePolicy(int pct)
        {
            chargeLimit = pct;
            SaveConfig();
            UpdateMenuChecks();
            string detail;
            bool ok = AcerWmi.SetBatteryChargeLimit(pct, out detail);
            Log("CHARGE | ok=" + ok + " | " + detail);
            WriteStatusJson();
        }

        private void LoadConfig()
        {
            try
            {
                if (!File.Exists(cfgPath))
                {
                    SaveConfig();
                    return;
                }
                string[] lines = File.ReadAllLines(cfgPath, Encoding.UTF8);
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    uint parsedU;
                    bool parsedB;
                    if (key == "PowerPolicy" && (val == "Auto" || val == "Turbo" || val == "Balanced" || val == "Quiet"))
                    {
                        powerPolicy = val;
                    }
                    else if (key == "FanPolicy" && (val == "Smart" || val == "Auto" || val == "Max"))
                    {
                        fanPolicy = val;
                    }
                    else if (key == "ChargeLimit" && (val == "80" || val == "100"))
                    {
                        chargeLimit = int.Parse(val);
                    }
                    else if (key == "AcRefreshHz" && uint.TryParse(val, out parsedU))
                    {
                        acRefreshHz = parsedU;
                    }
                    else if (key == "DcRefreshHz" && uint.TryParse(val, out parsedU))
                    {
                        dcRefreshHz = parsedU;
                    }
                    else if (key == "AfterburnerAcProfile")
                    {
                        afterburnerAcProfile = val;
                    }
                    else if (key == "AfterburnerDcProfile")
                    {
                        afterburnerDcProfile = val;
                    }
                    else if (key == "AbProfileOverride")
                    {
                        abProfileOverride = val;
                    }
                    else if (key == "ObsAutoGpuSwitch" && bool.TryParse(val, out parsedB))
                    {
                        obsAutoGpuSwitch = parsedB;
                    }
                    else if (key == "ObsPath" && val.Length > 0)
                    {
                        obsPath = Environment.ExpandEnvironmentVariables(val);
                    }
                    else if (key == "AfterburnerPath" && val.Length > 0)
                    {
                        afterburnerPath = Environment.ExpandEnvironmentVariables(val);
                    }
                }
            }
            catch (Exception ex)
            {
                Log("CFG_LOAD_ERR | " + ex.Message);
            }
        }

        private void SaveConfig()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("PowerPolicy=" + powerPolicy);
                sb.AppendLine("FanPolicy=" + fanPolicy);
                sb.AppendLine("ChargeLimit=" + chargeLimit);
                sb.AppendLine("AcRefreshHz=" + acRefreshHz);
                sb.AppendLine("DcRefreshHz=" + dcRefreshHz);
                sb.AppendLine("AfterburnerAcProfile=" + afterburnerAcProfile);
                sb.AppendLine("AfterburnerDcProfile=" + afterburnerDcProfile);
                sb.AppendLine("ObsAutoGpuSwitch=" + (obsAutoGpuSwitch ? "true" : "false"));
                sb.AppendLine("ObsPath=" + obsPath);
                sb.AppendLine("AfterburnerPath=" + afterburnerPath);
                if (!string.IsNullOrEmpty(abProfileOverride))
                {
                    sb.AppendLine("AbProfileOverride=" + abProfileOverride);
                }
                File.WriteAllText(cfgPath, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Log("CFG_SAVE_ERR | " + ex.Message);
            }
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (isExiting) return;
            if (e.Mode == PowerModes.StatusChange || e.Mode == PowerModes.Resume)
            {
                try
                {
                    invoker.BeginInvoke((MethodInvoker)delegate
                    {
                        ApplyAll("PowerEvent:" + e.Mode.ToString(), true);
                    });
                }
                catch { }
            }
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            try
            {
                fanTimer.Stop();
                string detail;
                AcerWmi.SetFanBehavior(AcerWmi.FanBehaviorAuto, out detail);
                Log("SESSION_ENDING | RestoreECAuto=" + detail);
            }
            catch { }
        }

        private void ApplyAll(string reason, bool triggerAfterburner)
        {
            int ac = NativeMethods.GetAcStatus();
            if (ac != 0 && ac != 1)
            {
                Log("APPLY_SKIP | Unknown AC=" + ac + " | reason=" + reason);
                return;
            }
            bool onAc = (ac == 1);
            bool acChanged = (ac != currentAc);
            currentAc = ac;

            // 1. Power mode
            string targetMode = powerPolicy;
            if (targetMode == "Auto")
            {
                targetMode = onAc ? "Turbo" : "Quiet";
            }
            string modeDetail = "Skipped(NonAdmin)";
            if (isAdmin)
            {
                AcerWmi.SetPowerMode(targetMode, out modeDetail);
            }
            activeMode = targetMode;

            // 2. Display refresh rate
            uint targetHz = onAc ? acRefreshHz : dcRefreshHz;
            string dispDetail = NativeMethods.SetRefreshRate(targetHz);

            // 3. OBS GPU preference
            string obsPref = "skipped";
            if (obsAutoGpuSwitch)
            {
                obsPref = onAc ? "GpuPreference=2;" : "GpuPreference=1;";
                SetObsGpuPreference(obsPref);
            }
            activeObsPref = obsPref;

            // 4. Fan control (read-only telemetry polling on AC; timer stopped completely on DC)
            string fanDetail = "Skipped(NonAdmin)";
            if (isAdmin)
            {
                if (fanPolicy == "Max")
                {
                    fanCurveLatched = false;
                    AcerWmi.SetFanBehavior(AcerWmi.FanBehaviorMax, out fanDetail);
                    if (onAc)
                    {
                        SampleReadOnlyTelemetry();
                        if (!fanTimer.Enabled) { fanTimer.Start(); }
                    }
                    else
                    {
                        fanTimer.Stop();
                    }
                }
                else if (fanPolicy == "Auto" || !onAc)
                {
                    fanCurveLatched = false;
                    lastCpuPct = -1;
                    lastGpuPct = -1;
                    AcerWmi.SetFanBehavior(AcerWmi.FanBehaviorAuto, out fanDetail);
                    SampleReadOnlyTelemetry();
                    if (onAc)
                    {
                        if (!fanTimer.Enabled) { fanTimer.Start(); }
                    }
                    else
                    {
                        fanTimer.Stop();
                    }
                }
                else
                {
                    fanCurveLatched = false;
                    lastCpuPct = -1;
                    lastGpuPct = -1;
                    ApplySmartFanStep(true);
                    if (!fanTimer.Enabled) { fanTimer.Start(); }
                    fanDetail = string.Format("Smart(C:{0}C/{1}% G:{2}C/{3}%)", lastCpuTemp, lastCpuPct, lastGpuTemp, lastGpuPct);
                }
            }
            else
            {
                fanTimer.Stop();
            }

            // 5. Tray icon & tooltip
            trayIcon.Icon = onAc ? iconAc : iconDc;
            UpdateTooltipAndMenu();

            // 6. Background Afterburner profile switch
            if (triggerAfterburner && isAdmin && (acChanged || reason == "Startup" || reason == "ManualResync" || reason == "DoubleClick"))
            {
                string profArg = !string.IsNullOrEmpty(abProfileOverride)
                    ? abProfileOverride
                    : (onAc ? afterburnerAcProfile : afterburnerDcProfile);
                if (!string.IsNullOrEmpty(profArg))
                {
                    ThreadPool.QueueUserWorkItem(delegate { SwitchAfterburnerProfile(profArg); });
                }
            }

            Log(string.Format("APPLY[{0}] | AC={1} | Mode={2} | Disp={3} | OBS={4} | Fan={5}",
                reason, ac, modeDetail, dispDetail, obsPref, fanDetail));
            WriteStatusJson();
        }

        private void SampleReadOnlyTelemetry()
        {
            TelemetrySnapshot snap = AcerWmi.ReadTelemetry();
            if (snap.Valid)
            {
                lastCpuTemp = snap.CpuTempC;
                lastGpuTemp = snap.GpuTempC;
                lastCpuRpm = snap.CpuFanRpm;
                lastGpuRpm = snap.GpuFanRpm;
            }
        }

        private void SetObsGpuPreference(string pref)
        {
            try
            {
                if (string.IsNullOrEmpty(obsPath) || !File.Exists(obsPath)) return;
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(GpuPrefsKey, true))
                {
                    if (key == null) return;
                    object cur = key.GetValue(obsPath);
                    if (cur == null || !string.Equals(cur.ToString(), pref, StringComparison.Ordinal))
                    {
                        key.SetValue(obsPath, pref, RegistryValueKind.String);
                    }
                }
            }
            catch (Exception ex)
            {
                Log("OBS_PREF_ERR | " + ex.Message);
            }
        }

        private void SwitchAfterburnerProfile(string profileArg)
        {
            lock (abLock)
            {
                try
                {
                    if (string.IsNullOrEmpty(afterburnerPath) || !File.Exists(afterburnerPath))
                    {
                        lastAbProfile = "Missing";
                        return;
                    }

                    KillProcessesByName("MSIAfterburner");
                    Thread.Sleep(600);

                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = afterburnerPath;
                    psi.Arguments = profileArg;
                    psi.WindowStyle = ProcessWindowStyle.Minimized;
                    psi.UseShellExecute = true;
                    Process.Start(psi);

                    Thread.Sleep(4000);

                    Process[] procs = Process.GetProcessesByName("MSIAfterburner");
                    foreach (Process p in procs)
                    {
                        try { p.CloseMainWindow(); } catch { }
                        p.Dispose();
                    }
                    Thread.Sleep(1000);
                    KillProcessesByName("MSIAfterburner");

                    bool stillAlive = Process.GetProcessesByName("MSIAfterburner").Length > 0;
                    lastAbProfile = profileArg;
                    lastAbAfterRunning = stillAlive;
                    Log("AFTERBURNER | " + profileArg + " | AbAfter=" + stillAlive);
                    try
                    {
                        invoker.BeginInvoke((MethodInvoker)delegate { WriteStatusJson(); });
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    Log("AFTERBURNER_ERR | " + ex.Message);
                }
            }
        }

        private static void KillProcessesByName(string name)
        {
            Process[] procs = Process.GetProcessesByName(name);
            foreach (Process p in procs)
            {
                try { p.Kill(); } catch { }
                try { p.WaitForExit(1500); } catch { }
                p.Dispose();
            }
        }

        private void OnFanTimerTick(object sender, EventArgs e)
        {
            if (isExiting || !isAdmin)
            {
                fanTimer.Stop();
                return;
            }
            int ac = NativeMethods.GetAcStatus();
            if (ac == 0)
            {
                if (fanPolicy == "Smart")
                {
                    ApplyAll("TimerDetectedDC", true);
                }
                else
                {
                    fanTimer.Stop();
                }
                return;
            }
            if (ac != 1)
            {
                return;
            }

            if (fanPolicy == "Smart")
            {
                ApplySmartFanStep(false);
            }
            else
            {
                SampleReadOnlyTelemetry();
            }
            UpdateTooltipAndMenu();

            if ((DateTime.UtcNow - lastStatusWriteUtc).TotalSeconds >= 10.0)
            {
                WriteStatusJson();
            }
        }

        private void ApplySmartFanStep(bool forceWrite)
        {
            TelemetrySnapshot snap = AcerWmi.ReadTelemetry();
            if (!snap.Valid)
            {
                string fb;
                AcerWmi.SetFanBehavior(AcerWmi.FanBehaviorAuto, out fb);
                fanCurveLatched = false;
                Log("FAN_FAILSAFE_AUTO | " + (snap.Error ?? "unknown") + " | " + fb);
                return;
            }

            lastCpuTemp = snap.CpuTempC;
            lastGpuTemp = snap.GpuTempC;
            lastCpuRpm = snap.CpuFanRpm;
            lastGpuRpm = snap.GpuFanRpm;

            int targetCpuPct = InterpolateCurve(CpuCurve, snap.CpuTempC);
            int targetGpuPct = InterpolateCurve(GpuCurve, snap.GpuTempC);

            bool needLatch = !fanCurveLatched || (DateTime.UtcNow - lastLatchUtc).TotalSeconds >= 30.0;
            bool cpuChanged = (lastCpuPct < 0) || Math.Abs(targetCpuPct - lastCpuPct) >= 3;
            bool gpuChanged = (lastGpuPct < 0) || Math.Abs(targetGpuPct - lastGpuPct) >= 3;

            if (forceWrite || needLatch || cpuChanged || gpuChanged)
            {
                string detail;
                bool ok = AcerWmi.SetCustomFanSpeeds(targetCpuPct, targetGpuPct, (forceWrite || needLatch), out detail);
                if (ok)
                {
                    lastCpuPct = targetCpuPct;
                    lastGpuPct = targetGpuPct;
                    fanCurveLatched = true;
                    if (forceWrite || needLatch)
                    {
                        lastLatchUtc = DateTime.UtcNow;
                    }
                }
                else
                {
                    string fb;
                    AcerWmi.SetFanBehavior(AcerWmi.FanBehaviorAuto, out fb);
                    fanCurveLatched = false;
                    Log("FAN_WRITE_FAIL_AUTO | " + detail + " | " + fb);
                }
            }
        }

        private static int InterpolateCurve(CurvePoint[] pts, int tempC)
        {
            if (tempC <= pts[0].TempC) return pts[0].SpeedPct;
            int last = pts.Length - 1;
            if (tempC >= pts[last].TempC) return pts[last].SpeedPct;

            for (int i = 0; i < last; i++)
            {
                CurvePoint a = pts[i];
                CurvePoint b = pts[i + 1];
                if (tempC >= a.TempC && tempC <= b.TempC)
                {
                    double t = (double)(tempC - a.TempC) / (double)(b.TempC - a.TempC);
                    return (int)Math.Round(a.SpeedPct + t * (b.SpeedPct - a.SpeedPct));
                }
            }
            return pts[last].SpeedPct;
        }

        private void UpdateTooltipAndMenu()
        {
            bool onAc = (currentAc == 1);
            uint hz = NativeMethods.GetCurrentRefreshRate();
            string tip;
            if (onAc)
            {
                if (fanPolicy == "Smart")
                {
                    tip = string.Format("NPG | AC {0} | C:{1}C/{2}% G:{3}C/{4}%", activeMode, lastCpuTemp, lastCpuPct, lastGpuTemp, lastGpuPct);
                }
                else
                {
                    tip = string.Format("NPG | AC {0} | Fan:{1} | {2}Hz", activeMode, fanPolicy, hz);
                }
            }
            else
            {
                tip = string.Format("NPG | Battery {0} | EC Auto | {1}Hz", activeMode, hz);
            }
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            trayIcon.Text = tip;

            miStatus.Text = string.Format("{0} {1} | Fan:{2} | C:{3}C ({4}RPM) G:{5}C ({6}RPM) | {7}Hz",
                onAc ? "AC" : "DC", activeMode, fanPolicy, lastCpuTemp, lastCpuRpm, lastGpuTemp, lastGpuRpm, hz);
        }

        private void WriteStatusJson()
        {
            try
            {
                uint hz = NativeMethods.GetCurrentRefreshRate();
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("{");
                sb.AppendLine("  \"timestamp\": \"" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\",");
                sb.AppendLine("  \"isAdmin\": " + (isAdmin ? "true" : "false") + ",");
                sb.AppendLine("  \"acPluggedIn\": " + (currentAc == 1 ? "true" : "false") + ",");
                sb.AppendLine("  \"powerPolicy\": \"" + powerPolicy + "\",");
                sb.AppendLine("  \"activeMode\": \"" + activeMode + "\",");
                sb.AppendLine("  \"fanPolicy\": \"" + fanPolicy + "\",");
                sb.AppendLine("  \"chargeLimit\": " + chargeLimit + ",");
                sb.AppendLine("  \"refreshHz\": " + hz + ",");
                sb.AppendLine("  \"obsGpuPref\": \"" + activeObsPref + "\",");
                sb.AppendLine("  \"lastAfterburnerProfile\": \"" + lastAbProfile + "\",");
                sb.AppendLine("  \"afterburnerRunningAfterApply\": " + (lastAbAfterRunning ? "true" : "false") + ",");
                sb.AppendLine("  \"cpuTempC\": " + lastCpuTemp + ",");
                sb.AppendLine("  \"gpuTempC\": " + lastGpuTemp + ",");
                sb.AppendLine("  \"cpuFanRpm\": " + lastCpuRpm + ",");
                sb.AppendLine("  \"gpuFanRpm\": " + lastGpuRpm + ",");
                sb.AppendLine("  \"cpuTargetPct\": " + lastCpuPct + ",");
                sb.AppendLine("  \"gpuTargetPct\": " + lastGpuPct);
                sb.AppendLine("}");
                File.WriteAllText(statusPath, sb.ToString(), Encoding.UTF8);
                lastStatusWriteUtc = DateTime.UtcNow;
            }
            catch { }
        }

        private void Log(string msg)
        {
            lock (logLock)
            {
                try
                {
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " | " + msg;
                    List<string> lines = new List<string>();
                    if (File.Exists(logPath))
                    {
                        lines.AddRange(File.ReadAllLines(logPath, Encoding.UTF8));
                    }
                    lines.Add(line);
                    if (lines.Count > 200)
                    {
                        lines.RemoveRange(0, lines.Count - 200);
                    }
                    File.WriteAllLines(logPath, lines.ToArray(), Encoding.UTF8);
                }
                catch { }
            }
        }

        private void OpenLogFile()
        {
            try
            {
                if (!File.Exists(logPath))
                {
                    File.WriteAllText(logPath, "", Encoding.UTF8);
                }
                Process.Start("notepad.exe", "\"" + logPath + "\"");
            }
            catch { }
        }

        private void ExitCleanly()
        {
            isExiting = true;
            try
            {
                fanTimer.Stop();
                if (isAdmin)
                {
                    string d;
                    AcerWmi.SetFanBehavior(AcerWmi.FanBehaviorAuto, out d);
                    Log("EXIT | Restored EC Auto=" + d);
                }
            }
            catch { }
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.SessionEnding -= OnSessionEnding;
            trayIcon.Visible = false;
            trayIcon.Dispose();
            iconAc.Dispose();
            iconDc.Dispose();
            invoker.Dispose();
            ExitThread();
        }
    }

    static class Program
    {
        private static Mutex mutex;

        [STAThread]
        static void Main()
        {
            bool createdNew;
            mutex = new Mutex(true, @"Global\NitroPowerGuard_SingleInstance", out createdNew);
            if (!createdNew)
            {
                return;
            }
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new GuardContext());
            }
            finally
            {
                try { mutex.ReleaseMutex(); } catch { }
                mutex.Dispose();
            }
        }
    }
}
