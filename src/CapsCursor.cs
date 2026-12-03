// CapsCursor - system tray app that swaps the Windows text (I-beam) cursor for a version
// with a capital "A" while Caps Lock is on or Shift is held, and restores it otherwise.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Caps Cursor")]
[assembly: AssemblyProduct("Caps Cursor")]
[assembly: AssemblyDescription("Shows a capital-A text cursor while Caps Lock or Shift is active")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace CapsCursor
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "Local\\CapsCursor.SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show("Caps Cursor is already running (look for it in the system tray).",
                        "Caps Cursor", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                // Whatever happens, never leave the user with a swapped cursor.
                Application.ThreadException += delegate { CursorSwitcher.RestoreDefault(); };
                AppDomain.CurrentDomain.UnhandledException += delegate { CursorSwitcher.RestoreDefault(); };
                AppDomain.CurrentDomain.ProcessExit += delegate { CursorSwitcher.RestoreDefault(); };

                Application.Run(new TrayContext());
            }
        }
    }

    enum TriggerMode { CapsOrShift = 0, CapsOnly = 1, CapitalsOnly = 2 }

    // ------------------------------------------------------------------ tray UI
    sealed class TrayContext : ApplicationContext
    {
        const string RegKey = @"Software\CapsCursor";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "CapsCursor";

        readonly NotifyIcon tray;
        readonly Icon iconOn, iconOff;
        readonly ToolStripMenuItem statusItem, enabledItem, startupItem;
        readonly ToolStripMenuItem modeCapsOrShift, modeCapsOnly, modeCapitals;
        readonly System.Windows.Forms.Timer pollTimer, kickTimer;
        readonly KeyboardHook hook;
        readonly CursorSwitcher switcher;

        bool enabled = true;
        TriggerMode mode = TriggerMode.CapsOrShift;
        bool? lastCaps, lastShift;
        bool lastApplied;

        public TrayContext()
        {
            LoadSettings();
            switcher = new CursorSwitcher();

            iconOn = LoadIcon("app_on.ico");
            iconOff = LoadIcon("app_off.ico");

            var menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("Caps Lock: off") { Enabled = false };
            enabledItem = new ToolStripMenuItem("Enabled", null, delegate { enabled = !enabled; SaveSettings(); Refresh(true); });
            modeCapsOrShift = new ToolStripMenuItem("Caps Lock or Shift", null, delegate { SetMode(TriggerMode.CapsOrShift); });
            modeCapsOnly = new ToolStripMenuItem("Caps Lock only", null, delegate { SetMode(TriggerMode.CapsOnly); });
            modeCapitals = new ToolStripMenuItem("Only when typing capitals (Caps XOR Shift)", null, delegate { SetMode(TriggerMode.CapitalsOnly); });
            var modeMenu = new ToolStripMenuItem("Show the A cursor when");
            modeMenu.DropDownItems.AddRange(new ToolStripItem[] { modeCapsOrShift, modeCapsOnly, modeCapitals });
            startupItem = new ToolStripMenuItem("Start with Windows", null, delegate { ToggleStartup(); });

            menu.Items.Add(new ToolStripMenuItem("Caps Cursor") { Enabled = false, Font = new Font(menu.Font, FontStyle.Bold) });
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(enabledItem);
            menu.Items.Add(modeMenu);
            menu.Items.Add(startupItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Exit", null, delegate { ExitThread(); }));
            menu.Opening += delegate { UpdateMenu(); };

            tray = new NotifyIcon
            {
                Icon = iconOff,
                Text = "Caps Cursor",
                ContextMenuStrip = menu,
                Visible = true
            };
            tray.DoubleClick += delegate { enabled = !enabled; SaveSettings(); Refresh(true); };

            // A low-level keyboard hook gives an instant reaction to Caps Lock / Shift;
            // the poll timer is a safety net (e.g. Caps Lock toggled from another session or by software).
            kickTimer = new System.Windows.Forms.Timer { Interval = 15 };
            kickTimer.Tick += delegate { kickTimer.Stop(); Refresh(false); };
            hook = new KeyboardHook(delegate { kickTimer.Stop(); kickTimer.Start(); });

            pollTimer = new System.Windows.Forms.Timer { Interval = 150 };
            pollTimer.Tick += delegate { Refresh(false); };
            pollTimer.Start();

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.UserPreferenceChanged += OnUserPrefChanged;
            SystemEvents.SessionEnding += delegate { CursorSwitcher.RestoreDefault(); };

            Refresh(true);
        }

        void OnDisplayChanged(object s, EventArgs e) { switcher.Reload(); Refresh(true); }

        void OnUserPrefChanged(object s, UserPreferenceChangedEventArgs e)
        {
            // Cursor size / scheme changed in Settings: rebuild at the new size.
            if (e.Category == UserPreferenceCategory.Mouse || e.Category == UserPreferenceCategory.Accessibility)
            {
                switcher.Reload();
                Refresh(true);
            }
        }

        void SetMode(TriggerMode m) { mode = m; SaveSettings(); Refresh(true); }

        void Refresh(bool force)
        {
            bool caps = (Native.GetKeyState(Native.VK_CAPITAL) & 1) != 0;
            bool shift = (Native.GetAsyncKeyState(Native.VK_SHIFT) & 0x8000) != 0;
            if (!force && lastCaps == caps && lastShift == shift) return;
            lastCaps = caps;
            lastShift = shift;

            bool active;
            switch (mode)
            {
                case TriggerMode.CapsOnly: active = caps; break;
                case TriggerMode.CapitalsOnly: active = caps ^ shift; break;
                default: active = caps || shift; break;
            }
            active = active && enabled;

            if (force || active != lastApplied)
            {
                if (active) switcher.ApplyCaps(); else switcher.ApplyNormal();
                lastApplied = active;
            }

            tray.Icon = active ? iconOn : iconOff;
            string t = "Caps Cursor - " + (!enabled ? "paused" : caps ? "CAPS LOCK ON" : "Caps Lock off");
            tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        }

        void UpdateMenu()
        {
            bool caps = (Native.GetKeyState(Native.VK_CAPITAL) & 1) != 0;
            statusItem.Text = "Caps Lock: " + (caps ? "ON" : "off") + (enabled ? "" : "  (paused)");
            enabledItem.Checked = enabled;
            modeCapsOrShift.Checked = mode == TriggerMode.CapsOrShift;
            modeCapsOnly.Checked = mode == TriggerMode.CapsOnly;
            modeCapitals.Checked = mode == TriggerMode.CapitalsOnly;
            startupItem.Checked = IsStartupEnabled();
        }

        // ---- settings
        void LoadSettings()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RegKey))
            {
                if (k == null) return;
                enabled = Convert.ToInt32(k.GetValue("Enabled", 1)) != 0;
                int m = Convert.ToInt32(k.GetValue("Mode", 0));
                if (m >= 0 && m <= 2) mode = (TriggerMode)m;
            }
        }

        void SaveSettings()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RegKey))
            {
                k.SetValue("Enabled", enabled ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("Mode", (int)mode, RegistryValueKind.DWord);
            }
        }

        static bool IsStartupEnabled()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue(RunValue) != null;
        }

        static void ToggleStartup()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (k.GetValue(RunValue) != null) k.DeleteValue(RunValue, false);
                else k.SetValue(RunValue, "\"" + Application.ExecutablePath + "\"");
            }
        }

        static Icon LoadIcon(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("CapsCursor." + name))
                return new Icon(s, SystemInformation.SmallIconSize);
        }

        protected override void ExitThreadCore()
        {
            pollTimer.Stop();
            kickTimer.Stop();
            hook.Dispose();
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPrefChanged;
            CursorSwitcher.RestoreDefault();
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }
    }

    // ------------------------------------------------------------------ cursor swapping
    sealed class CursorSwitcher
    {
        IntPtr capsCursor = IntPtr.Zero;

        public CursorSwitcher()
        {
            // Start from a clean state in case a previous run was killed while active.
            RestoreDefault();
            Reload();
        }

        public void Reload()
        {
            if (capsCursor != IntPtr.Zero) { Native.DestroyCursor(capsCursor); capsCursor = IntPtr.Zero; }
            string file = CursorFile();
            int size = DesiredCursorSize();
            capsCursor = Native.LoadImage(IntPtr.Zero, file, Native.IMAGE_CURSOR, size, size, Native.LR_LOADFROMFILE);
        }

        public void ApplyCaps()
        {
            if (capsCursor == IntPtr.Zero) return;
            // SetSystemCursor takes ownership of (and destroys) the handle, so hand it a copy.
            IntPtr copy = Native.CopyIcon(capsCursor);
            if (copy != IntPtr.Zero && Native.SetSystemCursor(copy, Native.OCR_IBEAM))
                Nudge();
        }

        public void ApplyNormal()
        {
            RestoreDefault();
            Nudge();
        }

        // Reloads every system cursor from the user's current cursor scheme.
        public static void RestoreDefault()
        {
            Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, 0);
        }

        // The new shape only shows after the next WM_SETCURSOR; a zero-distance move triggers it.
        static void Nudge()
        {
            Native.POINT p;
            if (Native.GetCursorPos(out p)) Native.SetCursorPos(p.X, p.Y);
        }

        static int DesiredCursorSize()
        {
            int baseSize = 32;
            using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors"))
            {
                if (k != null)
                {
                    object v = k.GetValue("CursorBaseSize");
                    if (v is int && (int)v >= 16) baseSize = (int)v;
                }
            }
            float dpi = 96f;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX;
            return Math.Max(16, (int)Math.Round(baseSize * dpi / 96f));
        }

        // A caps_ibeam.cur next to the exe wins (so it can be customised); otherwise use the built-in one.
        static string CursorFile()
        {
            string local = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "caps_ibeam.cur");
            if (File.Exists(local)) return local;

            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CapsCursor");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "caps_ibeam.cur");
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("CapsCursor.caps_ibeam.cur"))
            using (var f = File.Create(path))
                s.CopyTo(f);
            return path;
        }
    }

    // ------------------------------------------------------------------ keyboard hook
    sealed class KeyboardHook : IDisposable
    {
        readonly Native.LowLevelKeyboardProc proc; // keep a reference so the GC doesn't collect it
        readonly Action onRelevantKey;
        IntPtr handle;

        public KeyboardHook(Action onRelevantKey)
        {
            this.onRelevantKey = onRelevantKey;
            proc = Callback;
            using (var p = Process.GetCurrentProcess())
            using (var m = p.MainModule)
                handle = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, proc, Native.GetModuleHandle(m.ModuleName), 0);
        }

        IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int vk = Marshal.ReadInt32(lParam);
                if (vk == Native.VK_CAPITAL || vk == Native.VK_SHIFT || vk == Native.VK_LSHIFT || vk == Native.VK_RSHIFT)
                    onRelevantKey();
            }
            return Native.CallNextHookEx(handle, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero) { Native.UnhookWindowsHookEx(handle); handle = IntPtr.Zero; }
        }
    }

    // ------------------------------------------------------------------ Win32
    static class Native
    {
        public const int VK_SHIFT = 0x10, VK_CAPITAL = 0x14, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1;
        public const uint OCR_IBEAM = 32513;
        public const uint SPI_SETCURSORS = 0x0057;
        public const uint IMAGE_CURSOR = 2;
        public const uint LR_LOADFROMFILE = 0x10;
        public const int WH_KEYBOARD_LL = 13;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] public static extern short GetKeyState(int vKey);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetSystemCursor(IntPtr hcur, uint id);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint param, IntPtr vparam, uint winIni);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr LoadImage(IntPtr hinst, string name, uint type, int cx, int cy, uint load);
        [DllImport("user32.dll")] public static extern IntPtr CopyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool DestroyCursor(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
    }
}
