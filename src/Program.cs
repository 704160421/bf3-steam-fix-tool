using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BF3FixTool
{
    internal static class Program
    {
        public const string AppId = "1238820"; // Battlefield 3 on Steam
        public static bool AutoLaunch; // --launch: start the game right away (desktop shortcut)
        public const string Version = "1.4.1";

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--fix")
            {
                // Elevated helper mode: perform one admin action, log to a temp file, exit.
                string gamePath = args.Length >= 3 ? args[2] : "";
                int code = ElevatedFix.Run(args[1], gamePath);
                Environment.Exit(code);
                return;
            }

            foreach (string a in args) if (a == "--launch") AutoLaunch = true;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                ReportCrash(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                ReportCrash(e.ExceptionObject as Exception);
            };
            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                ReportCrash(ex);
            }
        }

        private static void ReportCrash(Exception ex)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BF3FixTool");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "crash.log");
                File.AppendAllText(file,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " v" + Version + Environment.NewLine +
                    (ex == null ? "(unknown)" : ex.ToString()) + Environment.NewLine + Environment.NewLine);
                MessageBox.Show("工具启动出错，错误已记录到：\n" + file +
                    "\n\n请把这个文件或截图发回来。\n\n" + (ex == null ? "" : ex.Message),
                    "战地3启动修复工具", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }

        public static string AppDataDir
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "BF3FixTool");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string BackupRoot
        {
            get
            {
                string dir = Path.Combine(AppDataDir, "Backups");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static bool IsAdmin()
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                WindowsPrincipal p = new WindowsPrincipal(id);
                return p.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }

    // ------------------------------------------------------------------
    // Actions that need administrator rights. Run in a short-lived
    // elevated copy of this same exe (--fix <id>), never by elevating
    // the whole GUI, so Steam / EA / browser privilege levels stay sane.
    // ------------------------------------------------------------------
    internal static class ElevatedFix
    {
        public static string LogFile
        {
            get { return Path.Combine(Path.GetTempPath(), "bf3fix_elevated.log"); }
        }

        private static void Log(string msg)
        {
            try { File.AppendAllText(LogFile, DateTime.Now.ToString("HH:mm:ss") + " " + msg + "\r\n", Encoding.UTF8); }
            catch { }
        }

        public static int Run(string id, string gamePath)
        {
            try { File.WriteAllText(LogFile, "", Encoding.UTF8); } catch { }
            try
            {
                if (id == "license") ClearLicense();
                else if (id == "license-restore") RestoreLicense();
                else if (id == "pb") PunkBuster(gamePath);
                else if (id == "locale-en") SetLocale("en-US");
                else if (id == "locale-zh") SetLocale("zh-CN");
                else if (id == "kill-ea") KillEa();
                else if (id == "regpath") FixRegistryPath(gamePath);
                else { Log("未知修复项: " + id); return 2; }
                Log("完成: " + id);
                return 0;
            }
            catch (Exception ex)
            {
                Log("失败: " + ex.Message);
                return 1;
            }
        }

        private static string LicenseDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    @"Electronic Arts\EA Services\License");
            }
        }

        private static void ClearLicense()
        {
            string dir = LicenseDir;
            if (!Directory.Exists(dir)) { Log("许可证文件夹不存在，无需清理: " + dir); return; }
            string backup = Path.Combine(Program.BackupRoot,
                "License_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(backup);
            int n = 0;
            foreach (string f in Directory.GetFiles(dir, "*.dlf"))
            {
                File.Copy(f, Path.Combine(backup, Path.GetFileName(f)), true);
                File.Delete(f);
                n++;
            }
            Log("已备份并清除 " + n + " 个 EA 许可证文件，备份在: " + backup);
        }

        private static void RestoreLicense()
        {
            string[] dirs = Directory.GetDirectories(Program.BackupRoot, "License_*");
            if (dirs.Length == 0) { Log("没有找到许可证备份。"); return; }
            Array.Sort(dirs);
            string latest = dirs[dirs.Length - 1];
            Directory.CreateDirectory(LicenseDir);
            int n = 0;
            foreach (string f in Directory.GetFiles(latest, "*.dlf"))
            {
                File.Copy(f, Path.Combine(LicenseDir, Path.GetFileName(f)), true);
                n++;
            }
            Log("已从备份恢复 " + n + " 个许可证文件: " + latest);
        }

        private static void RunCmd(string file, string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo(file, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string outp = p.StandardOutput.ReadToEnd();
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit(30000);
                if (!string.IsNullOrEmpty(outp.Trim())) Log(outp.Trim());
                if (!string.IsNullOrEmpty(err.Trim())) Log(err.Trim());
                if (p.ExitCode != 0)
                    Log("[警告] 命令返回 " + p.ExitCode + ": " + file + " " + args);
            }
        }

        private static void PunkBuster(string gamePath)
        {
            // Start PB services if they exist.
            RunCmd("sc.exe", "config PnkBstrA start= auto");
            RunCmd("sc.exe", "start PnkBstrA");
            RunCmd("sc.exe", "config PnkBstrB start= auto");
            RunCmd("sc.exe", "start PnkBstrB");

            // Firewall allow rules (idempotent enough: delete then add).
            List<string> progs = new List<string>();
            if (!string.IsNullOrEmpty(gamePath))
            {
                progs.Add(Path.Combine(gamePath, "bf3.exe"));
                progs.Add(Path.Combine(gamePath, @"pb\PnkBstrB.exe"));
            }
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            progs.Add(Path.Combine(sys, "PnkBstrA.exe"));
            progs.Add(Path.Combine(sys, "PnkBstrB.exe"));
            foreach (string prog in progs)
            {
                if (!File.Exists(prog)) { Log("跳过不存在的文件: " + prog); continue; }
                string name = "BF3FixTool_" + Path.GetFileNameWithoutExtension(prog);
                RunCmd("netsh.exe", "advfirewall firewall delete rule name=\"" + name + "\"");
                RunCmd("netsh.exe", "advfirewall firewall delete rule name=\"" + name + "_out\"");
                RunCmd("netsh.exe", "advfirewall firewall add rule name=\"" + name +
                    "\" dir=in action=allow program=\"" + prog + "\" enable=yes profile=any");
                RunCmd("netsh.exe", "advfirewall firewall add rule name=\"" + name +
                    "_out\" dir=out action=allow program=\"" + prog + "\" enable=yes profile=any");
                Log("已放行防火墙: " + prog);
            }
        }

        private static void SetLocale(string locale)
        {
            // Same as Control Panel > Region > Administrative >
            // "Language for non-Unicode programs". Needs a restart.
            RunCmd("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"Set-WinSystemLocale -SystemLocale " + locale + "\"");
            Log("系统区域(非 Unicode 程序语言)已设为 " + locale + "，重启电脑后生效。");
        }

        private static void FixRegistryPath(string gamePath)
        {
            if (string.IsNullOrEmpty(gamePath)) { Log("游戏目录为空，跳过注册表修正。"); return; }
            string dir = gamePath.EndsWith("\\") ? gamePath : gamePath + "\\";
            foreach (string keyPath in new string[]
            {
                @"SOFTWARE\WOW6432Node\EA Games\Battlefield 3",
                @"SOFTWARE\EA Games\Battlefield 3"
            })
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(keyPath))
                {
                    k.SetValue("Install Dir", dir);
                    Log("注册表 Install Dir 已设为 " + dir + " (" + keyPath + ")");
                }
            }
        }

        private static void KillEa()
        {
            foreach (string name in new string[] { "EADesktop", "EABackgroundService", "EALaunchHelper", "EAUpdater" })
            {
                foreach (Process p in Process.GetProcessesByName(name))
                {
                    try { p.Kill(); Log("已结束进程: " + name); } catch (Exception ex) { Log("结束 " + name + " 失败: " + ex.Message); }
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // Built-in "Frostbite guardian".
    //
    // On Chinese Windows the game window title "Battlefield 3™" is
    // mangled by the GBK code page, the engine then fails to find its
    // own window and DirectX dies with DXGI_ERROR_INVALID_CALL.
    // The classic community fix stays resident in the tray to deal
    // with this. Our guardian does the equivalent from outside the
    // process (no injection, no game-file changes): it watches for
    // the bf3.exe window the moment it is created and rewrites the
    // title to the exact Unicode string, logging what it saw so we
    // can iterate if a machine behaves differently.
    // ------------------------------------------------------------------
    internal sealed class Guardian : IDisposable
    {
        private delegate void WinEventDelegate(IntPtr hook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint thread, uint time);
        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module,
            WinEventDelegate proc, uint processId, uint threadId, uint flags);
        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetWindowText(IntPtr hwnd, string text);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        private const uint EVENT_OBJECT_CREATE = 0x8000;
        private const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const string ExactTitle = "Battlefield 3\u2122"; // Battlefield 3™

        private WinEventDelegate _callback; // kept alive for the hook
        private IntPtr _hook = IntPtr.Zero;
        private Timer _poll;
        private readonly HashSet<IntPtr> _seen = new HashSet<IntPtr>();
        private readonly Action<string> _log;

        public bool Running { get; private set; }
        public int RenamedCount { get; private set; }

        public Guardian(Action<string> log) { _log = log; }

        public void Start()
        {
            if (Running) return;
            _callback = OnWinEvent;
            try
            {
                _hook = SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_NAMECHANGE,
                    IntPtr.Zero, _callback, 0, 0, WINEVENT_OUTOFCONTEXT);
            }
            catch (Exception ex)
            {
                _log("窗口事件钩子启动失败（仍可用轮询）: " + ex.Message);
                _hook = IntPtr.Zero;
            }
            _poll = new Timer();
            _poll.Interval = 80;
            _poll.Tick += delegate { Scan(); };
            _poll.Start();
            Running = true;
            _log("内置寒霜守护已开启：盯着 bf3.exe 窗口，标题一出现就修正为 Battlefield 3™。");
        }

        public void Stop()
        {
            if (_hook != IntPtr.Zero) { UnhookWinEvent(_hook); _hook = IntPtr.Zero; }
            if (_poll != null) { _poll.Stop(); _poll.Dispose(); _poll = null; }
            Running = false;
            _log("内置寒霜守护已关闭。");
        }

        public void Dispose() { Stop(); }

        private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint thread, uint time)
        {
            if (hwnd != IntPtr.Zero) CheckWindow(hwnd);
        }

        private void Scan()
        {
            bool bf3Alive = Process.GetProcessesByName("bf3").Length > 0;
            if (!bf3Alive && _seen.Count > 0) _seen.Clear();
            if (!bf3Alive) return;
            EnumWindows(delegate(IntPtr hwnd, IntPtr l) { CheckWindow(hwnd); return true; }, IntPtr.Zero);
        }

        private void CheckWindow(IntPtr hwnd)
        {
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return;
                string procName;
                using (Process p = Process.GetProcessById((int)pid)) procName = p.ProcessName;
                if (!string.Equals(procName, "bf3", StringComparison.OrdinalIgnoreCase)) return;

                StringBuilder title = new StringBuilder(512);
                GetWindowText(hwnd, title, title.Capacity);
                string t = title.ToString();
                if (t.Length == 0) return;

                if (!_seen.Contains(hwnd))
                {
                    _seen.Add(hwnd);
                    StringBuilder cls = new StringBuilder(256);
                    GetClassName(hwnd, cls, cls.Capacity);
                    _log("守护看到游戏窗口: 类名=[" + cls.ToString() + "] 标题=[" + t + "]");
                }

                if (t.IndexOf("Battlefield", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    t != ExactTitle)
                {
                    if (SetWindowText(hwnd, ExactTitle))
                    {
                        RenamedCount++;
                        _log("守护已修正窗口标题: [" + t + "] -> [" + ExactTitle + "]");
                    }
                }
            }
            catch { /* process may exit mid-scan */ }
        }
    }
}

namespace BF3FixTool
{
    internal sealed class Config
    {
        public string GamePath = "";
        public string OriginalFixPath = "";
        public bool GuardianOnLaunch = true;
        public bool UseOriginalFix = true;

        private static string FilePath { get { return Path.Combine(Program.AppDataDir, "config.txt"); } }

        public static Config Load()
        {
            Config c = new Config();
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int i = line.IndexOf('=');
                        if (i <= 0) continue;
                        string k = line.Substring(0, i).Trim();
                        string v = line.Substring(i + 1).Trim();
                        if (k == "GamePath") c.GamePath = v;
                        else if (k == "OriginalFixPath") c.OriginalFixPath = v;
                        else if (k == "GuardianOnLaunch") c.GuardianOnLaunch = v == "1";
                        else if (k == "UseOriginalFix") c.UseOriginalFix = v == "1";
                    }
                }
            }
            catch { }
            return c;
        }

        public void Save()
        {
            try
            {
                File.WriteAllLines(FilePath, new string[]
                {
                    "GamePath=" + GamePath,
                    "OriginalFixPath=" + OriginalFixPath,
                    "GuardianOnLaunch=" + (GuardianOnLaunch ? "1" : "0"),
                    "UseOriginalFix=" + (UseOriginalFix ? "1" : "0")
                }, Encoding.UTF8);
            }
            catch { }
        }
    }

    internal static class Detect
    {
        public static string SteamPath()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("SteamPath");
                        if (v != null) return v.ToString().Replace('/', '\\');
                    }
                }
            }
            catch { }
            foreach (string p in new string[]
            {
                @"C:\Program Files (x86)\Steam", @"C:\Program Files\Steam", @"D:\Steam", @"E:\Steam"
            })
                if (File.Exists(Path.Combine(p, "steam.exe"))) return p;
            return "";
        }

        // Parse libraryfolders.vdf for extra Steam libraries.
        public static List<string> SteamLibraries(string steamPath)
        {
            List<string> libs = new List<string>();
            if (string.IsNullOrEmpty(steamPath)) return libs;
            libs.Add(steamPath);
            try
            {
                string vdf = Path.Combine(steamPath, @"steamapps\libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    string text = File.ReadAllText(vdf, Encoding.UTF8);
                    foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string p = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (!libs.Contains(p)) libs.Add(p);
                    }
                }
            }
            catch { }
            return libs;
        }

        public static string GamePath(string steamPath)
        {
            foreach (string lib in SteamLibraries(steamPath))
            {
                try
                {
                    string acf = Path.Combine(lib, @"steamapps\appmanifest_" + Program.AppId + ".acf");
                    if (!File.Exists(acf)) continue;
                    string text = File.ReadAllText(acf, Encoding.UTF8);
                    Match m = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"");
                    string installDir = m.Success ? m.Groups[1].Value : "Battlefield 3";
                    string path = Path.Combine(lib, @"steamapps\common\" + installDir);
                    if (File.Exists(Path.Combine(path, "bf3.exe"))) return path;
                }
                catch { }
            }
            return "";
        }

        public static string EaAppPath()
        {
            foreach (string p in new string[]
            {
                @"C:\Program Files\Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe",
                @"C:\Program Files (x86)\Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe"
            })
                if (File.Exists(p)) return p;
            return "";
        }

        public static string EaAppRecoveryPath()
        {
            string ea = EaAppPath();
            if (string.IsNullOrEmpty(ea)) return "";
            string p = Path.Combine(Path.GetDirectoryName(ea), "AppRecovery.exe");
            return File.Exists(p) ? p : "";
        }

        public static bool Running(string processName)
        {
            try { return Process.GetProcessesByName(processName).Length > 0; }
            catch { return false; }
        }

        public static string SystemCodePage()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Nls\CodePage"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("ACP");
                        if (v != null) return v.ToString();
                    }
                }
            }
            catch { }
            return "?";
        }

        public static string CompatValue(string exePath)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue(exePath);
                        if (v != null) return v.ToString();
                    }
                }
            }
            catch { }
            return "";
        }

        public static bool HasNonAscii(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char ch in s) if (ch > 127) return true;
            return false;
        }

        public static bool VcRuntimePresent(string dll)
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string sysWow = Path.Combine(win, @"SysWOW64");
            // x86 DLL only: a System32 copy is the x64 runtime and does
            // not satisfy the 32-bit game.
            if (File.Exists(Path.Combine(sysWow, dll)))
                return true;

            // VC++ 2005/2008 x86 do NOT put their DLLs in SysWOW64: they are
            // side-by-side assemblies under WinSxS (x86_microsoft.vc80.crt_* /
            // vc90.crt_*). Checking only SysWOW64 always reports them missing.
            string vc = dll.IndexOf("80") >= 0 ? "vc80" : dll.IndexOf("90") >= 0 ? "vc90" : "";
            if (vc.Length > 0)
            {
                try
                {
                    string winsxs = Path.Combine(win, "WinSxS");
                    if (Directory.Exists(winsxs))
                    {
                        foreach (string dir in Directory.GetDirectories(
                            winsxs, "x86_microsoft." + vc + ".crt_*"))
                        {
                            if (File.Exists(Path.Combine(dir, dll))) return true;
                        }
                    }
                }
                catch { }

                // Registry: HKLM\SOFTWARE\WOW6432Node\Microsoft\VisualStudio\
                // 8.0|9.0\VC\VCRedist\x86  Installed = 1
                string vs = vc == "vc80" ? "8.0" : "9.0";
                foreach (string keyPath in new string[]
                {
                    @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\" + vs + @"\VC\VCRedist\x86",
                    @"SOFTWARE\Microsoft\VisualStudio\" + vs + @"\VC\VCRedist\x86"
                })
                {
                    try
                    {
                        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(keyPath))
                        {
                            if (k != null)
                            {
                                object v = k.GetValue("Installed");
                                if (v != null && v.ToString() == "1") return true;
                            }
                        }
                    }
                    catch { }
                }
            }
            return false;
        }

        public static int LicenseFileCount()
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    @"Electronic Arts\EA Services\License");
                if (!Directory.Exists(dir)) return 0;
                return Directory.GetFiles(dir, "*.dlf").Length;
            }
            catch { return -1; }
        }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetUserGetInfo(string server, string user, int level, out IntPtr buf);
        [DllImport("netapi32.dll")]
        private static extern int NetApiBufferFree(IntPtr buf);

        // Windows account display (full) name, e.g. the Chinese name on the
        // Settings account page. Programs normally see Environment.UserName
        // instead, so a Chinese display name alone does not affect BF3.
        public static string AccountDisplayName()
        {
            IntPtr buf = IntPtr.Zero;
            try
            {
                if (NetUserGetInfo(null, Environment.UserName, 10, out buf) != 0 || buf == IntPtr.Zero)
                    return "";
                // USER_INFO_10: name, comment, usr_comment, full_name (4 pointers)
                IntPtr full = Marshal.ReadIntPtr(buf, IntPtr.Size * 3);
                return full == IntPtr.Zero ? "" : Marshal.PtrToStringUni(full);
            }
            catch { return ""; }
            finally { if (buf != IntPtr.Zero) NetApiBufferFree(buf); }
        }

        public static bool EaServiceRunning()
        {
            return Running("EABackgroundService");
        }

        public static string RegistryInstallDir()
        {
            foreach (string keyPath in new string[]
            {
                @"SOFTWARE\WOW6432Node\EA Games\Battlefield 3",
                @"SOFTWARE\EA Games\Battlefield 3"
            })
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(keyPath))
                    {
                        if (k != null)
                        {
                            object v = k.GetValue("Install Dir");
                            if (v != null && v.ToString().Length > 0) return v.ToString();
                        }
                    }
                }
                catch { }
            }
            return "";
        }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr tokenHandle, int tokenInformationClass,
            IntPtr tokenInformation, int tokenInformationLength, out int returnLength);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        // true = elevated (admin), false = normal, null = unknown / not running
        public static bool? ProcessElevated(string processName)
        {
            try
            {
                Process[] ps = Process.GetProcessesByName(processName);
                if (ps.Length == 0) return null;
                IntPtr token;
                if (!OpenProcessToken(ps[0].Handle, 0x0008, out token)) return null; // TOKEN_QUERY
                try
                {
                    IntPtr buf = Marshal.AllocHGlobal(4);
                    try
                    {
                        int len;
                        // TokenElevation = 20
                        if (!GetTokenInformation(token, 20, buf, 4, out len)) return null;
                        return Marshal.ReadInt32(buf) != 0;
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
                finally { CloseHandle(token); }
            }
            catch { return null; }
        }

        public static string FindOriginalFix(string gamePath, string configured)
        {
            List<string> candidates = new List<string>();
            if (!string.IsNullOrEmpty(configured)) candidates.Add(configured);
            candidates.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Frostbite_Fix_BF3.exe"));
            if (!string.IsNullOrEmpty(gamePath))
                candidates.Add(Path.Combine(gamePath, "Frostbite_Fix_BF3.exe"));
            candidates.Add(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Frostbite_Fix_BF3.exe"));
            foreach (string c in candidates)
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            return "";
        }
    }
}

namespace BF3FixTool
{

    // ---------------------------------------------------------- modern UI
    internal static class Theme
    {
        // Tech HUD: deep navy, cyan accent, hairline grid.
        public static readonly Color Bg = Color.FromArgb(10, 15, 26);
        public static readonly Color Surface = Color.FromArgb(16, 24, 39);
        public static readonly Color Surface2 = Color.FromArgb(21, 32, 50);
        public static readonly Color Border = Color.FromArgb(30, 58, 76);
        public static readonly Color Text = Color.FromArgb(230, 241, 248);
        public static readonly Color Muted = Color.FromArgb(138, 163, 184);
        public static readonly Color Accent = Color.FromArgb(34, 211, 238);
        public static readonly Color Accent2 = Color.FromArgb(103, 232, 249);
        public static readonly Color Teal = Color.FromArgb(45, 212, 191);
        public static readonly Color Ok = Color.FromArgb(52, 211, 153);
        public static readonly Color Warn = Color.FromArgb(251, 191, 36);
        public static readonly Color Bad = Color.FromArgb(248, 113, 113);

        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class ModernButton : Button
    {
        private bool _hover;
        public Color Fill = Color.FromArgb(21, 32, 50);
        public Color HoverFill = Color.FromArgb(28, 44, 66);
        public Color Edge = Color.FromArgb(30, 74, 96);

        public ModernButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.FromArgb(10, 15, 26);
            ForeColor = Theme.Accent2;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // paint corners with parent-matching colour first (black-corner fix)
            using (SolidBrush bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.Rounded(r, 10))
            {
                Color top = _hover ? HoverFill : Fill;
                Color bottom = Color.FromArgb(
                    Math.Max(0, top.R - 8), Math.Max(0, top.G - 10), Math.Max(0, top.B - 12));
                using (LinearGradientBrush b = new LinearGradientBrush(r, top, bottom,
                    LinearGradientMode.Vertical))
                    g.FillPath(b, path);
                using (Pen pen = new Pen(Edge, 1.1f))
                    g.DrawPath(pen, path);
            }
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak |
                (TextAlign == ContentAlignment.MiddleLeft
                    ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter);
            Rectangle tr = new Rectangle(16, 0, Width - 28, Height);
            TextRenderer.DrawText(g, Text, Font, tr, ForeColor, flags);
        }
    }

    internal sealed class CardPanel : Panel
    {
        public Color Fill = Theme.Surface;
        public Color Edge = Theme.Border;
        public int Radius = 12;

        public CardPanel()
        {
            BackColor = Color.FromArgb(10, 15, 26);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
            // soft shadow
            Rectangle shadow = new Rectangle(2, 5, Width - 5, Height - 6);
            using (GraphicsPath sp = Theme.Rounded(shadow, Radius))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(5, 8, 15)))
                g.FillPath(sb, sp);
            // liquid glass body
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 4);
            using (GraphicsPath path = Theme.Rounded(r, Radius))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(r,
                    Color.FromArgb(20, 30, 48), Color.FromArgb(15, 23, 38),
                    LinearGradientMode.Vertical))
                    g.FillPath(b, path);
                using (Pen pen = new Pen(Color.FromArgb(30, 58, 76), 1.2f))
                    g.DrawPath(pen, path);
            }
            // specular top highlight
            Rectangle hi = new Rectangle(14, 3, Width - 28, Height / 2);
            using (GraphicsPath hp = Theme.Rounded(hi, Radius))
            using (LinearGradientBrush hb = new LinearGradientBrush(hi,
                Color.FromArgb(26, 103, 232, 249), Color.FromArgb(0, 103, 232, 249),
                LinearGradientMode.Vertical))
                g.FillPath(hb, hp);
            base.OnPaint(e);
        }
    }

    internal sealed class HeaderPanel : Panel
    {
        public HeaderPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (LinearGradientBrush b = new LinearGradientBrush(ClientRectangle,
                Color.FromArgb(13, 20, 34), Color.FromArgb(10, 15, 26),
                LinearGradientMode.Vertical))
                g.FillRectangle(b, ClientRectangle);
            base.OnPaint(e);
        }
    }

    internal sealed partial class MainForm : Form
    {
        private readonly Config _cfg;
        private readonly Guardian _guardian;
        private string _steamPath = "";
        private string _gamePath = "";
        private string _originalFixPath = "";

        private ListView _diag;
        private TextBox _logBox;
        private Label _statusLabel;
        private Button _guardianBtn;
        private CheckBox _chkGuardian;
        private CheckBox _chkOriginal;
        private Timer _refreshTimer;

        public MainForm()
        {
            _cfg = Config.Load();
            _guardian = new Guardian(Log);
            BuildUi();
            RefreshAll();
            Log("战地3 Steam 版启动修复工具 v" + Program.Version + " 已就绪。");
            if (string.IsNullOrEmpty(_gamePath))
                Log("没自动找到游戏目录：点「手动定位游戏目录」选到含 bf3.exe 的文件夹。");
            else
                Log("游戏目录: " + _gamePath);
            if (_cfg.GuardianOnLaunch) _guardian.Start();
            UpdateGuardianButton();

            _refreshTimer = new Timer();
            _refreshTimer.Interval = 4000;
            _refreshTimer.Tick += delegate { RefreshDiagnosis(); };
            _refreshTimer.Start();

            if (Program.AutoLaunch)
            {
                Shown += delegate
                {
                    LaunchFlow();
                    WindowState = FormWindowState.Minimized;
                };
            }
        }

        // iOS 26 Liquid Glass backdrop: soft colour mesh the glass
        // cards and pills refract over.
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (LinearGradientBrush b = new LinearGradientBrush(ClientRectangle,
                Color.FromArgb(13, 20, 34), Color.FromArgb(8, 12, 22),
                LinearGradientMode.ForwardDiagonal))
                g.FillRectangle(b, ClientRectangle);

            // faint HUD grid
            using (Pen grid = new Pen(Color.FromArgb(16, 56, 84, 110), 1f))
            {
                for (int x = 0; x < Width; x += 44) g.DrawLine(grid, x, 0, x, Height);
                for (int y = 0; y < Height; y += 44) g.DrawLine(grid, 0, y, Width, y);
            }
            Blob(g, -220, -260, 680, 560, Color.FromArgb(46, 14, 116, 144));
            Blob(g, Width - 380, Height - 460, 640, 540, Color.FromArgb(34, 30, 64, 175));
        }

        private static void Blob(Graphics g, int x, int y, int w, int h, Color c)
        {
            for (int i = 14; i >= 1; i--)
            {
                int inset = (14 - i) * 11;
                Color cc = Color.FromArgb(c.A / (15 - i) + 4, c.R, c.G, c.B);
                using (SolidBrush b = new SolidBrush(cc))
                    g.FillEllipse(b, x + inset, y + inset, w - inset * 2, h - inset * 2);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _cfg.GuardianOnLaunch = _chkGuardian.Checked;
            _cfg.UseOriginalFix = _chkOriginal.Checked;
            _cfg.Save();
            _guardian.Dispose();
            base.OnFormClosing(e);
        }

        // ---------------------------------------------------------- UI
        private void BuildUi()
        {
            Text = "战地3 启动修复工具（Steam 版）";
            Size = new Size(1240, 820);
            MinimumSize = new Size(1060, 680);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            BackColor = Color.FromArgb(242, 246, 251);
            ForeColor = Theme.Text;
            DoubleBuffered = true;
            ResizeRedraw = true;

            HeaderPanel top = new HeaderPanel();
            top.Dock = DockStyle.Top;
            top.Height = 126;

            Label title = new Label();
            title.Text = "战地3 启动修复工具";
            title.Font = new Font("Microsoft YaHei UI", 22f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.BackColor = Color.FromArgb(13, 20, 34);
            title.Location = new Point(22, 12);
            title.AutoSize = true;
            top.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "Steam 版专用 · 先看左侧检测，再点对应症状的修复 · 所有删除都有备份 · 不改游戏文件";
            sub.Location = new Point(24, 54);
            sub.AutoSize = true;
            sub.BackColor = Color.FromArgb(13, 20, 34);
            sub.ForeColor = Theme.Muted;
            top.Controls.Add(sub);

            Label chip = new Label();
            chip.Text = "v" + Program.Version + "  //  STEAM EDITION";
            chip.Font = new Font("Microsoft YaHei UI", 9f);
            chip.ForeColor = Theme.Muted;
            chip.BackColor = Color.FromArgb(13, 20, 34);
            chip.Location = new Point(392, 24);
            chip.AutoSize = true;
            top.Controls.Add(chip);

            Button launch = MakeButton("▶  一键启动战地3", 22, 82, 196, 36);
            ((ModernButton)launch).Fill = Color.FromArgb(34, 211, 238);
            ((ModernButton)launch).HoverFill = Color.FromArgb(103, 232, 249);
            ((ModernButton)launch).Edge = Color.FromArgb(34, 211, 238);
            launch.ForeColor = Color.FromArgb(6, 24, 32);
            launch.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            launch.Click += delegate { LaunchFlow(); };
            top.Controls.Add(launch);

            _guardianBtn = MakeButton("寒霜守护：关", 230, 82, 176, 36);
            _guardianBtn.Click += delegate { ToggleGuardian(); };
            top.Controls.Add(_guardianBtn);

            Button refresh = MakeButton("重新检测", 418, 82, 112, 36);
            refresh.Click += delegate { RefreshAll(); Log("已重新检测。"); };
            top.Controls.Add(refresh);

            Button report = MakeButton("复制诊断报告", 542, 82, 144, 36);
            report.Click += delegate { CopyReport(); };
            top.Controls.Add(report);

            Button shortcut = MakeButton("创建桌面一键启动快捷方式", 698, 82, 214, 36);
            shortcut.Click += delegate { CreateDesktopShortcut(); };
            top.Controls.Add(shortcut);

            _chkGuardian = new CheckBox();
            _chkGuardian.Text = "启动工具时自动开守护";
            _chkGuardian.Checked = _cfg.GuardianOnLaunch;
            _chkGuardian.Location = new Point(932, 90);
            _chkGuardian.AutoSize = true;
            _chkGuardian.BackColor = Color.FromArgb(10, 15, 26);
            _chkGuardian.ForeColor = Theme.Muted;
            top.Controls.Add(_chkGuardian);

            _chkOriginal = new CheckBox();
            _chkOriginal.Text = "一键启动时同时挂原版寒霜修复器";
            _chkOriginal.Checked = _cfg.UseOriginalFix;
            _chkOriginal.Location = new Point(932, 62);
            _chkOriginal.AutoSize = true;
            _chkOriginal.BackColor = Color.FromArgb(10, 15, 26);
            _chkOriginal.ForeColor = Theme.Muted;
            top.Controls.Add(_chkOriginal);

            _statusLabel = new Label();
            _statusLabel.Text = "";
            _statusLabel.Location = new Point(1010, 40);
            _statusLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _statusLabel.BackColor = Color.FromArgb(10, 15, 26);
            _statusLabel.AutoSize = true;
            _statusLabel.ForeColor = Theme.Ok;
            top.Controls.Add(_statusLabel);

            // Left: diagnosis
            Panel left = new Panel();
            left.Dock = DockStyle.Left;
            left.Width = 404;
            left.Padding = new Padding(16, 14, 8, 14);
            left.BackColor = Color.FromArgb(10, 15, 26);

            Label diagTitle = new Label();
            diagTitle.Text = "系统诊断  ·  DIAGNOSTICS";
            diagTitle.Font = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold);
            diagTitle.ForeColor = Theme.Text;
            diagTitle.Location = new Point(16, 14);
            diagTitle.AutoSize = true;
            left.Controls.Add(diagTitle);

            _diag = new ListView();
            _diag.Location = new Point(16, 48);
            _diag.Size = new Size(372, 400);
            _diag.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _diag.View = View.Details;
            _diag.FullRowSelect = true;
            _diag.GridLines = false;
            _diag.BorderStyle = BorderStyle.None;
            _diag.HeaderStyle = ColumnHeaderStyle.None;
            _diag.BackColor = Color.FromArgb(13, 20, 34);
            _diag.ForeColor = Theme.Text;
            _diag.Font = new Font("Microsoft YaHei UI", 9f);
            _diag.Columns.Add("项目", 148);
            _diag.Columns.Add("状态", 246);
            _diag.OwnerDraw = true;
            _diag.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e) { };
            _diag.DrawItem += delegate(object sender, DrawListViewItemEventArgs e)
            {
                e.DrawDefault = false;
            };
            _diag.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e)
            {
                Graphics g = e.Graphics;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(13, 20, 34))) g.FillRectangle(b, e.Bounds);
                using (SolidBrush line = new SolidBrush(Theme.Border))
                    g.FillRectangle(line, e.Bounds.X + 24, e.Bounds.Bottom - 1, e.Bounds.Width - 24, 1);
                if (e.ColumnIndex == 0)
                {
                    using (SolidBrush dot = new SolidBrush(e.Item.ForeColor))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.FillEllipse(dot, e.Bounds.X + 8, e.Bounds.Y + e.Bounds.Height / 2 - 4, 8, 8);
                    }
                    TextRenderer.DrawText(g, e.SubItem.Text,
                        new Font("Microsoft YaHei UI", 9f),
                        new Rectangle(e.Bounds.X + 24, e.Bounds.Y, e.Bounds.Width - 26, e.Bounds.Height),
                        Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
                else
                {
                    TextRenderer.DrawText(g, e.SubItem.Text, _diag.Font,
                        new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                        e.Item.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            };
            left.Controls.Add(_diag);

            // Right: fix buttons (scrollable)
            Panel right = new Panel();
            right.Dock = DockStyle.Fill;
            right.Padding = new Padding(10, 14, 16, 14);
            right.BackColor = Color.FromArgb(10, 15, 26);

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.BackColor = Color.FromArgb(10, 15, 26);
            flow.Dock = DockStyle.Fill;
            flow.FlowDirection = FlowDirection.TopDown;
            flow.WrapContents = false;
            flow.AutoScroll = true;
            right.Controls.Add(flow);

            AddSection(flow, "症状 1：Battlelog 网页点了启动没反应");
            AddFix(flow, "清残留进程 + 无痕窗口重开 Battlelog",
                "结束卡死的 BF3WebHelper，用 Edge 无痕模式打开 Battlelog（绕开浏览器扩展拦截）。",
                FixBattlelogNoResponse);
            AddFix(flow, "只清残留进程（bf3 / BF3WebHelper）",
                "上次没退干净时，新的启动会被旧进程挡住。",
                delegate { KillGameProcesses(); RefreshDiagnosis(); });

            AddSection(flow, "症状 2：DirectX 报错 / 启动就闪退（中文系统通病）");
            AddFix(flow, "开启内置寒霜守护（替代手动挂修复器）",
                "盯住游戏窗口并修正标题，不注入、不改文件。开着它再点一键启动。",
                delegate { if (!_guardian.Running) _guardian.Start(); UpdateGuardianButton(); RefreshDiagnosis(); });
            AddFix(flow, "启动原版寒霜修复器（管理员）",
                "把 Frostbite_Fix_BF3.exe 放在本工具同一文件夹，或点下面定位。工具替你按顺序挂好。",
                LaunchOriginalFix);
            AddFix(flow, "定位原版寒霜修复器…",
                "手动选一次 Frostbite_Fix_BF3.exe 的位置，之后一键启动会自动挂它。",
                LocateOriginalFix);
            AddFix(flow, "终极方案：系统区域改英文（需重启，可恢复）",
                "改「非 Unicode 程序语言」为 English (US)，DX 报错根治；个别老中文软件可能乱码，可一键恢复。",
                LocaleToEnglish);

            AddSection(flow, "症状 3：EA 提示没权限 / 要激活 / 许可证错误");
            AddFix(flow, "★ 弹出激活窗口/要输产品序列号：一键处理",
                "别输序列号和密码。按顺序：关游戏→清许可证→清 EA 缓存→修注册表路径→重开 EA 登录→从 Steam 启动。",
                FixActivationPopup);
            AddFix(flow, "清 EA 许可证缓存（自动备份）",
                "结束 EA 进程，备份并清除 .dlf 许可证，下次启动自动重新验证。需要管理员确认一次。",
                FixLicense);
            AddFix(flow, "名字/路径中文检测",
                "逐项查设备名、用户名、用户文件夹、账户显示名、游戏/Steam 路径和代码页，标明哪种中文名真影响、哪种不影响。激活一键处理也会先跑它。",
                ShowNameCheck);
            AddFix(flow, "打开改电脑名设置（电脑名含中文时）",
                "设置→系统→关于→重命名这台电脑，改成纯英文+数字（如 WANG-PC），重启后再点一键处理。",
                delegate { OpenUrl("ms-settings:about"); Log("把设备名称改成纯英文+数字，重启后回来点「激活弹窗一键处理」。"); });
            AddFix(flow, "新建英文管理员账户（用户名含中文时）",
                "改账户显示名没用，用户文件夹还是中文。新建英文名本地管理员账户，登录它再玩是最干净的验证。",
                delegate {
                    OpenUrl("ms-settings:otherusers");
                    MessageBox.Show("设置→账户→其他用户→添加账户→我没有此人的登录信息→添加没有 Microsoft 账户的用户，\n" +
                        "用户名用纯英文（如 Wang），建好后把它改成管理员，注销当前账户、登录新账户，\n" +
                        "在新账户里登录 Steam 和 EA，再运行本工具一键启动。旧账户不要删。",
                        "新建英文账户", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            AddFix(flow, "检查 Steam 绑定的 EA 账号",
                "打开 EA 登录页，选「使用 Steam 登录」看绑定的是哪个 EA 账号，EA App 必须登同一个。不要解绑。",
                delegate { OpenUrl("https://www.ea.com/login"); Log("在网页选 Sign in with Steam，确认绑定的 EA 账号后，用该账号登录 EA App。"); });

            AddSection(flow, "症状 4：EA App 打不开 / 一直转圈 / 掉线");
            AddFix(flow, "重启 EA App 并清缓存",
                "结束 EA 全部进程，优先调用官方 App Recovery 清缓存，再重新打开 EA App。",
                FixEaApp);

            AddSection(flow, "症状 5：卡在 Joining server / 加入服务器没下文");
            AddFix(flow, "Win7 兼容模式开关（bf3.exe + BF3WebHelper.exe）",
                "Steam 版某次更新后很多人靠这个进游戏。点一次开，再点一次关。",
                ToggleCompat);
            AddFix(flow, "关掉覆盖层冲突（Afterburner / RTSS / Discord）",
                "检测并结束这些注入类软件；EA 和 Steam 的游戏内覆盖请在各自设置里关（日志有路径）。",
                FixOverlays);

            AddSection(flow, "症状 6：进服务器被 PunkBuster 踢");
            AddFix(flow, "修复 PB 服务 + 防火墙放行",
                "启动 PnkBstrA/B 服务，给 bf3 和 PB 程序加防火墙放行规则。需要管理员确认一次。",
                FixPunkBuster);
            AddFix(flow, "打开 PBSetup 官方更新页",
                "下载 pbsetup，Add Game 选 Battlefield 3 指到游戏目录，Check for Updates。",
                delegate { OpenUrl("http://www.evenbalance.com/index.php?page=pbsetup.php"); });

            AddSection(flow, "症状 7：文件损坏 / 版本不对 / 设置损坏黑屏");
            AddFix(flow, "Steam 验证游戏文件完整性",
                "调用 Steam 官方验证，缺什么补什么。",
                delegate { OpenUrl("steam://validate/" + Program.AppId); Log("已调用 Steam 验证，等它跑完再启动。"); });
            AddFix(flow, "备份并重置游戏设置（Documents\\Battlefield 3）",
                "设置文件损坏会黑屏/闪退。先整夹备份再移走，游戏会生成新的。",
                ResetSettings);
            AddFix(flow, "检查 VC++ 运行库（2005 / 2008 / 2010 x86）",
                "缺 msvcr100.dll 之类就是它。缺了会打开微软官方下载页。",
                CheckVcRuntime);

            AddSection(flow, "其他");
            AddFix(flow, "手动定位游戏目录…",
                "自动检测不到时，选到含 bf3.exe 的文件夹。",
                LocateGame);
            AddFix(flow, "打开游戏目录",
                "在资源管理器里打开战地3安装文件夹。",
                delegate { if (!string.IsNullOrEmpty(_gamePath)) Process.Start("explorer.exe", "\"" + _gamePath + "\""); });
            AddFix(flow, "还原所有修改",
                "关守护、取消 Win7 兼容、恢复许可证备份。防火墙规则/PB 服务/设置备份不在还原范围；系统区域恢复中文点症状 2 按钮。",
                RestoreAll);

            // Bottom: log
            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 176;
            bottom.Padding = new Padding(16, 8, 16, 12);
            bottom.BackColor = Color.FromArgb(10, 15, 26);

            Label logTitle = new Label();
            logTitle.Text = "终端日志  ·  TERMINAL";
            logTitle.Font = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold);
            logTitle.ForeColor = Theme.Text;
            logTitle.AutoSize = true;
            logTitle.Location = new Point(16, 8);
            bottom.Controls.Add(logTitle);

            _logBox = new TextBox();
            _logBox.Multiline = true;
            _logBox.ReadOnly = true;
            _logBox.ScrollBars = ScrollBars.Vertical;
            _logBox.Location = new Point(16, 38);
            _logBox.Size = new Size(1192, 124);
            _logBox.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _logBox.BorderStyle = BorderStyle.None;
            _logBox.BackColor = Color.FromArgb(6, 10, 18);
            _logBox.ForeColor = Color.FromArgb(103, 232, 249);
            _logBox.Font = new Font("Consolas", 9f);
            bottom.Controls.Add(_logBox);

            // Dock order: fill first, then edges (top/bottom full width).
            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(bottom);
            Controls.Add(top);
        }

        private Button MakeButton(string text, int x, int y, int w, int h)
        {
            ModernButton b = new ModernButton();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            return b;
        }

        private void AddSection(FlowLayoutPanel flow, string text)
        {
            Panel head = new Panel();
            head.Size = new Size(788, 34);
            head.Margin = new Padding(2, 18, 2, 6);
            head.BackColor = Color.FromArgb(18, 28, 46);

            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold);
            l.ForeColor = Theme.Text;
            l.Location = new Point(6, 6);
            l.AutoSize = true;
            head.Controls.Add(l);
            flow.Controls.Add(head);
        }

        private void AddFix(FlowLayoutPanel flow, string title, string desc, Action action)
        {
            CardPanel p = new CardPanel();
            p.Size = new Size(788, 64);
            p.Margin = new Padding(2, 4, 2, 4);

            Button b = MakeButton(title, 12, 11, 330, 42);
            b.BackColor = Color.FromArgb(18, 28, 46);
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.Click += delegate
            {
                try { action(); }
                catch (Exception ex) { Log("执行失败: " + ex.Message); }
                RefreshDiagnosis();
            };
            p.Controls.Add(b);

            Label d = new Label();
            d.Text = desc;
            d.Location = new Point(358, 10);
            d.Size = new Size(416, 46);
            d.BackColor = Color.FromArgb(18, 28, 46);
            d.ForeColor = Theme.Muted;
            d.Font = new Font("Microsoft YaHei UI", 9f);
            p.Controls.Add(d);
            flow.Controls.Add(p);
        }

        private void Log(string msg)
        {
            if (_logBox == null) return;
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), msg); return; }
            _logBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + msg + "\r\n");
            try
            {
                File.AppendAllText(Path.Combine(Program.AppDataDir, "tool.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        private void UpdateGuardianButton()
        {
            _guardianBtn.Text = _guardian.Running ? "寒霜守护：开 ●" : "寒霜守护：关";
            ModernButton gb = _guardianBtn as ModernButton;
            if (gb != null)
            {
                gb.Fill = _guardian.Running ? Color.FromArgb(16, 60, 44) : Color.FromArgb(21, 32, 50);
                gb.HoverFill = _guardian.Running ? Color.FromArgb(20, 76, 56) : Color.FromArgb(28, 44, 66);
                gb.Edge = Color.FromArgb(30, 74, 96);
                gb.ForeColor = _guardian.Running ? Theme.Ok : Theme.Accent2;
                gb.Invalidate();
            }
        }

        private void ToggleGuardian()
        {
            if (_guardian.Running) _guardian.Stop(); else _guardian.Start();
            UpdateGuardianButton();
            RefreshDiagnosis();
        }
    }
}

namespace BF3FixTool
{
    internal sealed partial class MainForm
    {
        // ------------------------------------------------------ detect
        private void RefreshAll()
        {
            _steamPath = Detect.SteamPath();
            _gamePath = Detect.GamePath(_steamPath);
            if (string.IsNullOrEmpty(_gamePath) && !string.IsNullOrEmpty(_cfg.GamePath) &&
                File.Exists(Path.Combine(_cfg.GamePath, "bf3.exe")))
                _gamePath = _cfg.GamePath;
            _originalFixPath = Detect.FindOriginalFix(_gamePath, _cfg.OriginalFixPath);
            RefreshDiagnosis();
        }

        private void AddDiag(string item, string state, Color color)
        {
            ListViewItem li = new ListViewItem(item);
            li.SubItems.Add(state);
            li.ForeColor = color;
            _diag.Items.Add(li);
        }

        private void RefreshDiagnosis()
        {
            if (_diag == null) return;
            Color ok = Theme.Ok;
            Color warn = Theme.Warn;
            Color bad = Theme.Bad;
            Color info = Theme.Muted;

            _diag.BeginUpdate();
            _diag.Items.Clear();

            AddDiag("Steam", string.IsNullOrEmpty(_steamPath) ? "未找到" :
                (Detect.Running("steam") ? "运行中" : "已安装，未运行"),
                string.IsNullOrEmpty(_steamPath) ? bad : ok);
            AddDiag("战地3 目录", string.IsNullOrEmpty(_gamePath) ? "未找到（手动定位）" : _gamePath,
                string.IsNullOrEmpty(_gamePath) ? bad : ok);
            if (!string.IsNullOrEmpty(_gamePath) && Detect.HasNonAscii(_gamePath))
                AddDiag("游戏路径", "含中文，可能引发老游戏问题", warn);

            string ea = Detect.EaAppPath();
            AddDiag("EA App", string.IsNullOrEmpty(ea) ? "未找到" :
                (Detect.Running("EADesktop") ? "运行中" : "已安装，未运行"),
                string.IsNullOrEmpty(ea) ? bad : ok);

            string acp = Detect.SystemCodePage();
            AddDiag("系统代码页", acp + (acp == "936" ? "（中文，DX 报错高发）" :
                acp == "65001" ? "（UTF-8）" : acp == "1252" ? "（英文）" : ""),
                acp == "936" ? warn : ok);

            AddDiag("内置寒霜守护", _guardian.Running ? "开" : "关",
                _guardian.Running ? ok : warn);
            AddDiag("原版寒霜修复器",
                string.IsNullOrEmpty(_originalFixPath) ? "未找到（放本工具同目录）" :
                (Detect.Running("Frostbite_Fix_BF3") ? "运行中" : "已找到，未运行"),
                string.IsNullOrEmpty(_originalFixPath) ? warn : ok);

            AddDiag("bf3.exe", Detect.Running("bf3") ? "运行中" : "未运行", info);
            AddDiag("BF3WebHelper", Detect.Running("BF3WebHelper") ? "运行中（卡死时会挡启动）" : "未运行", info);

            if (!string.IsNullOrEmpty(_gamePath))
            {
                string compat = Detect.CompatValue(Path.Combine(_gamePath, "bf3.exe"));
                AddDiag("Win7 兼容模式", string.IsNullOrEmpty(compat) ? "关" : compat, info);
                AddDiag("PB 文件夹", Directory.Exists(Path.Combine(_gamePath, "pb")) ? "存在" : "缺失（多人会被踢）",
                    Directory.Exists(Path.Combine(_gamePath, "pb")) ? ok : warn);
            }

            AddDiag("EA 许可证缓存", Detect.LicenseFileCount() + " 个 .dlf", info);
            AddDiag("VC++ 2010 x86", Detect.VcRuntimePresent("msvcr100.dll") ? "已安装" : "缺失",
                Detect.VcRuntimePresent("msvcr100.dll") ? ok : bad);
            AddDiag("VC++ 2008 x86", Detect.VcRuntimePresent("msvcr90.dll") ? "已安装" : "缺失",
                Detect.VcRuntimePresent("msvcr90.dll") ? ok : warn);
            AddDiag("VC++ 2005 x86", Detect.VcRuntimePresent("msvcr80.dll") ? "已安装" : "缺失",
                Detect.VcRuntimePresent("msvcr80.dll") ? ok : warn);

            List<string> overlays = new List<string>();
            if (Detect.Running("MSIAfterburner")) overlays.Add("Afterburner");
            if (Detect.Running("RTSS")) overlays.Add("RTSS");
            if (Detect.Running("Discord")) overlays.Add("Discord");
            AddDiag("覆盖层软件", overlays.Count == 0 ? "无" : string.Join(" / ", overlays.ToArray()),
                overlays.Count == 0 ? ok : warn);

            // Name/path check summary (details in symptom 3 button).
            List<NameItem> names = BuildNameCheck();
            foreach (NameItem n in names)
            {
                if (n.Item == "系统代码页") continue; // already shown above
                Color c = n.Level >= 3 ? bad : n.Level == 2 ? warn : n.Level == 1 ? info : ok;
                string tag = n.Level >= 3 ? "含中文，需处理" : n.Level == 2 ? "含中文，可能影响" :
                             n.Level == 1 ? "中文显示名，不影响" : "正常";
                AddDiag("名字·" + n.Item, n.Value + "（" + tag + "）", c);
            }
            AddDiag("名字检测结论", NameCheckSummary(names),
                NameCheckWorst(names) >= 3 ? bad : NameCheckWorst(names) == 2 ? warn : ok);

            AddDiag("EA 后台服务", Detect.EaServiceRunning() ? "运行中" : "未运行（激活会失败）",
                Detect.EaServiceRunning() ? ok : warn);

            string regDir = Detect.RegistryInstallDir();
            if (string.IsNullOrEmpty(regDir))
                AddDiag("注册表安装路径", "缺失（激活弹窗常见原因）", warn);
            else if (!string.IsNullOrEmpty(_gamePath) &&
                     !regDir.TrimEnd(new char[] { '\\' }).Equals(_gamePath.TrimEnd(new char[] { '\\' }), StringComparison.OrdinalIgnoreCase))
                AddDiag("注册表安装路径", regDir + "（与实际目录不一致）", warn);
            else
                AddDiag("注册表安装路径", regDir, ok);

            bool? steamElev = Detect.ProcessElevated("steam");
            bool? eaElev = Detect.ProcessElevated("EADesktop");
            string elevText =
                "Steam " + (steamElev == null ? "未运行" : steamElev.Value ? "管理员" : "普通") +
                " / EA " + (eaElev == null ? "未运行" : eaElev.Value ? "管理员" : "普通");
            AddDiag("进程权限层级", elevText +
                ((steamElev == true || eaElev == true) ? "（建议都用普通权限）" : ""),
                (steamElev == true || eaElev == true) ? warn : info);

            AddDiag("本工具权限", Program.IsAdmin() ? "管理员" : "普通（需要时单独提权）", info);
            _diag.EndUpdate();

            _statusLabel.Text = Detect.Running("bf3") ? "游戏运行中" : "";
        }

        // ------------------------------------------------------ helpers
        private void OpenUrl(string url)
        {
            try { Process.Start(url); }
            catch (Exception ex) { Log("打开失败 " + url + " : " + ex.Message); }
        }

        private void KillProcesses(params string[] names)
        {
            foreach (string name in names)
            {
                foreach (Process p in Process.GetProcessesByName(name))
                {
                    try { p.Kill(); Log("已结束进程: " + name); }
                    catch (Exception ex) { Log("结束 " + name + " 失败（可能需要管理员）: " + ex.Message); }
                }
            }
        }

        private void KillGameProcesses()
        {
            if (Detect.Running("bf3"))
            {
                DialogResult r = MessageBox.Show("bf3.exe 正在运行，确定强制结束？未保存的进度会丢。",
                    "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) return;
            }
            KillProcesses("bf3", "BF3WebHelper");
            Log("残留进程已清理。");
        }

        // Run one admin action in an elevated copy of this exe.
        private bool RunElevated(string id)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(
                    Application.ExecutablePath,
                    "--fix " + id + " \"" + _gamePath + "\"");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(120000);
                    try
                    {
                        if (File.Exists(ElevatedFix.LogFile))
                            foreach (string line in File.ReadAllLines(ElevatedFix.LogFile, Encoding.UTF8))
                                if (!string.IsNullOrEmpty(line.Trim())) Log("[管理员] " + line);
                    }
                    catch { }
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                Log("提权被取消或失败: " + ex.Message);
                return false;
            }
        }

        private bool Confirm(string text)
        {
            return MessageBox.Show(text, "确认", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) == DialogResult.Yes;
        }

        // ------------------------------------------------------ actions
        private void CreateDesktopShortcut()
        {
            try
            {
                string exe = Application.ExecutablePath;
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnk = Path.Combine(desktop, "战地3一键启动.lnk");
                string ps =
                    "$s=(New-Object -ComObject WScript.Shell).CreateShortcut('" + lnk.Replace("'", "''") + "');" +
                    "$s.TargetPath='" + exe.Replace("'", "''") + "';" +
                    "$s.Arguments='--launch';" +
                    "$s.WorkingDirectory='" + Path.GetDirectoryName(exe).Replace("'", "''") + "';" +
                    "$s.IconLocation='" + exe.Replace("'", "''") + ",0';" +
                    "$s.Description='挂寒霜守护并通过 Steam 启动战地3';" +
                    "$s.Save()";
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"" + ps.Replace("\"", "\\\"") + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process proc = Process.Start(psi);
                proc.WaitForExit(15000);
                if (File.Exists(lnk))
                {
                    Log("桌面快捷方式已创建：战地3一键启动。以后双击它即可，工具会自动最小化挂守护。");
                    MessageBox.Show("桌面上已生成「战地3一键启动」快捷方式。\n以后玩游戏双击它就行，工具会自动挂守护、启动游戏并最小化。",
                        "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else Log("快捷方式创建失败，请把日志截图发回。");
            }
            catch (Exception ex) { Log("创建快捷方式失败: " + ex.Message); }
        }

        private void LaunchFlow()
        {
            RefreshAll();
            if (Detect.Running("bf3")) { Log("游戏已经在运行了。"); return; }
            KillProcesses("BF3WebHelper");
            if (!_guardian.Running) _guardian.Start();
            UpdateGuardianButton();
            if (_chkOriginal.Checked && !string.IsNullOrEmpty(_originalFixPath) &&
                !Detect.Running("Frostbite_Fix_BF3"))
                LaunchOriginalFix();
            Log("正在通过 Steam 启动战地3，EA App 和 Battlelog 网页会依次打开…");
            Log("在 Battlelog 里点「战役」或加入服务器；浏览器若问是否允许打开应用/访问本地网络，选允许。");
            Log("若点了没反应：回来点症状 1 的无痕窗口修复。");
            OpenUrl("steam://run/" + Program.AppId);
        }

        private void LaunchOriginalFix()
        {
            if (string.IsNullOrEmpty(_originalFixPath))
            {
                Log("没找到原版寒霜修复器：把 Frostbite_Fix_BF3.exe 放到本工具同一文件夹，或点「定位原版寒霜修复器」。");
                return;
            }
            if (Detect.Running("Frostbite_Fix_BF3")) { Log("原版寒霜修复器已在后台运行。"); return; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(_originalFixPath);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WorkingDirectory = Path.GetDirectoryName(_originalFixPath);
                Process.Start(psi);
                Log("原版寒霜修复器已以管理员身份挂到后台（托盘图标）。");
            }
            catch (Exception ex) { Log("启动原版修复器失败: " + ex.Message); }
        }

        private void LocateOriginalFix()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "寒霜修复器|Frostbite_Fix_BF3.exe|所有 exe|*.exe";
                dlg.Title = "选择 Frostbite_Fix_BF3.exe";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    _cfg.OriginalFixPath = dlg.FileName;
                    _cfg.Save();
                    RefreshAll();
                    Log("原版修复器位置已保存: " + dlg.FileName);
                }
            }
        }

        private void LocateGame()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择战地3安装目录（含 bf3.exe 的文件夹）";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    if (File.Exists(Path.Combine(dlg.SelectedPath, "bf3.exe")))
                    {
                        _cfg.GamePath = dlg.SelectedPath;
                        _cfg.Save();
                        RefreshAll();
                        Log("游戏目录已保存: " + dlg.SelectedPath);
                    }
                    else Log("这个文件夹里没有 bf3.exe，再选一次。");
                }
            }
        }

        private void FixBattlelogNoResponse()
        {
            KillProcesses("BF3WebHelper");
            if (!_guardian.Running) _guardian.Start();
            UpdateGuardianButton();
            string url = "https://battlelog.battlefield.com/bf3/";
            string edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
            string chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
            try
            {
                if (File.Exists(edge))
                {
                    Process.Start(edge, "--inprivate " + url);
                    Log("已用 Edge 无痕窗口打开 Battlelog。登录同一 EA 账号后点战役/加入服务器。");
                }
                else if (File.Exists(chrome))
                {
                    Process.Start(chrome, "--incognito " + url);
                    Log("已用 Chrome 无痕窗口打开 Battlelog。登录同一 EA 账号后点战役/加入服务器。");
                }
                else OpenUrl(url);
            }
            catch (Exception ex) { Log("打开浏览器失败: " + ex.Message); OpenUrl(url); }
            Log("提醒：Steam 和 EA App 要保持后台登录；浏览器弹窗问允许打开应用/本地网络时选允许。");
        }

        private void LocaleToEnglish()
        {
            string acp = Detect.SystemCodePage();
            if (acp == "1252" || acp == "65001")
            {
                if (Confirm("当前代码页已是 " + acp + "，DX 报错多半不是区域问题。要恢复成中文 (zh-CN) 吗？需重启。"))
                    if (RunElevated("locale-zh")) Log("已恢复中文区域，重启后生效。");
                return;
            }
            if (!Confirm("把「非 Unicode 程序语言」改成 English (US) 并重启，可根治中文系统 DX 报错。\n" +
                         "副作用：个别老中文软件可能乱码。之后可再点这个按钮恢复。\n继续？"))
                return;
            if (RunElevated("locale-en"))
            {
                Log("区域已改英文，重启电脑后生效。");
                if (Confirm("现在重启电脑吗？"))
                    Process.Start("shutdown.exe", "/r /t 5 /c \"BF3FixTool: 区域设置生效\"");
            }
        }

        private void FixLicense()
        {
            if (!Confirm("将结束 EA App 进程，备份并清除 EA 许可证缓存。\n下次启动 EA 会重新验证，可能需要重新登录。继续？"))
                return;
            KillProcesses("EADesktop", "EALaunchHelper", "EAUpdater");
            RunElevated("kill-ea");
            if (RunElevated("license"))
                Log("许可证缓存已清。现在点「一键启动战地3」，EA 会重新拉许可证。");
        }

        private void ClearEaCacheManual()
        {
            int cleared = 0;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (string rel in new string[]
            {
                @"EADesktop\cache", @"EALaunchHelper\cache",
                @"Electronic Arts\EA Desktop\cache", @"Electronic Arts\EA Desktop\Cache"
            })
            {
                string dir = Path.Combine(local, rel);
                try
                {
                    if (Directory.Exists(dir))
                    {
                        Directory.Delete(dir, true);
                        cleared++;
                        Log("已清缓存: " + dir);
                    }
                }
                catch (Exception ex) { Log("清缓存失败 " + dir + " : " + ex.Message); }
            }
            if (cleared == 0)
                Log("手动缓存路径都没找到（EA 版本不同路径可能变），优先用症状 4 的官方 App Recovery。");
        }


        // ------------------------------------------------------ name check
        // Which Chinese names actually matter for BF3 / EA old DRM:
        // device name (machine hash) and user/profile/game paths do;
        // the account display name does not. Level: 0 ok, 1 info,
        // 2 warn (path), 3 block (device name).
        private sealed class NameItem
        {
            public string Item, Value, Verdict;
            public int Level;
            public NameItem(string i, string v, string verdict, int level)
            { Item = i; Value = v; Verdict = verdict; Level = level; }
        }

        private List<NameItem> BuildNameCheck()
        {
            List<NameItem> list = new List<NameItem>();
            string machine = Environment.MachineName;
            list.Add(Detect.HasNonAscii(machine)
                ? new NameItem("设备名称", machine, "含中文：EA 机器哈希可能对不上，需改英文+数字并重启", 3)
                : new NameItem("设备名称", machine, "纯英文/数字，没问题", 0));

            string user = Environment.UserName;
            list.Add(Detect.HasNonAscii(user)
                ? new NameItem("Windows 用户名", user, "含中文：可能影响许可证/缓存路径，建议英文管理员账户", 2)
                : new NameItem("Windows 用户名", user, "纯英文/数字，没问题", 0));

            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            list.Add(Detect.HasNonAscii(profile)
                ? new NameItem("用户文件夹", profile, "路径含中文：老程序可能读错 EA 缓存/存档", 2)
                : new NameItem("用户文件夹", profile, "路径无中文，没问题", 0));

            string display = Detect.AccountDisplayName();
            if (!string.IsNullOrEmpty(display))
                list.Add(Detect.HasNonAscii(display)
                    ? new NameItem("账户显示名", display, "含中文但只是显示名，程序读的是用户名，不影响", 1)
                    : new NameItem("账户显示名", display, "无中文", 0));

            if (!string.IsNullOrEmpty(_gamePath))
                list.Add(Detect.HasNonAscii(_gamePath)
                    ? new NameItem("游戏目录", _gamePath, "路径含中文：老游戏可能出问题，建议装到英文路径", 2)
                    : new NameItem("游戏目录", _gamePath, "路径无中文，没问题", 0));

            if (!string.IsNullOrEmpty(_steamPath))
                list.Add(Detect.HasNonAscii(_steamPath)
                    ? new NameItem("Steam 目录", _steamPath, "路径含中文：可能影响老游戏启动链", 2)
                    : new NameItem("Steam 目录", _steamPath, "路径无中文，没问题", 0));

            string acp = Detect.SystemCodePage();
            list.Add(acp == "936"
                ? new NameItem("系统代码页", acp + "（中文）", "影响的是窗口标题/DX 报错，靠寒霜守护解决，与激活无关", 1)
                : new NameItem("系统代码页", acp, "非中文代码页", 0));
            return list;
        }

        private int NameCheckWorst(List<NameItem> list)
        {
            int worst = 0;
            foreach (NameItem n in list) if (n.Level > worst) worst = n.Level;
            return worst;
        }

        private string NameCheckSummary(List<NameItem> list)
        {
            int worst = NameCheckWorst(list);
            if (worst >= 3) return "设备名称含中文，先改名重启";
            if (worst == 2) return "有路径/用户名含中文，可能影响";
            return "名字/路径无中文问题（显示名中文不算）";
        }

        private void LogNameCheck(List<NameItem> list)
        {
            Log("—— 名字/路径中文检测 ——");
            foreach (NameItem n in list)
                Log((n.Level >= 3 ? "[拦截] " : n.Level == 2 ? "[警告] " :
                     n.Level == 1 ? "[说明] " : "[正常] ") +
                    n.Item + ": " + n.Value + " —— " + n.Verdict);
            Log("结论: " + NameCheckSummary(list));
        }

        private void ShowNameCheck()
        {
            RefreshAll();
            List<NameItem> list = BuildNameCheck();
            LogNameCheck(list);
            StringBuilder sb = new StringBuilder();
            foreach (NameItem n in list)
                sb.AppendLine((n.Level >= 3 ? "✕ " : n.Level == 2 ? "△ " :
                               n.Level == 1 ? "· " : "✓ ") +
                              n.Item + "：" + n.Value + "\n    " + n.Verdict);
            sb.AppendLine();
            sb.AppendLine("结论：" + NameCheckSummary(list));
            MessageBox.Show(sb.ToString(), "名字/路径中文检测",
                MessageBoxButtons.OK,
                NameCheckWorst(list) >= 2 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private void FixActivationPopup()
        {
            if (!Confirm("先手动关掉那个激活窗口。\n\n" +
                         "注意：不要输入产品序列号（Steam 版没有），不要在老窗口里输 EA 密码。\n\n" +
                         "接下来工具会：结束游戏和 EA 进程 → 备份并清除许可证 → 清 EA 缓存 → " +
                         "修正注册表安装路径 → 重新打开 EA App。继续？"))
                return;

            // Step 0: name/path check (device name, username, profile,
            // display name, game/Steam paths, code page).
            List<NameItem> names = BuildNameCheck();
            LogNameCheck(names);
            int worst = NameCheckWorst(names);
            if (worst >= 3)
            {
                if (Confirm("名字检测：设备名称含中文，EA 老 DRM 算出的机器哈希会对不上，\n" +
                            "不清缓存也过不了激活。建议先改成纯英文+数字并重启，\n" +
                            "再回来点这个按钮。\n\n" +
                            "点「是」打开系统设置改名；点「否」跳过，先走清缓存流程。"))
                {
                    OpenUrl("ms-settings:about");
                    Log("已打开设置→系统→关于，点「重命名这台电脑」，改成英文+数字后重启，再回来点一键处理。");
                    return;
                }
            }
            else if (worst == 2)
            {
                if (!Confirm("名字检测：用户名/用户文件夹/游戏路径有中文，可能影响许可证或老游戏读路径。\n" +
                             "（账户显示名中文不算，日志里已标明。）\n\n" +
                             "点「是」继续清缓存流程；点「否」先停下处理路径问题。"))
                    return;
            }
            else
            {
                Log("名字检测通过：真正进程序的名字/路径都是英文或数字，激活弹窗与中文名无关，继续清许可证流程。");
            }

            KillProcesses("bf3", "BF3WebHelper");
            KillProcesses("EADesktop", "EALaunchHelper", "EAUpdater");
            if (!RunElevated("kill-ea") || !RunElevated("license"))
            {
                Log("管理员步骤被取消或失败，流程已停止。重新点一键处理并在 UAC 弹窗选「是」。");
                return;
            }
            ClearEaCacheManual();
            if (!string.IsNullOrEmpty(_gamePath) && !RunElevated("regpath"))
                Log("注册表路径修正未完成（UAC 取消？），继续打开 EA App。");

            string ea = Detect.EaAppPath();
            if (!string.IsNullOrEmpty(ea))
            {
                Process.Start(ea);
                Log("EA App 已重新打开。");
            }
            MessageBox.Show(
                "请在 EA App 里登录 Steam 绑定的那个 EA 账号，确认游戏库里能看到战地3。\n" +
                "不确定绑的是哪个：点症状 3 的「检查 Steam 绑定的 EA 账号」。\n\n" +
                "登录好后点「确定」，工具会从 Steam 重新启动游戏（不要直接双击 bf3.exe）。",
                "下一步", MessageBoxButtons.OK, MessageBoxIcon.Information);
            LaunchFlow();
        }

        private void FixEaApp()
        {
            KillProcesses("EADesktop", "EALaunchHelper", "EAUpdater");
            string recovery = Detect.EaAppRecoveryPath();
            if (!string.IsNullOrEmpty(recovery))
            {
                try
                {
                    Process.Start(recovery);
                    Log("已打开 EA 官方 App Recovery，点 Clear Cache，等它重启 EA App 并重新登录。");
                    return;
                }
                catch (Exception ex) { Log("打开 App Recovery 失败: " + ex.Message); }
            }
            ClearEaCacheManual();
            string ea = Detect.EaAppPath();
            if (!string.IsNullOrEmpty(ea)) { Process.Start(ea); Log("EA App 已重新打开。"); }
        }

        private void ToggleCompat()
        {
            if (string.IsNullOrEmpty(_gamePath)) { Log("先定位游戏目录。"); return; }
            string[] exes = new string[]
            {
                Path.Combine(_gamePath, "bf3.exe"),
                Path.Combine(_gamePath, "BF3WebHelper.exe")
            };
            bool currentlyOn = Detect.CompatValue(exes[0]).IndexOf("WIN7", StringComparison.OrdinalIgnoreCase) >= 0;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers"))
            {
                foreach (string exe in exes)
                {
                    if (!File.Exists(exe)) continue;
                    if (currentlyOn) k.DeleteValue(exe, false);
                    else k.SetValue(exe, "~ WIN7RTM");
                }
            }
            Log(currentlyOn ? "Win7 兼容模式已关闭。" :
                "Win7 兼容模式已开启（bf3.exe + BF3WebHelper.exe）。清残留进程后重新启动试试。");
            KillProcesses("BF3WebHelper");
        }

        private void FixOverlays()
        {
            if (Confirm("将结束 MSI Afterburner / RTSS / Discord（它们会注入老游戏导致卡 Joining）。继续？"))
                KillProcesses("MSIAfterburner", "RTSS", "Discord");
            Log("另外请手动关：EA App 设置→应用程序→游戏内覆盖 关；Steam 右键战地3→属性→取消游戏内覆盖。");
        }

        private void FixPunkBuster()
        {
            if (RunElevated("pb"))
                Log("PB 服务与防火墙已处理。若仍被踢，再用 PBSetup 更新一次 PB 文件。");
        }

        private void ResetSettings()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string settings = Path.Combine(docs, "Battlefield 3");
            if (!Directory.Exists(settings)) { Log("没有找到设置文件夹: " + settings); return; }
            if (!Confirm("将把 " + settings + " 整夹备份后移走，游戏会生成新设置（画质/按键恢复默认，存档在备份里）。继续？"))
                return;
            string backup = Path.Combine(Program.BackupRoot,
                "Settings_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.Move(settings, backup);
            Log("设置已备份到: " + backup + "，下次启动生成新设置。");
        }

        private void CheckVcRuntime()
        {
            bool ok2010 = Detect.VcRuntimePresent("msvcr100.dll");
            bool ok2008 = Detect.VcRuntimePresent("msvcr90.dll");
            bool ok2005 = Detect.VcRuntimePresent("msvcr80.dll");
            Log("VC++ 2010 x86: " + (ok2010 ? "有" : "缺") +
                " / 2008 x86: " + (ok2008 ? "有" : "缺") +
                " / 2005 x86: " + (ok2005 ? "有" : "缺"));
            if (!ok2010)
            {
                Log("打开微软官方 VC++ 2010 SP1 下载页，下载 vcredist_x86.exe 安装。");
                OpenUrl("https://www.microsoft.com/en-us/download/details.aspx?id=26999");
            }
            else if (!ok2008 || !ok2005)
            {
                Log("打开微软 VC++ 运行库汇总页，补装缺失版本（选 x86）。");
                OpenUrl("https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist");
            }
            else Log("运行库齐全，不是它的问题。");
        }

        private void RestoreAll()
        {
            if (!Confirm("还原：关守护、取消 Win7 兼容、恢复许可证备份。继续？")) return;
            if (_guardian.Running) _guardian.Stop();
            UpdateGuardianButton();
            if (!string.IsNullOrEmpty(_gamePath) &&
                Detect.CompatValue(Path.Combine(_gamePath, "bf3.exe")).Length > 0)
                ToggleCompat();
            RunElevated("license-restore");
            Log("已还原。若之前改过系统区域，点症状 2 的区域按钮可恢复中文。");
        }

        private void CopyReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("战地3启动修复工具诊断报告 v" + Program.Version);
            sb.AppendLine("时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("系统: " + Environment.OSVersion + "  电脑名: " + Environment.MachineName);
            foreach (ListViewItem item in _diag.Items)
                sb.AppendLine(item.Text + ": " + item.SubItems[1].Text);
            sb.AppendLine("---- 名字/路径中文检测 ----");
            foreach (NameItem n in BuildNameCheck())
                sb.AppendLine(n.Item + ": " + n.Value + " —— " + n.Verdict);
            sb.AppendLine("结论: " + NameCheckSummary(BuildNameCheck()));
            sb.AppendLine("---- 日志 ----");
            sb.AppendLine(_logBox.Text);
            try
            {
                Clipboard.SetText(sb.ToString());
                Log("诊断报告已复制到剪贴板，粘贴发给帮你的人即可。");
            }
            catch (Exception ex) { Log("复制失败: " + ex.Message); }
        }
    }
}
