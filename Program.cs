using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Reflection;

// AsusFanMode - 用外接键盘切换 ASUS 风扇/性能模式的小工具
// License: MIT
[assembly: AssemblyTitle("AsusFanMode")]
[assembly: AssemblyDescription("Switch ASUS fan/performance mode from an external keyboard (ATKACPI)")]
[assembly: AssemblyProduct("AsusFanMode")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

// ===== ASUS ATKACPI interop (same channel as G-Helper) =====
static class Atk
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
        IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, byte[] lpInBuffer, uint nInBufferSize,
        byte[] lpOutBuffer, uint nOutBufferSize, ref uint lpBytesReturned, IntPtr lpOverlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr hObject);

    const uint GENERIC_READ = 0x80000000;
    const uint GENERIC_WRITE = 0x40000000;
    const uint FILE_SHARE_READ = 1;
    const uint FILE_SHARE_WRITE = 2;
    const uint OPEN_EXISTING = 3;
    const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    const uint CONTROL_CODE = 0x0022240C;
    const uint DSTS = 0x53545344;
    const uint DEVS = 0x53564544;

    static uint Call(uint method, uint dev, uint status)
    {
        IntPtr h = CreateFile(@"\\.\ATKACPI", GENERIC_READ | GENERIC_WRITE,
            FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
        if (h == new IntPtr(-1))
            throw new Exception("无法打开 \\\\.\\ATKACPI (err=" + Marshal.GetLastWin32Error() + ")");
        try
        {
            byte[] inb = new byte[16];
            BitConverter.GetBytes(method).CopyTo(inb, 0);
            BitConverter.GetBytes((uint)8).CopyTo(inb, 4);
            BitConverter.GetBytes(dev).CopyTo(inb, 8);
            BitConverter.GetBytes(status).CopyTo(inb, 12);
            byte[] outb = new byte[16];
            uint ret = 0;
            if (!DeviceIoControl(h, CONTROL_CODE, inb, (uint)inb.Length, outb, (uint)outb.Length, ref ret, IntPtr.Zero))
                throw new Exception("DeviceIoControl 失败 (err=" + Marshal.GetLastWin32Error() + ")");
            return BitConverter.ToUInt32(outb, 0);
        }
        finally { CloseHandle(h); }
    }

    public static uint Get(uint dev) { return Call(DSTS, dev, 0); }
    public static int Set(uint dev, uint status) { return (int)Call(DEVS, dev, status); }
    public static bool Supported(uint dev)
    {
        try { long v = (long)Get(dev) - 65536; return v >= 0; }
        catch { return false; }
    }
}

// ===== fan-mode logic =====
static class Ctrl
{
    public static readonly uint[] Candidates = new uint[] { 0x00110018, 0x00110019, 0x00120075 };
    public static readonly string[] Order = new string[] { "Silent", "Balanced", "Turbo" };

    public static string BaseDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AsusFanMode"); }
    }
    public static string StateFile { get { return Path.Combine(BaseDir, "state.txt"); } }
    public static string DeviceFile { get { return Path.Combine(BaseDir, "device.txt"); } }

    public static int ToValue(string mode)
    {
        if (mode == "Silent") return 2;
        if (mode == "Turbo") return 1;
        return 0;
    }
    public static string CnName(string mode)
    {
        if (mode == "Silent") return "静音";
        if (mode == "Turbo") return "增压";
        return "平衡";
    }

    public static uint DeviceId()
    {
        try
        {
            if (File.Exists(DeviceFile))
            {
                string t = File.ReadAllText(DeviceFile).Trim();
                if (t.Length > 0) return Convert.ToUInt32(t, 16);
            }
        }
        catch { }
        foreach (uint id in Candidates)
        {
            if (Atk.Supported(id))
            {
                try { Directory.CreateDirectory(BaseDir); File.WriteAllText(DeviceFile, string.Format("{0:X8}", id)); }
                catch { }
                return id;
            }
        }
        throw new Exception("未找到可用风扇模式设备（0x00110018 / 0x00110019 / 0x00120075）。");
    }

    public static string Current()
    {
        try
        {
            if (File.Exists(StateFile))
            {
                string t = File.ReadAllText(StateFile).Trim();
                if (Array.IndexOf(Order, t) >= 0) return t;
            }
        }
        catch { }
        return "Balanced";
    }

    public static void Save(string m)
    {
        try { Directory.CreateDirectory(BaseDir); File.WriteAllText(StateFile, m); }
        catch { }
    }

    public static string SetMode(string mode)
    {
        uint dev = DeviceId();
        int r = Atk.Set(dev, (uint)ToValue(mode));
        if (r != 1) throw new Exception("DEVS 返回 " + r + "（期望 1）");
        Save(mode);
        return mode;
    }

    public static string Cycle(bool back)
    {
        string cur = Current();
        int i = Array.IndexOf(Order, cur);
        if (i < 0) i = 1;
        int step = back ? 2 : 1;
        i = (i + step) % 3;
        return SetMode(Order[i]);
    }

    public static bool IsAdmin()
    {
        try
        {
            System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent();
            System.Security.Principal.WindowsPrincipal p = new System.Security.Principal.WindowsPrincipal(id);
            return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public static string Probe()
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Backend: ATKACPI");
        sb.AppendLine("Admin: " + IsAdmin());
        foreach (uint id in Candidates)
        {
            string raw;
            bool sup;
            try
            {
                uint v = Atk.Get(id);
                sup = ((long)v - 65536) >= 0;
                raw = string.Format("0x{0:X8}", v);
            }
            catch (Exception e) { sup = false; raw = "ERR: " + e.Message; }
            sb.AppendLine(string.Format("0x{0:X8}  supported={1}  DSTS={2}", id, sup, raw));
        }
        return sb.ToString().TrimEnd();
    }
}

// ===== on-screen display (center of screen) =====
class Osd : Form
{
    Timer timer;
    public Osd(string text)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(24, 24, 24);
        Opacity = 0.9;
        Label lbl = new Label();
        lbl.Text = text;
        lbl.ForeColor = Color.White;
        lbl.BackColor = Color.Transparent;
        lbl.Font = new Font("Microsoft YaHei UI", 24f, FontStyle.Bold);
        lbl.AutoSize = true;
        Controls.Add(lbl);
        Size sz = TextRenderer.MeasureText(text, lbl.Font);
        int w = sz.Width + 90;
        int h = sz.Height + 56;
        ClientSize = new Size(w, h);
        lbl.Location = new Point((w - sz.Width) / 2, (h - sz.Height) / 2);
        Rectangle scr = Screen.PrimaryScreen.Bounds;
        Location = new Point(scr.X + (scr.Width - w) / 2, scr.Y + (scr.Height - h) / 2);
        timer = new Timer();
        timer.Interval = 1500;
        timer.Tick += new EventHandler(OnTick);
        timer.Start();
    }
    void OnTick(object sender, EventArgs e) { timer.Stop(); Close(); }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            return cp;
        }
    }
}

// ===== hidden window that owns the global hotkeys =====
class HotkeyForm : Form
{
    public const int WM_HOTKEY = 0x0312;
    const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004, VK_F5 = 0x74;
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public event Action<int> Hotkey;
    public bool Reg1, Reg2;

    public HotkeyForm()
    {
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        Size = new Size(1, 1);
        IntPtr h = Handle; // force handle creation
        Reg1 = RegisterHotKey(h, 1, MOD_CONTROL | MOD_SHIFT, VK_F5);
        Reg2 = RegisterHotKey(h, 2, MOD_CONTROL | MOD_ALT | MOD_SHIFT, VK_F5);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            if (Hotkey != null) Hotkey(m.WParam.ToInt32());
            return;
        }
        base.WndProc(ref m);
    }
    protected override void Dispose(bool disposing)
    {
        try { UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); } catch { }
        base.Dispose(disposing);
    }
}

// ===== tray application =====
class AppCtx : ApplicationContext
{
    NotifyIcon ni;
    HotkeyForm hk;
    Osd current;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "AsusFanMode";

    public AppCtx()
    {
        ni = new NotifyIcon();
        Icon appIcon = null;
        try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        ni.Icon = (appIcon != null) ? appIcon : SystemIcons.Application;
        ni.Text = "ASUS 风扇模式 (Ctrl+Shift+F5)";
        ni.Visible = true;

        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("切换风扇模式    Ctrl+Shift+F5", null, new EventHandler(delegate { Cycle(false); }));
        menu.Items.Add("反向切换    Ctrl+Alt+Shift+F5", null, new EventHandler(delegate { Cycle(true); }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("查看当前模式", null, new EventHandler(delegate { ShowStatus(); }));
        menu.Items.Add("诊断 (Probe)", null, new EventHandler(delegate { ShowProbe(); }));
        menu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem startup = new ToolStripMenuItem("开机自启");
        startup.CheckOnClick = true;
        startup.Checked = IsStartupEnabled();
        startup.Click += new EventHandler(delegate { ToggleStartup(); startup.Checked = IsStartupEnabled(); });
        menu.Items.Add(startup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, new EventHandler(delegate { ExitApp(); }));
        ni.ContextMenuStrip = menu;
        ni.DoubleClick += new EventHandler(delegate { ShowStatus(); });

        hk = new HotkeyForm();
        hk.Hotkey += new Action<int>(OnHotkey);

        if (!hk.Reg1)
            ni.ShowBalloonTip(4000, "ASUS 风扇模式", "快捷键 Ctrl+Shift+F5 注册失败（可能被其它程序占用）。仍可右键托盘图标切换。", ToolTipIcon.Warning);
    }

    void OnHotkey(int id)
    {
        if (id == 1) Cycle(false);
        else if (id == 2) Cycle(true);
    }

    void Cycle(bool back)
    {
        try { ShowOsd("风扇模式：" + Ctrl.CnName(Ctrl.Cycle(back))); }
        catch (Exception e) { ShowOsd("切换失败：" + e.Message); }
    }

    void ShowStatus()
    {
        try { ShowOsd("当前风扇模式：" + Ctrl.CnName(Ctrl.Current())); }
        catch (Exception e) { ShowOsd("读取失败：" + e.Message); }
    }

    void ShowProbe()
    {
        MessageBox.Show(Ctrl.Probe(), "AsusFanMode 诊断", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void ShowOsd(string text)
    {
        try
        {
            if (current != null) { try { current.Close(); } catch { } current = null; }
            current = new Osd(text);
            current.FormClosed += new FormClosedEventHandler(delegate { current = null; });
            current.Show();
        }
        catch { }
    }

    bool IsStartupEnabled()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                if (k == null) return false;
                return k.GetValue(RunName) != null;
            }
        }
        catch { return false; }
    }

    void ToggleStartup()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (k == null) return;
                if (k.GetValue(RunName) != null) k.DeleteValue(RunName, false);
                else k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
            }
        }
        catch (Exception e) { MessageBox.Show("设置开机自启失败：" + e.Message); }
    }

    void ExitApp()
    {
        try { if (hk != null) hk.Dispose(); } catch { }
        try { if (ni != null) { ni.Visible = false; ni.Dispose(); } } catch { }
        ExitThread();
    }
}

static class Program
{
    const string MutexName = "AsusFanMode_SingleInstance_v1";

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0].Length > 0 && args[0][0] == '-')
            return RunCli(args);

        bool created;
        System.Threading.Mutex mtx = new System.Threading.Mutex(true, MutexName, out created);
        if (!created) return 0;
        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new AppCtx());
        }
        catch (Exception e)
        {
            MessageBox.Show("启动失败：" + e.Message, "AsusFanMode", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        GC.KeepAlive(mtx);
        return 0;
    }

    static int RunCli(string[] args)
    {
        string outFile = null;
        string action = null;
        bool back = false;
        string setMode = null;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "-out" && i + 1 < args.Length) outFile = args[++i];
            else if (a == "-probe") action = "probe";
            else if (a == "-status") action = "status";
            else if (a == "-cycle") action = "cycle";
            else if (a == "-back") back = true;
            else if (a == "-set" && i + 1 < args.Length) { action = "set"; setMode = args[++i]; }
        }
        string result;
        int code = 0;
        try
        {
            if (action == "probe") result = Ctrl.Probe();
            else if (action == "status")
                result = "OK " + Ctrl.Current() + " (device=0x" + string.Format("{0:X8}", Ctrl.DeviceId()) + ", backend=ATKACPI)";
            else if (action == "cycle") result = "OK " + Ctrl.Cycle(back);
            else if (action == "set" && setMode != null) result = "OK " + Ctrl.SetMode(setMode);
            else result = "ERR unknown action";
        }
        catch (Exception e) { result = "ERR " + e.Message; code = 1; }
        if (outFile != null) { try { File.WriteAllText(outFile, result, Encoding.UTF8); } catch { } }
        else { try { Console.WriteLine(result); } catch { } }
        return code;
    }
}
