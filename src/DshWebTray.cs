using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace DshWebTray
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Dpi.Enable();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                if (Has(args, "--start-web"))
                {
                    if (Config.Exists())
                    {
                        new DshClient(Config.Load()).StartWebDetached();
                    }
                    return;
                }

                if (Has(args, "--diagnose"))
                {
                    Diagnostics.Run();
                    return;
                }

                if (Has(args, "--uninstall"))
                {
                    Installer.Uninstall();
                    return;
                }

                bool install = Has(args, "--install");
                if (install || !Config.Exists())
                {
                    if (!Installer.RunFirstTime())
                    {
                        return;
                    }
                }

                Config config = Config.Load();
                using (Mutex mutex = new Mutex(false, @"Local\DSHWebTrayExe"))
                {
                    if (!mutex.WaitOne(0))
                    {
                        return;
                    }
                    try
                    {
                        string preview = Value(args, "--preview");
                        using (TrayApp app = new TrayApp(config, preview))
                        {
                            Application.Run(app);
                        }
                    }
                    finally
                    {
                        try { mutex.ReleaseMutex(); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                MessageBox.Show(ex.Message, "DSH Web", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static bool Has(string[] args, string name)
        {
            foreach (string a in args)
            {
                if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string Value(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length) return args[i + 1];
                    return "";
                }
            }
            return "";
        }
    }

    internal static class Paths
    {
        public static string AppDir
        {
            get
            {
                string ov = Environment.GetEnvironmentVariable("DSH_WEB_TRAY_HOME");
                if (!string.IsNullOrEmpty(ov)) return ov;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DSH");
            }
        }

        public static string ExePath { get { return Application.ExecutablePath; } }
        public static string ConfigPath { get { return Path.Combine(AppDir, "dsh-web-tray.config.ps1"); } }
        public static string ErrorLog { get { return Path.Combine(AppDir, "tray-error.log"); } }
        public static string FirstRunMarker { get { return Path.Combine(AppDir, ".tray-first-run"); } }
        public static string StartupDir { get { return Environment.GetFolderPath(Environment.SpecialFolder.Startup); } }
        public static string ProgramsDir { get { return Environment.GetFolderPath(Environment.SpecialFolder.Programs); } }
        public static string DesktopDir { get { return Environment.GetFolderPath(Environment.SpecialFolder.Desktop); } }
    }

    internal static class Log
    {
        public static void Error(Exception ex) { Write(ex.ToString()); }
        public static void Error(string message) { Write(message); }

        private static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(Paths.AppDir);
                File.AppendAllText(Paths.ErrorLog,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }
    }

    internal sealed class Config
    {
        public string Distro = "Ubuntu";
        public string WslUser = "";
        public string WslScript = "";
        public string WslLog = "";
        public string WebHost = "127.0.0.1";
        public string WebPort = "3080";
        public string WindowTitle = "DeepSeek Harness";

        private static readonly Regex LineRe = new Regex(@"^\s*\$script:(\w+)\s*=\s*'([^']*)'", RegexOptions.Compiled);

        public string Endpoint { get { return WebHost + ":" + WebPort; } }
        public string Url { get { return "http://" + Endpoint; } }

        public static bool Exists()
        {
            return File.Exists(Paths.ConfigPath);
        }

        public static Config Load()
        {
            Config c = new Config();
            if (!File.Exists(Paths.ConfigPath)) return c;
            string text = File.ReadAllText(Paths.ConfigPath, Encoding.UTF8);
            foreach (string raw in text.Split('\n'))
            {
                Match m = LineRe.Match(raw.TrimEnd('\r'));
                if (!m.Success) continue;
                string key = m.Groups[1].Value;
                string v = m.Groups[2].Value;
                if (key == "Distro") c.Distro = v;
                else if (key == "WslUser") c.WslUser = v;
                else if (key == "WslScript") c.WslScript = v;
                else if (key == "WslLog") c.WslLog = v;
                else if (key == "WebHost") c.WebHost = v;
                else if (key == "WebPort") c.WebPort = v;
                else if (key == "WindowTitle") c.WindowTitle = v;
            }
            return c;
        }

        public void Save()
        {
            Directory.CreateDirectory(Paths.AppDir);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Generated by DSHWebTray on " + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"));
            sb.AppendLine("# Describes this machine; not tracked in git.");
            sb.AppendLine("# Re-run DSHWebTray.exe --install to regenerate.");
            sb.AppendLine();
            sb.AppendLine("$script:Distro    = '" + Esc(Distro) + "'");
            sb.AppendLine("$script:WslUser   = '" + Esc(WslUser) + "'");
            sb.AppendLine("$script:WslScript = '" + Esc(WslScript) + "'");
            sb.AppendLine("$script:WslLog    = '" + Esc(WslLog) + "'");
            sb.AppendLine("$script:WebHost   = '" + Esc(WebHost) + "'");
            sb.AppendLine("$script:WebPort   = '" + Esc(WebPort) + "'");
            File.WriteAllText(Paths.ConfigPath, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Esc(string s)
        {
            return (s ?? "").Replace("'", "''");
        }
    }

    internal sealed class Result
    {
        public int Code;
        public string Text = "";
    }

    internal static class Runner
    {
        public static Result Exec(string file, IList<string> args, string stdin, Encoding outputEncoding, int timeoutMs)
        {
            ProcessStartInfo psi = new ProcessStartInfo(file, Join(args));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            if (stdin != null) psi.RedirectStandardInput = true;
            if (outputEncoding != null)
            {
                psi.StandardOutputEncoding = outputEncoding;
                psi.StandardErrorEncoding = outputEncoding;
            }

            Result r = new Result();
            using (Process p = Process.Start(psi))
            {
                System.Threading.Tasks.Task<string> outTask = p.StandardOutput.ReadToEndAsync();
                System.Threading.Tasks.Task<string> errTask = p.StandardError.ReadToEndAsync();
                if (stdin != null)
                {
                    try
                    {
                        p.StandardInput.Write(stdin);
                        p.StandardInput.Close();
                    }
                    catch { }
                }
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    r.Code = -1;
                    r.Text = "timeout";
                    return r;
                }
                string so = Safe(outTask);
                string se = Safe(errTask);
                r.Code = p.ExitCode;
                r.Text = (so + (se.Length > 0 ? "\n" + se : "")).Trim();
            }
            return r;
        }

        public static string Join(IList<string> args)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string a in args)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(Quote(a));
            }
            return sb.ToString();
        }

        private static string Quote(string s)
        {
            if (s.Length > 0 && s.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0) return s;
            return "\"" + s.Replace("\"", "\\\"") + "\"";
        }

        private static string Safe(System.Threading.Tasks.Task<string> task)
        {
            try { return task.Result; } catch { return ""; }
        }
    }

    internal sealed class DshClient
    {
        private readonly Config config;

        public DshClient(Config c)
        {
            config = c;
        }

        private List<string> Base(string action)
        {
            List<string> a = new List<string>();
            a.Add("-d");
            a.Add(config.Distro);
            a.Add("-u");
            a.Add(config.WslUser);
            a.Add("--");
            a.Add("/usr/bin/env");
            a.Add("DSH_WEB_PORT=" + config.WebPort);
            a.Add(config.WslScript);
            a.Add(action);
            return a;
        }

        public Result Run(string action)
        {
            if (string.IsNullOrEmpty(config.WslUser) || string.IsNullOrEmpty(config.WslScript))
            {
                return new Result { Code = 2, Text = "not configured" };
            }
            return Runner.Exec("wsl.exe", Base(action), null, Encoding.UTF8, 60000);
        }

        public Result Status()
        {
            return Run("status");
        }

        public string Url()
        {
            Result r = Run("url");
            if (r.Code == 0)
            {
                // Runner.Exec combines stdout and stderr. A diagnostic warning
                // on stderr must not turn the URL into an invalid multi-line
                // ShellExecute target. Accept only one clean absolute URL line.
                foreach (string rawLine in r.Text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string u = rawLine.Trim();
                    Uri parsed;
                    if ((u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                         u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) &&
                        u.IndexOfAny(new char[] { ' ', '\t' }) < 0 &&
                        Uri.TryCreate(u, UriKind.Absolute, out parsed))
                    {
                        return u;
                    }
                }
            }
            return config.Url;
        }

        public void StartWebDetached()
        {
            ProcessStartInfo psi = new ProcessStartInfo("wsl.exe", Runner.Join(Base("start")));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            Process.Start(psi);
        }

        public Result LogTail()
        {
            List<string> a = new List<string>();
            a.Add("-d");
            a.Add(config.Distro);
            a.Add("-u");
            a.Add(config.WslUser);
            a.Add("--");
            a.Add("/usr/bin/tail");
            a.Add("-n");
            a.Add("300");
            a.Add(config.WslLog);
            return Runner.Exec("wsl.exe", a, null, Encoding.UTF8, 30000);
        }
    }

    internal static class Resource
    {
        public static string Text(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new InvalidOperationException("missing resource: " + name);
                using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                {
                    return r.ReadToEnd();
                }
            }
        }
    }

    internal static class Installer
    {
        public static bool RunFirstTime()
        {
            try
            {
                string distro = DetectDistro();
                if (string.IsNullOrEmpty(distro))
                {
                    Fail("没有找到可用的 WSL 发行版。请先安装 WSL2 和 dsh。");
                    return false;
                }

                string user = Detect(distro, "id -un");
                string home = Detect(distro, "printf %s \"$HOME\"");
                string dsh = Detect(distro, "command -v dsh || ls \"$HOME\"/.nvm/versions/node/*/bin/dsh 2>/dev/null | head -1");
                if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(home))
                {
                    Fail("无法在 WSL 发行版 " + distro + " 中确定用户或家目录。");
                    return false;
                }
                if (string.IsNullOrEmpty(dsh))
                {
                    // dsh-web retries the lookup with nvm at start time; keep
                    // going so a non-standard install can still work.
                    Log.Error("dsh not found in WSL distro " + distro);
                }

                Config c = new Config();
                c.Distro = distro;
                c.WslUser = user;
                c.WslScript = home + "/.local/bin/dsh-web";
                c.WslLog = home + "/.local/state/dsh-web/web.log";
                c.WebHost = "127.0.0.1";
                c.WebPort = DetectPort(distro, user);
                c.Save();

                if (!DeployScript(distro, user))
                {
                    Fail("部署 dsh-web 到 WSL 失败。");
                    return false;
                }

                CreateShortcuts();
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                Fail(ex.Message);
                return false;
            }
        }

        public static void Uninstall()
        {
            try
            {
                DeleteIfExists(Path.Combine(Paths.StartupDir, "DSH Web Tray.lnk"));
                DeleteIfExists(Path.Combine(Paths.StartupDir, "DSH Web Server.lnk"));
                Autostart.SetWeb(false);
                DeleteIfExists(Path.Combine(Paths.ProgramsDir, "DSH Web Tray.lnk"));
                DeleteIfExists(Path.Combine(Paths.DesktopDir, "DSH Web Tray.lnk"));
                MessageBox.Show("已删除快捷方式和开机自启。\n\n配置文件仍保留在：\n" + Paths.AppDir +
                    "\n\n确认不再需要后，可手动删除该目录。", "DSH Web",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Fail("卸载失败：" + ex.Message);
            }
        }

        public static string DetectDistro()
        {
            List<string> a = new List<string>();
            a.Add("-l");
            a.Add("-q");
            Result r = Runner.Exec("wsl.exe", a, null, Encoding.Unicode, 15000);
            if (r.Code != 0) return "";
            string[] lines = r.Text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string s = raw.Trim(new char[] { '\0', ' ', '\t', '\uFEFF' });
                if (s.Length == 0) continue;
                if (s == "docker-desktop" || s == "docker-desktop-data") continue;
                return s;
            }
            return "";
        }

        public static string Detect(string distro, string script)
        {
            List<string> a = new List<string>();
            a.Add("-d");
            a.Add(distro);
            a.Add("--");
            a.Add("sh");
            a.Add("-c");
            a.Add(script);
            Result r = Runner.Exec("wsl.exe", a, null, Encoding.UTF8, 20000);
            return r.Code == 0 ? r.Text.Trim() : "";
        }

        private static string DetectPort(string distro, string user)
        {
            string script =
                "p=$(ss -ltnp 2>/dev/null | sed -n 's/.*:\\([0-9][0-9]*\\) .*pid=\\([0-9][0-9]*\\).*/\\1 \\2/p' | " +
                "while read -r port pid; do " +
                "tr '\\0' ' ' < \"/proc/$pid/cmdline\" 2>/dev/null | grep -qE '(bin\\.js|/dsh)( |.* )web( |$)' && { echo \"$port\"; break; }; " +
                "done); echo ${p:-3080}";
            List<string> a = new List<string>();
            a.Add("-d");
            a.Add(distro);
            a.Add("-u");
            a.Add(user);
            a.Add("--");
            a.Add("sh");
            a.Add("-c");
            a.Add(script);
            Result r = Runner.Exec("wsl.exe", a, null, Encoding.UTF8, 20000);
            string port = r.Code == 0 ? r.Text.Trim() : "";
            if (port.Length == 0) return "3080";
            int n;
            if (!int.TryParse(port, out n) || n < 1 || n > 65535) return "3080";
            return port;
        }

        private static bool DeployScript(string distro, string user)
        {
            string script = Resource.Text("dsh-web");
            string cmd = "mkdir -p \"$HOME/.local/bin\" && " +
                         "cat > \"$HOME/.local/bin/dsh-web\" && " +
                         "chmod 755 \"$HOME/.local/bin/dsh-web\"";
            List<string> a = new List<string>();
            a.Add("-d");
            a.Add(distro);
            a.Add("-u");
            a.Add(user);
            a.Add("--");
            a.Add("sh");
            a.Add("-c");
            a.Add(cmd);
            Result r = Runner.Exec("wsl.exe", a, script, new UTF8Encoding(false), 30000);
            return r.Code == 0;
        }

        public static void CreateShortcuts()
        {
            string exe = Paths.ExePath;
            ShellLink.Create(Path.Combine(Paths.DesktopDir, "DSH Web Tray.lnk"),
                exe, "", Paths.AppDir, exe, "DSH Web tray controller");
            ShellLink.Create(Path.Combine(Paths.ProgramsDir, "DSH Web Tray.lnk"),
                exe, "", Paths.AppDir, exe, "DSH Web tray controller");

            // Migrate the two logon shortcuts if they already exist.
            string trayStartup = Path.Combine(Paths.StartupDir, "DSH Web Tray.lnk");
            if (File.Exists(trayStartup))
            {
                ShellLink.Create(trayStartup, exe, "", Paths.AppDir, exe, "DSH Web tray controller");
            }
            // The logon web autostart lives in HKCU\...\Run so Windows shows
            // it under a distinct name instead of a second DSHWebTray.exe.
            Autostart.MigrateOldShortcut();
        }

        private static void DeleteIfExists(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void Fail(string message)
        {
            Log.Error(message);
            MessageBox.Show(message, "DSH Web", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal static class Diagnostics
    {
        public static void Run()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("exe=" + Paths.ExePath);
            sb.AppendLine("appdir=" + Paths.AppDir);
            sb.AppendLine("config=" + Paths.ConfigPath);
            sb.AppendLine("config_exists=" + Config.Exists());
            string distro = Installer.DetectDistro();
            sb.AppendLine("distro=" + distro);
            if (!string.IsNullOrEmpty(distro))
            {
                sb.AppendLine("user=" + Installer.Detect(distro, "id -un"));
                sb.AppendLine("home=" + Installer.Detect(distro, "printf %s \"$HOME\""));
                sb.AppendLine("dsh=" + Installer.Detect(distro, "command -v dsh || ls \"$HOME\"/.nvm/versions/node/*/bin/dsh 2>/dev/null | head -1"));
            }
            string path = Path.Combine(Path.GetTempPath(), "dsh-web-tray-diagnose.txt");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }
    }

    internal static class Dpi
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("shcore.dll")] private static extern int SetProcessDpiAwareness(int value);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

        public static void Enable()
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            try { SetProcessDpiAwareness(2); } catch { }
            try { SetProcessDPIAware(); } catch { }
        }
    }

    internal static class DshDwm
    {
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    }

    internal static class IconFactory
    {
        public static Icon FromResource(string name, int size)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new InvalidOperationException("missing resource: " + name);
                return new Icon(s, size, size);
            }
        }

        public static Bitmap ResourceBitmap(string name, int size)
        {
            using (Icon ico = FromResource(name, size))
            {
                return ico.ToBitmap();
            }
        }

        public static Bitmap Glyph(int code, Color color, int size)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.Clear(Color.Transparent);
                using (Font font = new Font("Segoe MDL2 Assets", (float)(size * 0.80), FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush brush = new SolidBrush(color))
                using (StringFormat fmt = new StringFormat())
                {
                    fmt.Alignment = StringAlignment.Center;
                    fmt.LineAlignment = StringAlignment.Center;
                    g.DrawString(((char)code).ToString(), font, brush, new RectangleF(0, 0, size, size), fmt);
                }
            }
            return bmp;
        }

        public static Bitmap Dot(int size, Color color)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float d = size * 0.56f;
                using (SolidBrush b = new SolidBrush(color))
                {
                    g.FillEllipse(b, (size - d) / 2f, (size - d) / 2f, d, d);
                }
            }
            return bmp;
        }
    }

    internal sealed class Palette
    {
        public readonly Color Text;
        public readonly Color Muted;
        public readonly Color Accent;
        public readonly Color Green;
        public readonly Color Danger;
        public readonly Color Icon;
        public readonly Color DotOn;
        public readonly Color DotOff;

        public Palette(bool light)
        {
            if (light)
            {
                Text = Color.FromArgb(31, 41, 55);
                Muted = Color.FromArgb(107, 114, 128);
                Accent = Color.FromArgb(77, 107, 254);
                Green = Color.FromArgb(22, 163, 74);
                Danger = Color.FromArgb(220, 38, 38);
                Icon = Color.FromArgb(107, 114, 128);
                DotOn = Color.FromArgb(34, 197, 94);
                DotOff = Color.FromArgb(156, 163, 175);
            }
            else
            {
                Text = Color.FromArgb(232, 234, 237);
                Muted = Color.FromArgb(154, 160, 166);
                Accent = Color.FromArgb(138, 180, 248);
                Green = Color.FromArgb(74, 222, 128);
                Danger = Color.FromArgb(248, 113, 113);
                Icon = Color.FromArgb(154, 160, 166);
                DotOn = Color.FromArgb(74, 222, 128);
                DotOff = Color.FromArgb(107, 114, 128);
            }
        }
    }

    internal static class ShellLink
    {
        public static void Create(string path, string target, string arguments, string workDir, string icon, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException("WScript.Shell unavailable");
            object shell = Activator.CreateInstance(shellType);
            object link = null;
            try
            {
                link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                Type linkType = link.GetType();
                linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
                linkType.InvokeMember("Arguments", BindingFlags.SetProperty, null, link, new object[] { arguments });
                linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { workDir });
                linkType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { icon + ",0" });
                linkType.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { description });
                linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            finally
            {
                if (link != null) Marshal.ReleaseComObject(link);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }
    }

    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "DSH Web Server";

        private static string WebMarker
        {
            get { return Path.Combine(Paths.AppDir, "start-web-at-logon"); }
        }

        public static bool WebEnabled
        {
            get { return File.Exists(WebMarker); }
        }

        // The tray is the only logon entry. "Start dsh web at logon" is a
        // marker the tray reads when it starts, so Windows shows one item.
        public static void SetWeb(bool enable)
        {
            if (enable)
            {
                Directory.CreateDirectory(Paths.AppDir);
                File.WriteAllText(WebMarker, "1");
            }
            else if (File.Exists(WebMarker))
            {
                File.Delete(WebMarker);
            }

            // v0.3.1 used a Run value; drop it if it is still around.
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k != null) k.DeleteValue(RunValue, false);
                }
            }
            catch { }
        }

        private static bool RunValueExists()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    return k != null && k.GetValue(RunValue) != null;
                }
            }
            catch { return false; }
        }

        // Convert entries written by older builds into the marker.
        public static void MigrateOldShortcut()
        {
            string old = Path.Combine(Paths.StartupDir, "DSH Web Server.lnk");
            bool hadShortcut = File.Exists(old);
            bool hadRun = RunValueExists();
            if (hadShortcut)
            {
                try { File.Delete(old); }
                catch (Exception ex) { Log.Error(ex); }
            }
            if (hadShortcut || hadRun) SetWeb(true);
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        private readonly Config config;
        private readonly DshClient client;
        private readonly string previewPath;

        private NotifyIcon ni;
        private ContextMenuStrip menu;
        private Timer poll;
        private Timer firstRun;
        private Timer previewTimer;
        private Timer shotTimer;
        private Form backdrop;

        private bool running;
        private bool light;
        private readonly float scale;
        private readonly int iconSize;
        private readonly Font baseFont;
        private readonly Font headerFont;
        private readonly Font openFont;
        private readonly Font statusFont;
        private readonly Icon iconOn;
        private readonly Icon iconOff;

        private ToolStripMenuItem miHeader;
        private ToolStripMenuItem miStatus;
        private ToolStripMenuItem miOpen;
        private ToolStripMenuItem miStart;
        private ToolStripMenuItem miStop;
        private ToolStripMenuItem miRestart;
        private ToolStripMenuItem miLog;
        private ToolStripMenuItem miTrayAutostart;
        private ToolStripMenuItem miWebAutostart;
        private ToolStripMenuItem miExit;

        public TrayApp(Config c, string preview)
        {
            Autostart.MigrateOldShortcut();
            config = c;
            client = new DshClient(c);
            previewPath = preview;

            light = IsLightTheme();
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                scale = Math.Max(1f, g.DpiX / 96f);
            }
            iconSize = (int)Math.Round(20 * scale);

            baseFont = new Font("Microsoft YaHei UI", 9.5f);
            headerFont = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
            openFont = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold);
            statusFont = new Font("Microsoft YaHei UI", 8.5f);
            iconOn = IconFactory.FromResource("running.ico", iconSize);
            iconOff = IconFactory.FromResource("stopped.ico", iconSize);

            BuildMenu();
            ApplyTheme();

            ni = new NotifyIcon();
            ni.ContextMenuStrip = menu;
            ni.Visible = true;
            ni.DoubleClick += delegate
            {
                try { OpenFromTray(); }
                catch (Exception ex) { Log.Error(ex); }
            };

            UpdateUi();
            RefreshState();
            if (!running && Autostart.WebEnabled) client.StartWebDetached();

            poll = new Timer();
            poll.Interval = 10000;
            poll.Tick += delegate
            {
                try
                {
                    if (running || Autostart.WebEnabled) RefreshState();
                }
                catch (Exception ex) { Log.Error(ex); }
            };
            poll.Start();

            if (!string.IsNullOrEmpty(previewPath))
            {
                StartPreview();
            }
            else if (IsFirstRun())
            {
                StartFirstRunBalloon();
            }
        }

        private static bool IsLightTheme()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key == null) return true;
                    object v = key.GetValue("AppsUseLightTheme");
                    if (v == null) return true;
                    return Convert.ToInt32(v) != 0;
                }
            }
            catch
            {
                return true;
            }
        }

        private void BuildMenu()
        {
            Padding itemPad = new Padding(
                (int)Math.Round(20 * scale),
                (int)Math.Round(7 * scale),
                (int)Math.Round(12 * scale),
                (int)Math.Round(7 * scale));

            menu = new ContextMenuStrip();
            menu.Font = baseFont;
            menu.Padding = new Padding(0);
            menu.ShowImageMargin = true;
            menu.ShowCheckMargin = false;
            menu.DropShadowEnabled = true;
            menu.ImageScalingSize = new Size(iconSize, iconSize);
            menu.MinimumSize = new Size((int)Math.Round(180 * scale), 0);

            miHeader = new ToolStripMenuItem("DSH Web");
            miHeader.Tag = "header";
            miHeader.Enabled = false;
            miHeader.Font = headerFont;
            miHeader.Padding = new Padding(
                (int)Math.Round(20 * scale),
                (int)Math.Round(12 * scale),
                (int)Math.Round(12 * scale),
                (int)Math.Round(2 * scale));

            miStatus = new ToolStripMenuItem("已停止 · " + config.Endpoint);
            miStatus.Tag = "status";
            miStatus.Enabled = false;
            miStatus.Font = statusFont;
            miStatus.Padding = new Padding(
                (int)Math.Round(20 * scale), 0,
                (int)Math.Round(12 * scale),
                (int)Math.Round(8 * scale));

            miOpen = new ToolStripMenuItem("打开 Web UI");
            miOpen.Tag = "open";
            miOpen.Font = openFont;
            miOpen.Padding = itemPad;
            miOpen.Click += delegate { try { OpenWeb(); } catch (Exception ex) { Log.Error(ex); } };

            miStart = new ToolStripMenuItem("启动");
            miStart.Tag = "start";
            miStart.Padding = itemPad;
            miStart.Click += delegate { DoAction("start"); };

            miStop = new ToolStripMenuItem("停止");
            miStop.Tag = "stop";
            miStop.Padding = itemPad;
            miStop.Click += delegate { DoAction("stop"); };

            miRestart = new ToolStripMenuItem("重启");
            miRestart.Tag = "restart";
            miRestart.Padding = itemPad;
            miRestart.Click += delegate { DoAction("restart"); };

            miLog = new ToolStripMenuItem("查看日志");
            miLog.Tag = "log";
            miLog.Padding = itemPad;
            miLog.Click += delegate { try { OpenLog(); } catch (Exception ex) { Log.Error(ex); } };

            miTrayAutostart = new ToolStripMenuItem("托盘开机自启");
            miTrayAutostart.Tag = "trayautostart";
            miTrayAutostart.Padding = itemPad;
            miTrayAutostart.Click += delegate { ToggleTrayAutostart(); };

            miWebAutostart = new ToolStripMenuItem("dsh web 开机自启");
            miWebAutostart.Tag = "webautostart";
            miWebAutostart.Padding = itemPad;
            miWebAutostart.Click += delegate { ToggleWebAutostart(); };

            miExit = new ToolStripMenuItem("退出托盘");
            miExit.Tag = "exit";
            miExit.Padding = itemPad;
            miExit.Click += delegate { ExitTray(); };

            menu.Items.Add(miHeader);
            menu.Items.Add(miStatus);
            menu.Items.Add(miOpen);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miStart);
            menu.Items.Add(miStop);
            menu.Items.Add(miRestart);
            menu.Items.Add(miLog);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miTrayAutostart);
            menu.Items.Add(miWebAutostart);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miExit);

            menu.HandleCreated += delegate
            {
                try
                {
                    int v = 2;
                    DshDwm.DwmSetWindowAttribute(menu.Handle, 33, ref v, 4);
                }
                catch { }
            };
        }

        private void ApplyTheme()
        {
            light = IsLightTheme();
            menu.Renderer = new DshMenuRenderer(light);
            Palette p = new Palette(light);

            miHeader.ForeColor = p.Accent;
            miStatus.ForeColor = p.Muted;
            miOpen.ForeColor = p.Accent;
            miStart.ForeColor = p.Text;
            miStop.ForeColor = p.Text;
            miRestart.ForeColor = p.Text;
            miLog.ForeColor = p.Text;
            miTrayAutostart.ForeColor = p.Text;
            miWebAutostart.ForeColor = p.Text;
            miExit.ForeColor = p.Muted;

            SetImage(miHeader, IconFactory.ResourceBitmap("running.ico", iconSize));
            SetImage(miStatus, IconFactory.Dot(iconSize, p.DotOff));
            SetImage(miOpen, IconFactory.Glyph(0xE774, p.Accent, iconSize));
            SetImage(miStart, IconFactory.Glyph(0xE768, p.Green, iconSize));
            SetImage(miStop, IconFactory.Glyph(0xE71A, p.Danger, iconSize));
            SetImage(miRestart, IconFactory.Glyph(0xE72C, p.Accent, iconSize));
            SetImage(miLog, IconFactory.Glyph(0xE8A5, p.Icon, iconSize));
            SetImage(miTrayAutostart, IconFactory.Glyph(0xE7E8, p.Icon, iconSize));
            SetImage(miWebAutostart, IconFactory.Glyph(0xE768, p.Green, iconSize));
            SetImage(miExit, IconFactory.Glyph(0xE8BB, p.Muted, iconSize));
        }

        private static void SetImage(ToolStripItem item, Image image)
        {
            if (item == null) return;
            Image old = item.Image;
            item.Image = image;
            if (old != null && !object.ReferenceEquals(old, image))
            {
                try { old.Dispose(); } catch { }
            }
        }

        private void UpdateUi()
        {
            Palette p = new Palette(light);
            if (running)
            {
                ni.Icon = iconOn;
                ni.Text = "DSH Web · 运行中";
                miStatus.Text = "运行中 · " + config.Endpoint;
                miOpen.Text = "打开 Web UI";
                SetImage(miStatus, IconFactory.Dot(iconSize, p.DotOn));
            }
            else
            {
                ni.Icon = iconOff;
                ni.Text = "DSH Web · 已停止";
                miStatus.Text = "已停止 · " + config.Endpoint;
                miOpen.Text = "启动并打开 Web UI";
                SetImage(miStatus, IconFactory.Dot(iconSize, p.DotOff));
            }
            miStart.Enabled = !running;
            miStop.Enabled = running;
            miRestart.Enabled = running;
            miTrayAutostart.Checked = File.Exists(TrayStartupLink());
            miWebAutostart.Checked = Autostart.WebEnabled;
        }

        private void RefreshState()
        {
            try
            {
                Result r = client.Status();
                running = r.Code == 0 && r.Text.StartsWith("running", StringComparison.Ordinal);
            }
            catch (Exception ex)
            {
                running = false;
                Log.Error(ex);
            }
            UpdateUi();
        }

        private void DoAction(string action)
        {
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                Result r = client.Run(action);
                if (r.Code != 0)
                {
                    ShowBalloon("操作失败：" + r.Text, "Error");
                    return;
                }
                RefreshState();
                if (action == "stop") ShowBalloon("已停止", "Info");
                else if (action == "restart") ShowBalloon("已重启：" + config.Url, "Info");
                else ShowBalloon("已启动：" + config.Url, "Info");
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                ShowBalloon("操作失败：" + ex.Message, "Error");
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }
        }

        private void OpenWeb()
        {
            if (!running)
            {
                DoAction("start");
                if (!running) return;
            }
            string url = client.Url();
            try
            {
                Process.Start(url);
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                ShowBalloon("无法打开浏览器：" + ex.Message, "Error");
            }
        }

        private void OpenFromTray()
        {
            if (!running)
            {
                DialogResult answer = MessageBox.Show(
                    "dsh web 未运行。要现在启动吗？",
                    "DSH Web",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button1);
                if (answer != DialogResult.Yes) return;
                DoAction("start");
                if (!running) return;
            }

            IntPtr h = DshWindow.Find(config.WindowTitle);
            if (h != IntPtr.Zero && DshWindow.Activate(h)) return;

            string url = client.Url();
            try
            {
                Process.Start(url);
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                ShowBalloon("无法打开浏览器：" + ex.Message, "Error");
            }
        }

        private void OpenLog()
        {
            if (string.IsNullOrEmpty(config.WslLog))
            {
                ShowBalloon("未配置日志路径，请运行 DSHWebTray.exe --install。", "Warning");
                return;
            }
            Result r = client.LogTail();
            string tmp = Path.Combine(Path.GetTempPath(), "dsh-web.log");
            File.WriteAllText(tmp, r.Text, new UTF8Encoding(true));
            Process.Start("notepad.exe", "\"" + tmp + "\"");
        }

        private string TrayStartupLink()
        {
            return Path.Combine(Paths.StartupDir, "DSH Web Tray.lnk");
        }

        private void ToggleTrayAutostart()
        {
            string lnk = TrayStartupLink();
            bool enable = !File.Exists(lnk);
            try
            {
                if (enable)
                {
                    ShellLink.Create(lnk, Paths.ExePath, "", Paths.AppDir, Paths.ExePath, "DSH Web tray controller");
                    ShowBalloon("托盘已设置为登录时自动启动", "Info");
                }
                else
                {
                    File.Delete(lnk);
                    ShowBalloon("已取消托盘开机自启", "Info");
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                ShowBalloon("设置托盘自启失败：" + ex.Message, "Error");
            }
            UpdateUi();
        }

        private void ToggleWebAutostart()
        {
            bool enable = !Autostart.WebEnabled;
            try
            {
                Autostart.SetWeb(enable);
                if (enable && !File.Exists(TrayStartupLink()))
                {
                    // The web autostart rides on the tray, so enable the tray too.
                    ShellLink.Create(TrayStartupLink(), Paths.ExePath, "", Paths.AppDir, Paths.ExePath, "DSH Web tray controller");
                }
                ShowBalloon(enable ? "登录时将启动托盘并自动启动 dsh web" : "已取消 dsh web 开机自启", "Info");
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                ShowBalloon("设置 dsh web 自启失败：" + ex.Message, "Error");
            }
            UpdateUi();
        }

        private void ShowBalloon(string text, string kind)
        {
            try
            {
                if (ni == null || !ni.Visible) return;
                if (text.Length > 250) text = text.Substring(0, 250);
                ni.BalloonTipTitle = "DSH Web";
                ni.BalloonTipText = text;
                if (kind == "Warning") ni.BalloonTipIcon = ToolTipIcon.Warning;
                else if (kind == "Error") ni.BalloonTipIcon = ToolTipIcon.Error;
                else ni.BalloonTipIcon = ToolTipIcon.Info;
                ni.ShowBalloonTip(4000);
            }
            catch { }
        }

        private bool IsFirstRun()
        {
            if (File.Exists(Paths.FirstRunMarker)) return false;
            try { File.WriteAllText(Paths.FirstRunMarker, DateTime.Now.ToString("s")); } catch { }
            return true;
        }

        private void StartFirstRunBalloon()
        {
            firstRun = new Timer();
            firstRun.Interval = 1200;
            firstRun.Tick += delegate
            {
                firstRun.Stop();
                ShowBalloon("托盘已启动。右键此图标可启动/停止/重启 DSH Web。若看不到图标，请从任务栏 ^ 溢出区把它拖到任务栏。", "Info");
            };
            firstRun.Start();
        }

        private void StartPreview()
        {
            ni.Visible = false;
            backdrop = new Form();
            backdrop.FormBorderStyle = FormBorderStyle.None;
            backdrop.StartPosition = FormStartPosition.Manual;
            backdrop.Location = new Point(100, 100);
            backdrop.Size = new Size(420, 620);
            backdrop.BackColor = Color.FromArgb(233, 238, 246);
            backdrop.ShowInTaskbar = false;
            backdrop.TopMost = true;
            backdrop.Show();
            backdrop.Activate();

            previewTimer = new Timer();
            previewTimer.Interval = 1200;
            previewTimer.Tick += delegate
            {
                previewTimer.Stop();
                menu.Show(backdrop, new Point(20, 20));
                try { miOpen.Select(); } catch { }
                shotTimer = new Timer();
                shotTimer.Interval = 900;
                shotTimer.Tick += delegate
                {
                    shotTimer.Stop();
                    try
                    {
                        using (Bitmap bmp = new Bitmap(420, 620))
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.CopyFromScreen(100, 100, 0, 0, bmp.Size);
                            bmp.Save(previewPath, System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    catch (Exception ex) { Log.Error(ex); }
                    ExitThread();
                };
                shotTimer.Start();
            };
            previewTimer.Start();
        }

        private void ExitTray()
        {
            try
            {
                if (ni != null)
                {
                    ni.Visible = false;
                    ni.Dispose();
                    ni = null;
                }
            }
            catch { }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (poll != null) { poll.Stop(); poll.Dispose(); } } catch { }
                try { if (firstRun != null) { firstRun.Stop(); firstRun.Dispose(); } } catch { }
                try { if (previewTimer != null) { previewTimer.Stop(); previewTimer.Dispose(); } } catch { }
                try { if (shotTimer != null) { shotTimer.Stop(); shotTimer.Dispose(); } } catch { }
                try { if (backdrop != null) { backdrop.Close(); backdrop.Dispose(); } } catch { }
                try { if (ni != null) { ni.Visible = false; ni.Dispose(); } } catch { }
                try
                {
                    if (menu != null)
                    {
                        foreach (ToolStripItem item in menu.Items)
                        {
                            if (item.Image != null) item.Image.Dispose();
                        }
                        menu.Dispose();
                    }
                }
                catch { }
                try { baseFont.Dispose(); } catch { }
                try { headerFont.Dispose(); } catch { }
                try { openFont.Dispose(); } catch { }
                try { statusFont.Dispose(); } catch { }
                try { iconOn.Dispose(); } catch { }
                try { iconOff.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    internal static class DshWindow
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        public static IntPtr Find(string needle)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                StringBuilder sb = new StringBuilder(512);
                GetWindowText(h, sb, sb.Capacity);
                string title = sb.ToString();
                if (title.Length > 0 && title.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static bool Activate(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            if (IsIconic(h)) ShowWindow(h, 9);
            SetForegroundWindow(h);
            if (GetForegroundWindow() == h) return true;
            keybd_event(0x12, 0, 0, UIntPtr.Zero);
            keybd_event(0x12, 0, 2, UIntPtr.Zero);
            SetForegroundWindow(h);
            return GetForegroundWindow() == h;
        }
    }

    public class DshMenuColorTable : ProfessionalColorTable
    {
        private readonly bool light;

        public DshMenuColorTable(bool light)
        {
            this.light = light;
        }

        public override Color ToolStripDropDownBackground { get { return light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(30, 32, 36); } }
        public override Color ImageMarginGradientBegin { get { return ToolStripDropDownBackground; } }
        public override Color ImageMarginGradientMiddle { get { return ToolStripDropDownBackground; } }
        public override Color ImageMarginGradientEnd { get { return ToolStripDropDownBackground; } }
        public override Color MenuBorder { get { return light ? Color.FromArgb(227, 232, 239) : Color.FromArgb(51, 54, 60); } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return light ? Color.FromArgb(243, 246, 255) : Color.FromArgb(42, 45, 51); } }
        public override Color MenuItemSelectedGradientBegin { get { return MenuItemSelected; } }
        public override Color MenuItemSelectedGradientEnd { get { return MenuItemSelected; } }
        public override Color SeparatorDark { get { return light ? Color.FromArgb(232, 236, 242) : Color.FromArgb(52, 55, 61); } }
        public override Color SeparatorLight { get { return SeparatorDark; } }
    }

    public class DshMenuRenderer : ToolStripProfessionalRenderer
    {
        public bool Light { get; set; }

        public DshMenuRenderer(bool light) : base(new DshMenuColorTable(light))
        {
            Light = light;
            RoundedEdges = false;
        }

        public Color Bg { get { return Light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(30, 32, 36); } }
        public Color BorderColor { get { return Light ? Color.FromArgb(227, 232, 239) : Color.FromArgb(51, 54, 60); } }
        public Color TextColor { get { return Light ? Color.FromArgb(31, 41, 55) : Color.FromArgb(232, 234, 237); } }
        public Color MutedColor { get { return Light ? Color.FromArgb(107, 114, 128) : Color.FromArgb(154, 160, 166); } }
        public Color AccentColor { get { return Light ? Color.FromArgb(77, 107, 254) : Color.FromArgb(138, 180, 248); } }
        public Color HoverColor { get { return Light ? Color.FromArgb(243, 246, 255) : Color.FromArgb(42, 45, 51); } }
        public Color SeparatorColor { get { return Light ? Color.FromArgb(232, 236, 242) : Color.FromArgb(52, 55, 61); } }
        public Color HeaderTop { get { return Light ? Color.FromArgb(243, 246, 255) : Color.FromArgb(39, 43, 54); } }
        public Color HeaderBottom { get { return Bg; } }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            float d = radius * 2f;
            GraphicsPath p = new GraphicsPath();
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Bg))
            {
                e.Graphics.FillRectangle(b, 0, 0, e.ToolStrip.Width, e.ToolStrip.Height);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (GraphicsPath p = RoundRect(r, 10f))
            using (Pen pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.DrawPath(pen, p);
            }
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            ToolStripItem item = e.Item;
            string tag = item.Tag as string;
            if (tag == "header")
            {
                Rectangle r = new Rectangle(0, 0, item.Width, item.Height + 1);
                using (LinearGradientBrush b = new LinearGradientBrush(r, HeaderTop, HeaderBottom, 90f))
                {
                    e.Graphics.FillRectangle(b, r);
                }
                return;
            }
            if (tag == "status") { return; }
            if (item.Selected && item.Enabled)
            {
                Rectangle r = new Rectangle(4, 1, item.Width - 8, item.Height - 2);
                using (GraphicsPath p = RoundRect(r, 6f))
                using (SolidBrush b = new SolidBrush(HoverColor))
                {
                    e.Graphics.FillPath(b, p);
                }
                Rectangle bar = new Rectangle(4, 5, 3, item.Height - 10);
                using (GraphicsPath p2 = RoundRect(bar, 1.5f))
                using (SolidBrush b2 = new SolidBrush(AccentColor))
                {
                    e.Graphics.FillPath(b2, p2);
                }
            }
        }

        private Color TextColorFor(ToolStripItem item)
        {
            string tag = item.Tag as string;
            if (tag == "header") { return AccentColor; }
            if (tag == "status") { return MutedColor; }
            if (!item.Enabled) { return MutedColor; }
            if (item.ForeColor != Color.Empty) { return item.ForeColor; }
            return TextColor;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Color color = TextColorFor(e.Item);
            Rectangle content = e.Item.ContentRectangle;
            int x = e.TextRectangle.X;
            int w = e.TextRectangle.Width;
            if (w <= 0) { w = e.Item.Width - x - 2; }
            Size proposed = new Size(w, int.MaxValue);
            Size textSize = TextRenderer.MeasureText(e.Graphics, e.Text, e.Item.Font, proposed,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            int y = content.Top + (content.Height - textSize.Height) / 2;
            Rectangle textRect = new Rectangle(x, y, w, textSize.Height);
            TextRenderer.DrawText(e.Graphics, e.Text, e.Item.Font, textRect, color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen pen = new Pen(SeparatorColor))
            {
                e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle content = e.Item.ContentRectangle;
            int s = Math.Min(e.ImageRectangle.Width, e.ImageRectangle.Height);
            if (s <= 0) { s = 18; }
            int lift = (int)Math.Round(e.Item.Font.Size * e.Graphics.DpiX / 72.0 * 0.13);
            int bx = e.ImageRectangle.X + (int)Math.Round(6 * e.Graphics.DpiX / 96.0) + (e.ImageRectangle.Width - s) / 2;
            int by = content.Top + (content.Height - s) / 2 + lift;
            Rectangle box = new Rectangle(bx, by, s, s);
            box.Inflate(-1, -1);
            using (GraphicsPath p = RoundRect(box, 4f))
            using (SolidBrush b = new SolidBrush(AccentColor))
            {
                e.Graphics.FillPath(b, p);
            }
            using (Pen pen = new Pen(Color.White, Math.Max(1.6f, s / 10f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float x = box.X + box.Width * 0.22f;
                float y = box.Y + box.Height * 0.52f;
                e.Graphics.DrawLines(pen, new PointF[]
                {
                    new PointF(x, y),
                    new PointF(box.X + box.Width * 0.42f, box.Y + box.Height * 0.70f),
                    new PointF(box.X + box.Width * 0.78f, box.Y + box.Height * 0.30f)
                });
            }
        }

        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            string tag = e.Item.Tag as string;
            bool isAutostart = (tag == "trayautostart" || tag == "webautostart" || tag == "autostart");
            if (isAutostart && e.Item is ToolStripMenuItem && ((ToolStripMenuItem)e.Item).Checked)
            {
                return;
            }
            if (e.Image == null) { return; }
            Rectangle content = e.Item.ContentRectangle;
            int lift = (int)Math.Round(e.Item.Font.Size * e.Graphics.DpiX / 72.0 * 0.13);
            int inset = (tag == "header")
                ? (int)Math.Round(3 * e.Graphics.DpiX / 96.0)
                : (int)Math.Round(6 * e.Graphics.DpiX / 96.0);
            int x = e.ImageRectangle.X + inset + (e.ImageRectangle.Width - e.Image.Width) / 2;
            int y = content.Top + (content.Height - e.Image.Height) / 2 + lift;
            bool keepColor = (tag == "header" || tag == "status");
            if (!e.Item.Enabled && !keepColor)
            {
                ControlPaint.DrawImageDisabled(e.Graphics, e.Image, x, y, Bg);
            }
            else
            {
                e.Graphics.DrawImage(e.Image, new Rectangle(x, y, e.Image.Width, e.Image.Height));
            }
        }
    }
}
