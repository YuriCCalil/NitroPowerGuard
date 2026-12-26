using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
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
    static class NitroTheme
    {
        public static readonly Color BgObsidian = Color.FromArgb(11, 13, 18);     // #0B0D12
        public static readonly Color Surface = Color.FromArgb(19, 24, 34);        // #131822
        public static readonly Color SurfaceDark = Color.FromArgb(16, 20, 30);    // #10141E
        public static readonly Color SurfaceHover = Color.FromArgb(26, 33, 47);   // #1A212F
        public static readonly Color Border = Color.FromArgb(36, 45, 63);         // #242D3F
        public static readonly Color Crimson = Color.FromArgb(230, 30, 42);       // #E61E2A
        public static readonly Color CrimsonHover = Color.FromArgb(255, 51, 64);  // #FF3340
        public static readonly Color Cyan = Color.FromArgb(0, 216, 255);          // #00D8FF
        public static readonly Color Emerald = Color.FromArgb(34, 197, 94);       // #22C55E
        public static readonly Color Amber = Color.FromArgb(255, 152, 0);         // #FF9800
        public static readonly Color TextPrimary = Color.FromArgb(241, 245, 249); // #F1F5F9
        public static readonly Color TextMuted = Color.FromArgb(139, 152, 176);   // #8B98B0
        public static readonly Color GridLine = Color.FromArgb(28, 35, 50);
        public static readonly Color LidLine = Color.FromArgb(22, 170, 185, 210);

        public static Color TempColor(int tempC)
        {
            if (tempC >= 82) return Crimson;
            if (tempC >= 65) return Amber;
            return Cyan;
        }

        public static GraphicsPath CreateChamferRect(Rectangle r, int cut)
        {
            GraphicsPath path = new GraphicsPath();
            if (cut <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            int x = r.X;
            int y = r.Y;
            int w = r.Width;
            int h = r.Height;
            int c = Math.Min(cut, Math.Min(w, h) / 2);
            path.AddPolygon(new Point[]
            {
                new Point(x + c, y),
                new Point(x + w - c, y),
                new Point(x + w, y + c),
                new Point(x + w, y + h - c),
                new Point(x + w - c, y + h),
                new Point(x + c, y + h),
                new Point(x, y + h - c),
                new Point(x, y + c)
            });
            return path;
        }
    }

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
        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HTCAPTION = 0x2;

        [DllImport("kernel32.dll")]
        public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS sps);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplaySettingsEx(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, uint dwflags, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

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

    class DashboardState
    {
        public bool IsAdmin;
        public bool OnAc;
        public string PowerPolicy;
        public string ActiveMode;
        public string FanPolicy;
        public int ChargeLimit;
        public uint RefreshHz;
        public string ObsGpuPref;
        public string LastAfterburnerProfile;
        public int CpuTempC;
        public int GpuTempC;
        public int CpuFanRpm;
        public int GpuFanRpm;
        public int CpuTargetPct;
        public int GpuTargetPct;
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

    class NitroColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return NitroTheme.SurfaceDark; } }
        public override Color ImageMarginGradientBegin { get { return NitroTheme.SurfaceDark; } }
        public override Color ImageMarginGradientMiddle { get { return NitroTheme.SurfaceDark; } }
        public override Color ImageMarginGradientEnd { get { return NitroTheme.SurfaceDark; } }
        public override Color MenuBorder { get { return NitroTheme.Border; } }
        public override Color MenuItemBorder { get { return NitroTheme.Crimson; } }
        public override Color MenuItemSelected { get { return NitroTheme.Crimson; } }
        public override Color MenuItemSelectedGradientBegin { get { return NitroTheme.Crimson; } }
        public override Color MenuItemSelectedGradientEnd { get { return Color.FromArgb(180, 20, 30); } }
        public override Color SeparatorDark { get { return NitroTheme.Border; } }
        public override Color SeparatorLight { get { return NitroTheme.SurfaceDark; } }
        public override Color CheckBackground { get { return Color.FromArgb(40, 230, 30, 42); } }
        public override Color CheckSelectedBackground { get { return NitroTheme.Crimson; } }
        public override Color CheckPressedBackground { get { return NitroTheme.Crimson; } }
    }

    class NitroMenuRenderer : ToolStripProfessionalRenderer
    {
        public NitroMenuRenderer() : base(new NitroColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!e.Item.Enabled)
            {
                e.TextColor = NitroTheme.TextMuted;
            }
            else if (e.Item.Selected)
            {
                e.TextColor = Color.White;
            }
            else
            {
                e.TextColor = NitroTheme.TextPrimary;
            }
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item.Selected ? Color.White : NitroTheme.TextMuted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(e.ImageRectangle.X + 4, e.ImageRectangle.Y + 4, e.ImageRectangle.Width - 8, e.ImageRectangle.Height - 8);
            using (SolidBrush b = new SolidBrush(e.Item.Selected ? Color.White : NitroTheme.Crimson))
            {
                g.FillPolygon(b, new Point[]
                {
                    new Point(r.X + r.Width / 2, r.Y),
                    new Point(r.Right, r.Y + r.Height / 2),
                    new Point(r.X + r.Width / 2, r.Bottom),
                    new Point(r.X, r.Y + r.Height / 2)
                });
            }
        }
    }

    class NitroButton : Control
    {
        private bool isHovered = false;
        private bool isActive = false;
        private Color accentColor = NitroTheme.Crimson;

        public bool IsActive
        {
            get { return isActive; }
            set { if (isActive != value) { isActive = value; Invalidate(); } }
        }

        public Color AccentColor
        {
            get { return accentColor; }
            set { accentColor = value; Invalidate(); }
        }

        public NitroButton(string text)
        {
            Text = text;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = NitroTheme.BgObsidian;
            ForeColor = NitroTheme.TextPrimary;
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            Cursor = Cursors.Hand;
            Size = new Size(100, 32);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            isHovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            isHovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : NitroTheme.Surface);

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = NitroTheme.CreateChamferRect(rect, 6))
            {
                Color fill = isActive
                    ? Color.FromArgb(isHovered ? 245 : 220, accentColor)
                    : (isHovered ? NitroTheme.SurfaceHover : NitroTheme.SurfaceDark);
                Color borderCol = isActive ? accentColor : (isHovered ? accentColor : NitroTheme.Border);

                using (SolidBrush br = new SolidBrush(fill))
                {
                    g.FillPath(br, path);
                }
                using (Pen pen = new Pen(borderCol, isActive ? 1.5f : 1f))
                {
                    g.DrawPath(pen, path);
                }

                if (isActive)
                {
                    using (Pen glow = new Pen(Color.FromArgb(140, Color.White), 1.5f))
                    {
                        g.DrawLine(glow, 8, Height - 3, Width - 8, Height - 3);
                    }
                }
            }

            Color txtColor = isActive ? Color.White : (isHovered ? Color.White : NitroTheme.TextMuted);
            TextRenderer.DrawText(g, Text, Font, rect, txtColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    class NitroDashboardForm : Form
    {
        private readonly CurvePoint[] cpuCurve;
        private readonly CurvePoint[] gpuCurve;
        private readonly GuardContext controller;
        private System.Windows.Forms.Timer uiTimer;
        private DashboardState state;

        private NitroButton btnPowerAuto;
        private NitroButton btnPowerTurbo;
        private NitroButton btnPowerBalanced;
        private NitroButton btnPowerQuiet;

        private NitroButton btnFanSmart;
        private NitroButton btnFanAuto;
        private NitroButton btnFanMax;

        private NitroButton btnCharge80;
        private NitroButton btnCharge100;
        private NitroButton btnResync;
        private NitroButton btnOpenLog;

        private Font fontTitle;
        private Font fontSub;
        private Font fontSection;
        private Font fontBig;
        private Font fontSmall;
        private Font fontMicro;

        private Rectangle rectMinBtn = new Rectangle(668, 12, 28, 24);
        private Rectangle rectCloseBtn = new Rectangle(700, 12, 28, 24);
        private bool hoverMin = false;
        private bool hoverClose = false;

        public NitroDashboardForm(GuardContext ctrl, CurvePoint[] cCurve, CurvePoint[] gCurve)
        {
            controller = ctrl;
            cpuCurve = cCurve;
            gpuCurve = gCurve;

            fontTitle = new Font("Segoe UI", 12.5f, FontStyle.Bold);
            fontSub = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            fontSection = new Font("Segoe UI", 8.0f, FontStyle.Bold);
            fontBig = new Font("Segoe UI", 22.0f, FontStyle.Bold);
            fontSmall = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            fontMicro = new Font("Segoe UI", 7.25f, FontStyle.Regular);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(740, 490);
            BackColor = NitroTheme.BgObsidian;
            ForeColor = NitroTheme.TextPrimary;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Text = "NitroPowerGuard - Acer Nitro V 15";
            ShowInTaskbar = true;

            BuildControls();

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 2000;
            uiTimer.Tick += delegate
            {
                if (Visible)
                {
                    controller.RefreshTelemetryForDashboard();
                }
            };
        }

        private void BuildControls()
        {
            // Power profile row (y = 312)
            btnPowerAuto = MakeBtn("AUTO", 34, 314, 76, 30, NitroTheme.Crimson, delegate { controller.SetPowerPolicy("Auto"); });
            btnPowerTurbo = MakeBtn("TURBO", 116, 314, 76, 30, NitroTheme.Crimson, delegate { controller.SetPowerPolicy("Turbo"); });
            btnPowerBalanced = MakeBtn("BALANCED", 198, 314, 86, 30, NitroTheme.Cyan, delegate { controller.SetPowerPolicy("Balanced"); });
            btnPowerQuiet = MakeBtn("QUIET", 290, 314, 76, 30, NitroTheme.Emerald, delegate { controller.SetPowerPolicy("Quiet"); });

            // Fan control row (y = 314 right)
            btnFanSmart = MakeBtn("SMART CURVE", 398, 314, 110, 30, NitroTheme.Crimson, delegate { controller.SetFanPolicy("Smart"); });
            btnFanAuto = MakeBtn("EC AUTO", 514, 314, 92, 30, NitroTheme.Cyan, delegate { controller.SetFanPolicy("Auto"); });
            btnFanMax = MakeBtn("MAX BLAST", 612, 314, 96, 30, NitroTheme.Amber, delegate { controller.SetFanPolicy("Max"); });

            // Battery & actions row (y = 386)
            btnCharge80 = MakeBtn("80% CAP", 34, 388, 108, 30, NitroTheme.Emerald, delegate { controller.SetChargePolicy(80); });
            btnCharge100 = MakeBtn("100% FULL", 148, 388, 108, 30, NitroTheme.Amber, delegate { controller.SetChargePolicy(100); });
            btnResync = MakeBtn("RE-SYNC NOW", 476, 388, 114, 30, NitroTheme.Cyan, delegate { controller.TriggerResync(); });
            btnOpenLog = MakeBtn("OPEN LOG", 596, 388, 112, 30, NitroTheme.TextMuted, delegate { controller.OpenLogFile(); });

            Controls.AddRange(new Control[]
            {
                btnPowerAuto, btnPowerTurbo, btnPowerBalanced, btnPowerQuiet,
                btnFanSmart, btnFanAuto, btnFanMax,
                btnCharge80, btnCharge100, btnResync, btnOpenLog
            });
        }

        private NitroButton MakeBtn(string text, int x, int y, int w, int h, Color accent, EventHandler onClick)
        {
            NitroButton b = new NitroButton(text);
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.AccentColor = accent;
            b.BackColor = NitroTheme.Surface;
            b.Click += onClick;
            return b;
        }

        public void ApplyState(DashboardState s)
        {
            state = s;
            btnPowerAuto.IsActive = (s.PowerPolicy == "Auto");
            btnPowerTurbo.IsActive = (s.PowerPolicy == "Turbo");
            btnPowerBalanced.IsActive = (s.PowerPolicy == "Balanced");
            btnPowerQuiet.IsActive = (s.PowerPolicy == "Quiet");

            btnFanSmart.IsActive = (s.FanPolicy == "Smart");
            btnFanAuto.IsActive = (s.FanPolicy == "Auto");
            btnFanMax.IsActive = (s.FanPolicy == "Max");

            btnCharge80.IsActive = (s.ChargeLimit == 80);
            btnCharge100.IsActive = (s.ChargeLimit == 100);

            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                controller.RefreshTelemetryForDashboard();
                if (!uiTimer.Enabled) uiTimer.Start();
            }
            else
            {
                uiTimer.Stop();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            uiTimer.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (rectMinBtn.Contains(e.Location))
                {
                    WindowState = FormWindowState.Minimized;
                    return;
                }
                if (rectCloseBtn.Contains(e.Location))
                {
                    Hide();
                    return;
                }
                if (e.Y <= 54)
                {
                    NativeMethods.ReleaseCapture();
                    NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, NativeMethods.HTCAPTION, 0);
                    return;
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hm = rectMinBtn.Contains(e.Location);
            bool hc = rectCloseBtn.Contains(e.Location);
            if (hm != hoverMin || hc != hoverClose)
            {
                hoverMin = hm;
                hoverClose = hc;
                Cursor = (hm || hc) ? Cursors.Hand : Cursors.Default;
                Invalidate(new Rectangle(660, 8, 76, 36));
            }
            base.OnMouseMove(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            // 1. Matte obsidian background + ANV15-51 lid-inspired diagonal etching
            g.Clear(NitroTheme.BgObsidian);
            using (Pen lid = new Pen(NitroTheme.LidLine, 1.0f))
            {
                for (int x = -300; x < Width + 300; x += 44)
                {
                    g.DrawLine(lid, x, 0, x + 240, Height);
                }
            }
            using (Pen lidAccent = new Pen(Color.FromArgb(26, 230, 30, 42), 1.5f))
            {
                g.DrawLine(lidAccent, 480, 0, 740, 260);
                g.DrawLine(lidAccent, 502, 0, 740, 238);
            }

            // Outer frame border & glowing crimson top bar
            using (Pen outer = new Pen(NitroTheme.Border, 1.5f))
            {
                g.DrawRectangle(outer, 0, 0, Width - 1, Height - 1);
            }
            using (LinearGradientBrush topGlow = new LinearGradientBrush(
                new Rectangle(0, 0, Width, 3), NitroTheme.Crimson, Color.FromArgb(40, 230, 30, 42), LinearGradientMode.Horizontal))
            {
                g.FillRectangle(topGlow, 0, 0, Width, 3);
            }

            // 2. Top Header Bar
            DrawNitroEmblem(g, new Rectangle(20, 13, 28, 28), (state == null || state.OnAc) ? NitroTheme.Crimson : NitroTheme.Emerald);
            TextRenderer.DrawText(g, "NITRO V 15", fontTitle, new Rectangle(56, 9, 130, 22), NitroTheme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "POWERGUARD // DIRECT EC CONTROL", fontSub, new Rectangle(57, 29, 240, 14), NitroTheme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            // Status pill
            bool onAc = (state != null && state.OnAc);
            string pillText = onAc
                ? string.Format("WALL POWER  ·  {0}  ·  {1} Hz", state.ActiveMode.ToUpper(), state.RefreshHz)
                : string.Format("BATTERY ECO  ·  {0}  ·  {1} Hz", (state != null ? state.ActiveMode.ToUpper() : "QUIET"), (state != null ? state.RefreshHz : 60u));
            Color pillCol = onAc ? NitroTheme.Crimson : NitroTheme.Emerald;
            Rectangle pillRect = new Rectangle(410, 13, 242, 26);
            using (GraphicsPath pp = NitroTheme.CreateChamferRect(pillRect, 6))
            {
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(32, pillCol)))
                {
                    g.FillPath(pb, pp);
                }
                using (Pen ppen = new Pen(pillCol, 1.2f))
                {
                    g.DrawPath(ppen, pp);
                }
            }
            TextRenderer.DrawText(g, pillText, fontSub, pillRect, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // Min & Close buttons
            using (SolidBrush mb = new SolidBrush(hoverMin ? NitroTheme.SurfaceHover : NitroTheme.SurfaceDark))
            {
                g.FillRectangle(mb, rectMinBtn);
            }
            TextRenderer.DrawText(g, "—", fontSmall, rectMinBtn, NitroTheme.TextPrimary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            using (SolidBrush cb = new SolidBrush(hoverClose ? NitroTheme.Crimson : NitroTheme.SurfaceDark))
            {
                g.FillRectangle(cb, rectCloseBtn);
            }
            TextRenderer.DrawText(g, "×", fontSmall, rectCloseBtn, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // Divider under header
            using (Pen div = new Pen(NitroTheme.Border, 1f))
            {
                g.DrawLine(div, 20, 52, Width - 20, 52);
            }

            // 3. Telemetry Panels (CPU Gauge, GPU Gauge, Live Fan Curve Plot)
            Rectangle cpuCard = new Rectangle(20, 68, 186, 202);
            Rectangle gpuCard = new Rectangle(218, 68, 186, 202);
            Rectangle curveCard = new Rectangle(416, 68, 304, 202);

            DrawPanel(g, cpuCard, "CPU THERMAL", NitroTheme.Crimson);
            DrawPanel(g, gpuCard, "GPU THERMAL", NitroTheme.Cyan);
            DrawPanel(g, curveCard, "SMART FAN CURVE (AC)", NitroTheme.TextMuted);

            int cpuT = (state != null) ? state.CpuTempC : 0;
            int gpuT = (state != null) ? state.GpuTempC : 0;
            int cpuRpm = (state != null) ? state.CpuFanRpm : 0;
            int gpuRpm = (state != null) ? state.GpuFanRpm : 0;
            int cpuPct = (state != null) ? state.CpuTargetPct : -1;
            int gpuPct = (state != null) ? state.GpuTargetPct : -1;

            DrawGauge(g, cpuCard, cpuT, cpuRpm, cpuPct, "i7 / CPU");
            DrawGauge(g, gpuCard, gpuT, gpuRpm, gpuPct, "RTX / GPU");
            DrawFanCurvePlot(g, curveCard, cpuT, cpuPct, gpuT, gpuPct, onAc && state != null && state.FanPolicy == "Smart");

            // 4. Control Panels
            Rectangle powerCard = new Rectangle(20, 282, 356, 74);
            Rectangle fanCard = new Rectangle(386, 282, 334, 74);
            Rectangle batCard = new Rectangle(20, 366, 700, 64);

            DrawPanel(g, powerCard, "POWER PROFILE", NitroTheme.Crimson);
            DrawPanel(g, fanCard, "FAN CONTROL", NitroTheme.Cyan);
            DrawPanel(g, batCard, "BATTERY CARE  &  DIAGNOSTICS", NitroTheme.Emerald);

            // 5. Footer Strip
            Rectangle foot = new Rectangle(20, 444, 700, 32);
            using (GraphicsPath fp = NitroTheme.CreateChamferRect(foot, 5))
            {
                using (SolidBrush fb = new SolidBrush(NitroTheme.SurfaceDark))
                {
                    g.FillPath(fb, fp);
                }
                using (Pen fpen = new Pen(NitroTheme.Border, 1f))
                {
                    g.DrawPath(fpen, fp);
                }
            }
            string obsText = (state != null && state.ObsGpuPref == "GpuPreference=2;") ? "RTX 4050" : ((state != null && state.ObsGpuPref == "GpuPreference=1;") ? "Intel UHD" : "Manual");
            string abText = (state != null && !string.IsNullOrEmpty(state.LastAfterburnerProfile)) ? state.LastAfterburnerProfile : "none";
            string pollText = onAc ? "AC 2.5s EC Curve" : "DC 0% Idle Wakeups";
            string footStr = string.Format("OBS GPU: {0}    |    Afterburner: {1}    |    Battery Cap: {2}%    |    {3}",
                obsText, abText, (state != null ? state.ChargeLimit : 80), pollText);
            TextRenderer.DrawText(g, footStr, fontMicro, foot, NitroTheme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void DrawNitroEmblem(Graphics g, Rectangle r, Color accent)
        {
            using (GraphicsPath shield = NitroTheme.CreateChamferRect(r, 6))
            {
                using (SolidBrush sb = new SolidBrush(NitroTheme.Surface))
                {
                    g.FillPath(sb, shield);
                }
                using (Pen sp = new Pen(accent, 1.8f))
                {
                    g.DrawPath(sp, shield);
                }
            }
            using (Pen np = new Pen(accent, 2.6f))
            {
                np.StartCap = LineCap.Flat;
                np.EndCap = LineCap.Flat;
                np.LineJoin = LineJoin.Miter;
                g.DrawLines(np, new Point[]
                {
                    new Point(r.X + 7, r.Bottom - 6),
                    new Point(r.X + 7, r.Y + 6),
                    new Point(r.Right - 7, r.Bottom - 6),
                    new Point(r.Right - 7, r.Y + 6)
                });
            }
        }

        private void DrawPanel(Graphics g, Rectangle r, string title, Color accent)
        {
            using (GraphicsPath p = NitroTheme.CreateChamferRect(r, 8))
            {
                using (SolidBrush b = new SolidBrush(NitroTheme.Surface))
                {
                    g.FillPath(b, p);
                }
                using (Pen pen = new Pen(NitroTheme.Border, 1f))
                {
                    g.DrawPath(pen, p);
                }
            }
            using (SolidBrush bar = new SolidBrush(accent))
            {
                g.FillRectangle(bar, r.X + 12, r.Y + 11, 3, 10);
            }
            TextRenderer.DrawText(g, title, fontSection, new Rectangle(r.X + 20, r.Y + 7, r.Width - 28, 18), NitroTheme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        private void DrawGauge(Graphics g, Rectangle card, int tempC, int rpm, int targetPct, string subLabel)
        {
            Color col = (tempC > 0) ? NitroTheme.TempColor(tempC) : NitroTheme.TextMuted;
            Rectangle arcRect = new Rectangle(card.X + 31, card.Y + 36, 124, 124);

            // Track arc (240 deg sweep from 150 to 390)
            using (Pen track = new Pen(NitroTheme.GridLine, 10f))
            {
                track.StartCap = LineCap.Round;
                track.EndCap = LineCap.Round;
                g.DrawArc(track, arcRect, 150f, 240f);
            }

            float pct = Math.Max(0f, Math.Min(1f, (tempC - 25f) / 75f));
            float sweep = pct * 240f;
            if (sweep > 1f)
            {
                using (Pen glow = new Pen(Color.FromArgb(45, col), 16f))
                {
                    glow.StartCap = LineCap.Round;
                    glow.EndCap = LineCap.Round;
                    g.DrawArc(glow, arcRect, 150f, sweep);
                }
                using (Pen fg = new Pen(col, 10f))
                {
                    fg.StartCap = LineCap.Round;
                    fg.EndCap = LineCap.Round;
                    g.DrawArc(fg, arcRect, 150f, sweep);
                }
            }

            string tStr = (tempC > 0) ? (tempC + "°") : "--°";
            TextRenderer.DrawText(g, tStr, fontBig, new Rectangle(card.X, card.Y + 72, card.Width, 40), NitroTheme.TextPrimary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, subLabel, fontMicro, new Rectangle(card.X, card.Y + 112, card.Width, 16), col, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            string pctStr = (targetPct >= 0) ? (targetPct + "%") : "EC AUTO";
            string rpmStr = string.Format("{0} RPM  ·  {1}", rpm, pctStr);
            TextRenderer.DrawText(g, rpmStr, fontSmall, new Rectangle(card.X + 8, card.Y + 168, card.Width - 16, 24), NitroTheme.TextPrimary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void DrawFanCurvePlot(Graphics g, Rectangle card, int cpuT, int cpuPct, int gpuT, int gpuPct, bool smartActive)
        {
            Rectangle plot = new Rectangle(card.X + 36, card.Y + 34, card.Width - 52, card.Height - 62);
            using (SolidBrush bg = new SolidBrush(NitroTheme.SurfaceDark))
            {
                g.FillRectangle(bg, plot);
            }

            using (Pen grid = new Pen(NitroTheme.GridLine, 1f))
            {
                for (int p = 0; p <= 100; p += 25)
                {
                    int gy = plot.Bottom - (int)(plot.Height * (p / 100.0));
                    g.DrawLine(grid, plot.Left, gy, plot.Right, gy);
                    TextRenderer.DrawText(g, p + "%", fontMicro, new Rectangle(card.X + 4, gy - 7, 30, 14), NitroTheme.TextMuted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
                for (int t = 40; t <= 90; t += 10)
                {
                    int gx = plot.Left + (int)(plot.Width * ((t - 35.0) / 60.0));
                    g.DrawLine(grid, gx, plot.Top, gx, plot.Bottom);
                    TextRenderer.DrawText(g, t + "°", fontMicro, new Rectangle(gx - 12, plot.Bottom + 3, 24, 14), NitroTheme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
            using (Pen bdr = new Pen(NitroTheme.Border, 1f))
            {
                g.DrawRectangle(bdr, plot);
            }

            DrawCurveSeries(g, plot, cpuCurve, NitroTheme.Crimson, cpuT, cpuPct);
            DrawCurveSeries(g, plot, gpuCurve, NitroTheme.Cyan, gpuT, gpuPct);

            // Legend
            using (SolidBrush cb = new SolidBrush(NitroTheme.Crimson)) { g.FillRectangle(cb, card.X + 168, card.Y + 12, 10, 3); }
            TextRenderer.DrawText(g, "CPU", fontMicro, new Rectangle(card.X + 181, card.Y + 6, 30, 14), NitroTheme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            using (SolidBrush gb = new SolidBrush(NitroTheme.Cyan)) { g.FillRectangle(gb, card.X + 218, card.Y + 12, 10, 3); }
            TextRenderer.DrawText(g, "GPU", fontMicro, new Rectangle(card.X + 231, card.Y + 6, 30, 14), NitroTheme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            if (!smartActive)
            {
                string badge = (state != null && state.FanPolicy == "Max") ? "MAX BLAST ACTIVE" : "EC AUTO ACTIVE";
                TextRenderer.DrawText(g, badge, fontMicro, new Rectangle(plot.X, plot.Y + 4, plot.Width - 6, 16), NitroTheme.Amber, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }

        private void DrawCurveSeries(Graphics g, Rectangle plot, CurvePoint[] pts, Color col, int liveTemp, int livePct)
        {
            List<PointF> linePts = new List<PointF>();
            linePts.Add(MapPt(plot, 35, pts[0].SpeedPct));
            for (int i = 0; i < pts.Length; i++)
            {
                linePts.Add(MapPt(plot, pts[i].TempC, pts[i].SpeedPct));
            }
            linePts.Add(MapPt(plot, 95, pts[pts.Length - 1].SpeedPct));

            using (Pen pen = new Pen(col, 2f))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, linePts.ToArray());
            }

            using (SolidBrush ptBrush = new SolidBrush(col))
            {
                for (int i = 0; i < pts.Length; i++)
                {
                    PointF p = MapPt(plot, pts[i].TempC, pts[i].SpeedPct);
                    g.FillEllipse(ptBrush, p.X - 2.5f, p.Y - 2.5f, 5f, 5f);
                }
            }

            if (liveTemp > 0 && livePct >= 0)
            {
                PointF lp = MapPt(plot, Math.Max(35, Math.Min(95, liveTemp)), Math.Max(0, Math.Min(100, livePct)));
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(90, col)))
                {
                    g.FillEllipse(halo, lp.X - 7f, lp.Y - 7f, 14f, 14f);
                }
                using (SolidBrush core = new SolidBrush(Color.White))
                {
                    g.FillEllipse(core, lp.X - 3.5f, lp.Y - 3.5f, 7f, 7f);
                }
            }
        }

        private static PointF MapPt(Rectangle plot, int tempC, int pct)
        {
            float x = plot.Left + (float)(plot.Width * ((tempC - 35.0) / 60.0));
            float y = plot.Bottom - (float)(plot.Height * (pct / 100.0));
            return new PointF(x, y);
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
        private NitroDashboardForm dashboard;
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
        private string powerPolicy = "Auto";
        private string fanPolicy = "Smart";
        private int chargeLimit = 80;
        private uint acRefreshHz = 144u;
        private uint dcRefreshHz = 60u;
        private string afterburnerAcProfile = "-profile1";
        private string afterburnerDcProfile = "-profile3";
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

            iconAc = CreateNitroTrayIcon(NitroTheme.Crimson);
            iconDc = CreateNitroTrayIcon(NitroTheme.Emerald);

            BuildTrayUi();
            dashboard = new NitroDashboardForm(this, CpuCurve, GpuCurve);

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

        private Icon CreateNitroTrayIcon(Color accent)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (GraphicsPath shield = NitroTheme.CreateChamferRect(new Rectangle(0, 0, 15, 15), 3))
                {
                    using (SolidBrush bg = new SolidBrush(NitroTheme.BgObsidian))
                    {
                        g.FillPath(bg, shield);
                    }
                    using (Pen bp = new Pen(accent, 1.3f))
                    {
                        g.DrawPath(bp, shield);
                    }
                }
                using (Pen np = new Pen(accent, 2.0f))
                {
                    np.StartCap = LineCap.Flat;
                    np.EndCap = LineCap.Flat;
                    np.LineJoin = LineJoin.Miter;
                    g.DrawLines(np, new Point[]
                    {
                        new Point(4, 12),
                        new Point(4, 4),
                        new Point(11, 12),
                        new Point(11, 4)
                    });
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
            menu.Renderer = new NitroMenuRenderer();
            menu.BackColor = NitroTheme.SurfaceDark;
            menu.ForeColor = NitroTheme.TextPrimary;
            menu.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);

            ToolStripMenuItem miOpen = new ToolStripMenuItem("Open Nitro Dashboard", null, delegate { ShowDashboard(); });
            miOpen.Font = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            menu.Items.Add(miOpen);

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
            menu.Items.Add(new ToolStripMenuItem("Re-sync Now", null, delegate { TriggerResync(); }));
            menu.Items.Add(new ToolStripMenuItem("Open Log", null, delegate { OpenLogFile(); }));
            menu.Items.Add(new ToolStripMenuItem("Exit (Restore EC Auto)", null, delegate { ExitCleanly(); }));

            trayIcon = new NotifyIcon();
            trayIcon.Icon = iconAc;
            trayIcon.Text = "NitroPowerGuard";
            trayIcon.ContextMenuStrip = menu;
            trayIcon.Visible = true;
            trayIcon.MouseClick += delegate(object s, MouseEventArgs me)
            {
                if (me.Button == MouseButtons.Left) { ShowDashboard(); }
            };
            trayIcon.DoubleClick += delegate { ShowDashboard(); };

            UpdateMenuChecks();
        }

        public void ShowDashboard()
        {
            if (dashboard == null || dashboard.IsDisposed) return;
            RefreshTelemetryForDashboard();
            if (!dashboard.Visible)
            {
                dashboard.Show();
            }
            if (dashboard.WindowState == FormWindowState.Minimized)
            {
                dashboard.WindowState = FormWindowState.Normal;
            }
            dashboard.BringToFront();
            dashboard.Activate();
        }

        public void RefreshTelemetryForDashboard()
        {
            if (isAdmin)
            {
                SampleReadOnlyTelemetry();
            }
            UpdateTooltipAndMenu();
            PushDashboardState();
        }

        public void TriggerResync()
        {
            ApplyAll("ManualResync", true);
        }

        private void PushDashboardState()
        {
            if (dashboard == null || dashboard.IsDisposed) return;
            DashboardState s = new DashboardState();
            s.IsAdmin = isAdmin;
            s.OnAc = (currentAc == 1);
            s.PowerPolicy = powerPolicy;
            s.ActiveMode = activeMode;
            s.FanPolicy = fanPolicy;
            s.ChargeLimit = chargeLimit;
            s.RefreshHz = NativeMethods.GetCurrentRefreshRate();
            s.ObsGpuPref = activeObsPref;
            s.LastAfterburnerProfile = lastAbProfile;
            s.CpuTempC = lastCpuTemp;
            s.GpuTempC = lastGpuTemp;
            s.CpuFanRpm = lastCpuRpm;
            s.GpuFanRpm = lastGpuRpm;
            s.CpuTargetPct = lastCpuPct;
            s.GpuTargetPct = lastGpuPct;
            dashboard.ApplyState(s);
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

        public void SetPowerPolicy(string p)
        {
            powerPolicy = p;
            SaveConfig();
            UpdateMenuChecks();
            ApplyAll("MenuPower:" + p, false);
        }

        public void SetFanPolicy(string f)
        {
            fanPolicy = f;
            fanCurveLatched = false;
            lastCpuPct = -1;
            lastGpuPct = -1;
            SaveConfig();
            UpdateMenuChecks();
            ApplyAll("MenuFan:" + f, false);
        }

        public void SetChargePolicy(int pct)
        {
            chargeLimit = pct;
            SaveConfig();
            UpdateMenuChecks();
            string detail;
            bool ok = AcerWmi.SetBatteryChargeLimit(pct, out detail);
            Log("CHARGE | ok=" + ok + " | " + detail);
            WriteStatusJson();
            PushDashboardState();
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

            // 4. Fan control (read-only polling on AC; timer stopped completely on DC)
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

            // 5. Tray icon & dashboard
            trayIcon.Icon = onAc ? iconAc : iconDc;
            UpdateTooltipAndMenu();
            PushDashboardState();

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
                        invoker.BeginInvoke((MethodInvoker)delegate
                        {
                            WriteStatusJson();
                            PushDashboardState();
                        });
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
            if (dashboard != null && dashboard.Visible)
            {
                PushDashboardState();
            }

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

        public void OpenLogFile()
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
            if (dashboard != null && !dashboard.IsDisposed)
            {
                dashboard.Close();
                dashboard.Dispose();
            }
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
