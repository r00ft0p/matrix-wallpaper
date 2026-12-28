using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MatrixWallpaperInstaller
{
    public sealed class InstallOptions
    {
        public string InstallDir;
        public bool StartWithWindows;
        public bool CreateStartMenu;
        public bool CreateDesktopShortcut;
        public bool LaunchAfterInstall;
        public bool RegisterUninstall;
        public bool Silent;
        public bool Uninstall;
        public string PreviewPngPath;

        public InstallOptions()
        {
            InstallDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MatrixWallpaper");
            StartWithWindows = true;
            CreateStartMenu = true;
            CreateDesktopShortcut = false;
            LaunchAfterInstall = true;
            RegisterUninstall = true;
            Silent = false;
            Uninstall = false;
            PreviewPngPath = null;
        }
    }

    public static class InstallEngine
    {
        public const string AppDisplayName = "Matrix Rain Desktop Wallpaper";
        public const string AppVersion = "1.0.0";
        public const string Publisher = "Matrix Rain Wallpaper";
        public const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MatrixWallpaper";
        public const string StartupRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string StartupValueName = "MatrixWallpaper";
        public const string StartMenuFolderName = "Matrix Rain Wallpaper";
        public const string PayloadResourceName = "MatrixWallpaper.exe";
        private const string StopEventName = "Global\\Andre_MatrixWallpaper_StopSignal_v1";

        public static void StopRunningWallpaper()
        {
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(StopEventName))
                {
                    ev.Set();
                }
            }
            catch
            {
                // Not running or no event open
            }

            Process[] procs = Process.GetProcessesByName("MatrixWallpaper");
            for (int i = 0; i < procs.Length; i++)
            {
                try
                {
                    if (!procs[i].WaitForExit(2000))
                    {
                        procs[i].Kill();
                        procs[i].WaitForExit(1000);
                    }
                }
                catch { }
            }
            Thread.Sleep(250);
        }

        public static void PerformInstall(InstallOptions opts)
        {
            StopRunningWallpaper();

            Directory.CreateDirectory(opts.InstallDir);

            string targetExe = Path.Combine(opts.InstallDir, "MatrixWallpaper.exe");
            string uninstallerExe = Path.Combine(opts.InstallDir, "Uninstall.exe");

            // 1) Extract embedded MatrixWallpaper.exe payload
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream res = asm.GetManifestResourceStream(PayloadResourceName))
            {
                if (res == null)
                    throw new InvalidOperationException("Embedded wallpaper payload was not found inside installer.");

                using (FileStream fs = File.Create(targetExe))
                {
                    res.CopyTo(fs);
                }
            }

            // 2) Copy installer itself as Uninstall.exe for Windows Apps & Features
            string selfPath = Application.ExecutablePath;
            if (!string.Equals(Path.GetFullPath(selfPath), Path.GetFullPath(uninstallerExe), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfPath, uninstallerExe, true);
            }

            // 3) Create Start Menu shortcuts
            if (opts.CreateStartMenu)
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    StartMenuFolderName);
                Directory.CreateDirectory(startMenuDir);

                CreateShortcut(
                    Path.Combine(startMenuDir, "Matrix Rain Wallpaper.lnk"),
                    targetExe,
                    "--replace",
                    opts.InstallDir,
                    "Launch Matrix Rain animated desktop wallpaper (Green & Magenta)");

                CreateShortcut(
                    Path.Combine(startMenuDir, "Stop Matrix Wallpaper.lnk"),
                    targetExe,
                    "--stop",
                    opts.InstallDir,
                    "Stop Matrix Rain wallpaper and restore your standard Windows background");

                CreateShortcut(
                    Path.Combine(startMenuDir, "Uninstall Matrix Rain Wallpaper.lnk"),
                    uninstallerExe,
                    "--uninstall",
                    opts.InstallDir,
                    "Uninstall Matrix Rain Desktop Wallpaper");
            }

            // 4) Optional Desktop shortcut
            if (opts.CreateDesktopShortcut)
            {
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                CreateShortcut(
                    Path.Combine(desktopDir, "Matrix Rain Wallpaper.lnk"),
                    targetExe,
                    "--replace",
                    opts.InstallDir,
                    "Launch Matrix Rain animated desktop wallpaper");
            }

            // 5) Optional Start with Windows
            using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(StartupRegKey))
            {
                if (runKey != null)
                {
                    if (opts.StartWithWindows)
                        runKey.SetValue(StartupValueName, "\"" + targetExe + "\"");
                    else
                        runKey.DeleteValue(StartupValueName, false);
                }
            }

            // 6) Register uninstaller in Windows Settings -> Installed Apps (HKCU, no Admin needed)
            if (opts.RegisterUninstall)
            {
                using (RegistryKey uKey = Registry.CurrentUser.CreateSubKey(UninstallRegKey))
                {
                    if (uKey != null)
                    {
                        uKey.SetValue("DisplayName", AppDisplayName);
                        uKey.SetValue("DisplayVersion", AppVersion);
                        uKey.SetValue("Publisher", Publisher);
                        uKey.SetValue("DisplayIcon", targetExe + ",0");
                        uKey.SetValue("InstallLocation", opts.InstallDir);
                        uKey.SetValue("UninstallString", "\"" + uninstallerExe + "\" --uninstall");
                        uKey.SetValue("QuietUninstallString", "\"" + uninstallerExe + "\" --uninstall --silent");
                        uKey.SetValue("EstimatedSize", 180, RegistryValueKind.DWord);
                        uKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        uKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    }
                }
            }

            // 7) Launch wallpaper right away
            if (opts.LaunchAfterInstall)
            {
                var psi = new ProcessStartInfo();
                psi.FileName = targetExe;
                psi.Arguments = "--replace";
                psi.WorkingDirectory = opts.InstallDir;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
        }

        public static void PerformUninstall(InstallOptions opts)
        {
            StopRunningWallpaper();

            // Resolve install directory from registry if not explicitly overridden
            string installDir = opts.InstallDir;
            try
            {
                using (RegistryKey uKey = Registry.CurrentUser.OpenSubKey(UninstallRegKey, false))
                {
                    if (uKey != null)
                    {
                        string regDir = uKey.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(regDir) && string.Equals(
                            opts.InstallDir,
                            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MatrixWallpaper"),
                            StringComparison.OrdinalIgnoreCase))
                        {
                            installDir = regDir;
                        }
                    }
                }
            }
            catch { }

            // 1) Remove Windows startup entry
            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(StartupRegKey, true))
                {
                    if (runKey != null)
                        runKey.DeleteValue(StartupValueName, false);
                }
            }
            catch { }

            // 2) Remove Start Menu folder
            try
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    StartMenuFolderName);
                if (Directory.Exists(startMenuDir))
                    Directory.Delete(startMenuDir, true);
            }
            catch { }

            // 3) Remove Desktop shortcut
            try
            {
                string desktopShortcut = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "Matrix Rain Wallpaper.lnk");
                if (File.Exists(desktopShortcut))
                    File.Delete(desktopShortcut);
            }
            catch { }

            // 4) Remove Installed Apps registry key
            if (opts.RegisterUninstall)
            {
                try
                {
                    Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false);
                }
                catch { }
            }

            // 5) Delete installed payload & config
            string selfFull = Path.GetFullPath(Application.ExecutablePath);
            if (Directory.Exists(installDir))
            {
                TryDeleteFile(Path.Combine(installDir, "MatrixWallpaper.exe"));
                TryDeleteFile(Path.Combine(installDir, "config.ini"));

                bool runningFromInstallDir = selfFull.StartsWith(
                    Path.GetFullPath(installDir), StringComparison.OrdinalIgnoreCase);

                if (runningFromInstallDir)
                {
                    // Schedule silent cleanup of Uninstall.exe and folder after we exit
                    ScheduleSelfCleanup(installDir);
                }
                else
                {
                    TryDeleteFile(Path.Combine(installDir, "Uninstall.exe"));
                    try { Directory.Delete(installDir, true); } catch { }
                }
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch { }
        }

        private static void ScheduleSelfCleanup(string dirPath)
        {
            try
            {
                string safeDir = dirPath.Replace("\"", "");
                var psi = new ProcessStartInfo();
                psi.FileName = "cmd.exe";
                psi.Arguments = "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + safeDir + "\"";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch { }
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string arguments, string workingDir, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;

            object shell = Activator.CreateInstance(shellType);
            try
            {
                object shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });

                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);

                Marshal.ReleaseComObject(shortcut);
            }
            finally
            {
                Marshal.ReleaseComObject(shell);
            }
        }
    }

    public sealed class MatrixBannerPanel : Panel
    {
        public MatrixBannerPanel()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(4, 10, 8);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            Rectangle rc = ClientRectangle;
            using (var bg = new LinearGradientBrush(rc, Color.FromArgb(4, 14, 10), Color.FromArgb(14, 4, 16), 15f))
            {
                g.FillRectangle(bg, rc);
            }

            // Decorative subtle Matrix falling columns behind title
            var rng = new Random(4207);
            const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789:*+";
            using (var rainFont = new Font("Consolas", 11f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                for (int col = 0; col < rc.Width; col += 16)
                {
                    bool isMagenta = (rng.NextDouble() < 0.24);
                    int len = 3 + rng.Next(6);
                    int yStart = rng.Next(rc.Height - 10);

                    for (int step = 0; step < len; step++)
                    {
                        int y = yStart - step * 12;
                        if (y < -12 || y > rc.Height) continue;
                        int alpha = Math.Max(18, 125 - step * 20);
                        Color c = (step == 0)
                            ? (isMagenta ? Color.FromArgb(170, 255, 190, 245) : Color.FromArgb(170, 200, 255, 220))
                            : (isMagenta ? Color.FromArgb(alpha, 255, 32, 215) : Color.FromArgb(alpha, 0, 240, 85));

                        using (var br = new SolidBrush(c))
                        {
                            char ch = chars[rng.Next(chars.Length)];
                            g.DrawString(ch.ToString(), rainFont, br, col, y);
                        }
                    }
                }
            }

            // Dark readability scrim on the left where the title sits
            using (var scrim = new LinearGradientBrush(
                new Rectangle(0, 0, rc.Width, rc.Height),
                Color.FromArgb(220, 4, 10, 8),
                Color.FromArgb(40, 4, 10, 8),
                0f))
            {
                g.FillRectangle(scrim, rc);
            }

            // Bottom neon green-to-magenta accent bar
            using (var accent = new LinearGradientBrush(
                new Rectangle(0, rc.Height - 3, rc.Width, 3),
                Color.FromArgb(0, 255, 95),
                Color.FromArgb(255, 30, 218),
                0f))
            {
                g.FillRectangle(accent, 0, rc.Height - 3, rc.Width, 3);
            }

            // Title & subtitle
            using (var titleFont = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Point))
            using (var subFont = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point))
            using (var titleBrush = new SolidBrush(Color.FromArgb(232, 255, 240)))
            using (var subBrush = new SolidBrush(Color.FromArgb(165, 215, 190)))
            {
                g.DrawString("Matrix Rain Wallpaper", titleFont, titleBrush, 24, 24);
                g.DrawString("Animated Falling Green & Magenta Letters   |   v" + InstallEngine.AppVersion, subFont, subBrush, 26, 58);
            }
        }
    }

    public sealed class InstallerForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly InstallOptions _options;
        private CheckBox _chkStartup;
        private CheckBox _chkStartMenu;
        private CheckBox _chkDesktop;
        private CheckBox _chkLaunch;
        private Label _lblStatus;
        private Button _btnPrimary;
        private Button _btnCancel;
        private bool _completed;

        public InstallerForm(InstallOptions options)
        {
            _options = options;

            Text = options.Uninstall
                ? "Uninstall Matrix Rain Wallpaper"
                : "Matrix Rain Wallpaper Setup";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(12, 16, 15);
            ForeColor = Color.FromArgb(228, 242, 234);
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            ClientSize = new Size(490, options.Uninstall ? 275 : 375);

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }

            BuildUi();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
                DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
            }
            catch { }
        }

        private void BuildUi()
        {
            var banner = new MatrixBannerPanel();
            banner.SetBounds(0, 0, ClientSize.Width, 94);
            Controls.Add(banner);

            int y = 112;

            if (_options.Uninstall)
            {
                var lblMsg = new Label();
                lblMsg.SetBounds(26, y, 438, 62);
                lblMsg.ForeColor = Color.FromArgb(215, 232, 222);
                lblMsg.Text =
                    "This will cleanly stop Matrix Rain Wallpaper, restore your standard Windows desktop " +
                    "background, and remove all installed files, shortcuts, and startup settings.";
                Controls.Add(lblMsg);
                y += 74;
            }
            else
            {
                var lblDestTitle = new Label();
                lblDestTitle.SetBounds(26, y, 438, 20);
                lblDestTitle.ForeColor = Color.FromArgb(135, 175, 155);
                lblDestTitle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                lblDestTitle.Text = "INSTALL LOCATION (NO ADMIN RIGHTS REQUIRED)";
                Controls.Add(lblDestTitle);
                y += 22;

                var lblPath = new Label();
                lblPath.SetBounds(26, y, 438, 26);
                lblPath.BackColor = Color.FromArgb(20, 27, 25);
                lblPath.ForeColor = Color.FromArgb(170, 245, 200);
                lblPath.Font = new Font("Consolas", 9.0f, FontStyle.Regular);
                lblPath.TextAlign = ContentAlignment.MiddleLeft;
                lblPath.Padding = new Padding(8, 0, 8, 0);
                lblPath.Text = _options.InstallDir;
                Controls.Add(lblPath);
                y += 40;

                _chkStartup = CreateOptionCheck("Start automatically when Windows starts", _options.StartWithWindows, 28, y);
                y += 28;
                _chkStartMenu = CreateOptionCheck("Create Start Menu shortcuts (Start, Stop, Uninstall)", _options.CreateStartMenu, 28, y);
                y += 28;
                _chkDesktop = CreateOptionCheck("Create a Desktop shortcut", _options.CreateDesktopShortcut, 28, y);
                y += 28;
                _chkLaunch = CreateOptionCheck("Launch Matrix Rain Wallpaper right after install", _options.LaunchAfterInstall, 28, y);
                y += 38;
            }

            _lblStatus = new Label();
            _lblStatus.UseMnemonic = false;
            _lblStatus.SetBounds(26, y, 438, 24);
            _lblStatus.ForeColor = Color.FromArgb(255, 120, 235);
            _lblStatus.Text = _options.Uninstall
                ? "Ready to uninstall."
                : "Ready to install. Works on Windows 10 & Windows 11.";
            Controls.Add(_lblStatus);

            int btnY = ClientSize.Height - 54;

            _btnPrimary = new Button();
            _btnPrimary.SetBounds(ClientSize.Width - 246, btnY, 124, 34);
            _btnPrimary.FlatStyle = FlatStyle.Flat;
            _btnPrimary.FlatAppearance.BorderColor = _options.Uninstall
                ? Color.FromArgb(255, 60, 215)
                : Color.FromArgb(0, 245, 95);
            _btnPrimary.FlatAppearance.BorderSize = 1;
            _btnPrimary.BackColor = _options.Uninstall
                ? Color.FromArgb(150, 18, 128)
                : Color.FromArgb(12, 138, 56);
            _btnPrimary.ForeColor = Color.White;
            _btnPrimary.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _btnPrimary.Cursor = Cursors.Hand;
            _btnPrimary.Text = _options.Uninstall ? "Uninstall" : "Install";
            _btnPrimary.Click += OnPrimaryClick;
            Controls.Add(_btnPrimary);

            _btnCancel = new Button();
            _btnCancel.SetBounds(ClientSize.Width - 112, btnY, 86, 34);
            _btnCancel.FlatStyle = FlatStyle.Flat;
            _btnCancel.FlatAppearance.BorderColor = Color.FromArgb(62, 82, 74);
            _btnCancel.FlatAppearance.BorderSize = 1;
            _btnCancel.BackColor = Color.FromArgb(24, 32, 29);
            _btnCancel.ForeColor = Color.FromArgb(210, 224, 216);
            _btnCancel.Cursor = Cursors.Hand;
            _btnCancel.Text = "Cancel";
            _btnCancel.Click += delegate { Close(); };
            Controls.Add(_btnCancel);

            AcceptButton = _btnPrimary;
            CancelButton = _btnCancel;
        }

        private CheckBox CreateOptionCheck(string text, bool isChecked, int x, int y)
        {
            var cb = new CheckBox();
            cb.SetBounds(x, y, 434, 24);
            cb.Text = text;
            cb.Checked = isChecked;
            cb.ForeColor = Color.FromArgb(220, 238, 228);
            cb.BackColor = Color.Transparent;
            Controls.Add(cb);
            return cb;
        }

        private void OnPrimaryClick(object sender, EventArgs e)
        {
            if (_completed)
            {
                Close();
                return;
            }

            _btnPrimary.Enabled = false;
            _btnCancel.Enabled = false;

            try
            {
                if (_options.Uninstall)
                {
                    _lblStatus.ForeColor = Color.FromArgb(255, 130, 235);
                    _lblStatus.Text = "Stopping wallpaper and removing files...";
                    Application.DoEvents();

                    InstallEngine.PerformUninstall(_options);

                    _lblStatus.ForeColor = Color.FromArgb(80, 255, 145);
                    _lblStatus.Text = "Uninstalled cleanly. Your original wallpaper has been restored.";
                }
                else
                {
                    _options.StartWithWindows = _chkStartup.Checked;
                    _options.CreateStartMenu = _chkStartMenu.Checked;
                    _options.CreateDesktopShortcut = _chkDesktop.Checked;
                    _options.LaunchAfterInstall = _chkLaunch.Checked;

                    _lblStatus.ForeColor = Color.FromArgb(120, 255, 175);
                    _lblStatus.Text = "Installing Matrix Rain Wallpaper...";
                    Application.DoEvents();

                    InstallEngine.PerformInstall(_options);

                    _lblStatus.ForeColor = Color.FromArgb(80, 255, 145);
                    _lblStatus.Text = "Installed! Right-click the 'M' tray icon to customize settings.";
                }

                _completed = true;
                _btnPrimary.Text = "Finish";
                _btnPrimary.Enabled = true;
                _btnCancel.Visible = false;
                _btnPrimary.Left = ClientSize.Width - _btnPrimary.Width - 26;
            }
            catch (Exception ex)
            {
                _lblStatus.ForeColor = Color.FromArgb(255, 110, 110);
                _lblStatus.Text = "Error: " + ex.Message;
                _btnPrimary.Enabled = true;
                _btnCancel.Enabled = true;
            }
        }
    }

    public static class InstallerProgram
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        public static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var opts = new InstallOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--uninstall" || a == "/uninstall") opts.Uninstall = true;
                else if (a == "--silent" || a == "/s" || a == "/silent") opts.Silent = true;
                else if (a == "--no-startup") opts.StartWithWindows = false;
                else if (a == "--no-startmenu") opts.CreateStartMenu = false;
                else if (a == "--desktop") opts.CreateDesktopShortcut = true;
                else if (a == "--no-launch") opts.LaunchAfterInstall = false;
                else if (a == "--no-uninstall-reg") opts.RegisterUninstall = false;
                else if (a == "--dir" && i + 1 < args.Length) opts.InstallDir = args[++i];
                else if (a == "--preview-ui" && i + 1 < args.Length) opts.PreviewPngPath = args[++i];
            }

            if (!string.IsNullOrEmpty(opts.PreviewPngPath))
            {
                using (var form = new InstallerForm(opts))
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-3000, -3000);
                    form.Show();
                    form.Refresh();
                    Application.DoEvents();
                    using (var bmp = new Bitmap(form.Width, form.Height, PixelFormat.Format32bppArgb))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(opts.PreviewPngPath, ImageFormat.Png);
                    }
                    form.Close();
                }
                return 0;
            }

            if (opts.Silent)
            {
                try
                {
                    if (opts.Uninstall)
                        InstallEngine.PerformUninstall(opts);
                    else
                        InstallEngine.PerformInstall(opts);
                    return 0;
                }
                catch
                {
                    return 1;
                }
            }

            using (var form = new InstallerForm(opts))
            {
                Application.Run(form);
            }
            return 0;
        }
    }
}
