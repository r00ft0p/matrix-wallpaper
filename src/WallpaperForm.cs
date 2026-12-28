using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MatrixWallpaper
{
    public sealed class WallpaperForm : Form
    {
        private const int WM_ERASEBKGND = 0x0014;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hWndDC);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private readonly bool _windowedPreview;
        private readonly WallpaperConfig _config;
        private readonly EventWaitHandle _stopEvent;
        private IntPtr _workerW;
        private Rectangle _bounds;

        private GlyphAtlas _bgAtlas;
        private GlyphAtlas _fgAtlas;
        private MatrixSimulation _simulation;
        private MatrixRenderer _renderer;

        private readonly System.Windows.Forms.Timer _frameTimer;
        private readonly Stopwatch _clock;
        private double _lastTickSec;
        private double _lastFullscreenCheckSec;
        private bool _userPaused;
        private bool _autoPaused;
        private bool _sessionLocked;
        private bool _isExiting;

        private NotifyIcon _trayIcon;
        private Icon _appIcon;
        private ToolStripMenuItem _pauseMenuItem;
        private ToolStripMenuItem _startupMenuItem;

        public WallpaperForm(WallpaperConfig config, bool windowedPreview, EventWaitHandle stopEvent)
        {
            _config = config;
            _windowedPreview = windowedPreview;
            _stopEvent = stopEvent;

            SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            DoubleBuffered = false; // We manage our own native GDI DIBSection backbuffer

            Text = "Matrix Rain Desktop Wallpaper";
            BackColor = Color.Black;
            StartPosition = FormStartPosition.Manual;

            if (_windowedPreview)
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                ShowInTaskbar = true;
                _bounds = new Rectangle(100, 100, 1600, 900);
                Bounds = _bounds;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                _bounds = SystemInformation.VirtualScreen;
                Bounds = _bounds;
            }

            _appIcon = CreateMatrixIcon();
            Icon = _appIcon;

            BuildTrayMenu();
            InitializeEngine(_bounds.Width, _bounds.Height);

            _clock = Stopwatch.StartNew();
            _lastTickSec = 0.0;
            _lastFullscreenCheckSec = 0.0;

            _frameTimer = new System.Windows.Forms.Timer();
            UpdateTimerInterval();
            _frameTimer.Tick += OnFrameTick;

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                if (!_windowedPreview)
                {
                    cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                }
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return !_windowedPreview; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            if (!_windowedPreview)
            {
                _workerW = DesktopHost.AttachToDesktop(Handle, _bounds);
            }

            // Paint the first pre-warmed frame immediately
            if (_renderer != null)
            {
                IntPtr hdc = GetDC(Handle);
                if (hdc != IntPtr.Zero)
                {
                    try { _renderer.PresentToHdc(hdc); }
                    finally { ReleaseDC(Handle, hdc); }
                }
            }

            _lastTickSec = _clock.Elapsed.TotalSeconds;
            _frameTimer.Start();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_ERASEBKGND)
            {
                m.Result = new IntPtr(1);
                return;
            }

            if (m.Msg == WM_DISPLAYCHANGE && !_windowedPreview)
            {
                ReattachToDesktop();
            }

            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_renderer != null)
            {
                IntPtr hdc = e.Graphics.GetHdc();
                try
                {
                    _renderer.PresentToHdc(hdc);
                }
                finally
                {
                    e.Graphics.ReleaseHdc(hdc);
                }
            }
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (_windowedPreview && ClientSize.Width > 64 && ClientSize.Height > 64)
            {
                InitializeEngine(ClientSize.Width, ClientSize.Height);
            }
        }

        private void InitializeEngine(int width, int height)
        {
            if (_renderer != null)
            {
                _renderer.Dispose();
                _renderer = null;
            }

            // Crisp bold sizing tuned for 1080p, 1440p, 3440x1440 ultrawide, and 4K
            int fgCellW = 24;
            int fgCellH = 28;
            float fgFont = 23.0f;

            int bgCellW = 15;
            int bgCellH = 19;
            float bgFont = 13.5f;

            _bgAtlas = new GlyphAtlas(
                bgCellW, bgCellH, bgFont, false, 4, 4, 0.44, true, _config.Charset, _config.Theme);

            _fgAtlas = new GlyphAtlas(
                fgCellW, fgCellH, fgFont, true, 7, 7, 1.0, false, _config.Charset, _config.Theme);

            _simulation = new MatrixSimulation(
                width, height,
                bgCellW, bgCellH, _bgAtlas.GlyphCount,
                fgCellW, fgCellH, _fgAtlas.GlyphCount,
                _config);

            _renderer = new MatrixRenderer(width, height, _config);
            _renderer.Render(_simulation, _bgAtlas, _fgAtlas, _config);
        }

        private void RebuildAtlasesOnly()
        {
            int fgCellW = 24, fgCellH = 28;
            int bgCellW = 15, bgCellH = 19;

            _bgAtlas = new GlyphAtlas(
                bgCellW, bgCellH, 13.5f, false, 4, 4, 0.44, true, _config.Charset, _config.Theme);
            _fgAtlas = new GlyphAtlas(
                fgCellW, fgCellH, 23.0f, true, 7, 7, 1.0, false, _config.Charset, _config.Theme);

            // Re-seed simulation so glyph indices stay strictly within the new charset bounds
            int w = _renderer != null ? _renderer.Width : _bounds.Width;
            int h = _renderer != null ? _renderer.Height : _bounds.Height;
            _simulation = new MatrixSimulation(
                w, h,
                bgCellW, bgCellH, _bgAtlas.GlyphCount,
                fgCellW, fgCellH, _fgAtlas.GlyphCount,
                _config);
        }

        private void UpdateTimerInterval()
        {
            int fps = Math.Max(15, Math.Min(75, _config.TargetFps));
            _frameTimer.Interval = Math.Max(10, (int)Math.Round(1000.0 / fps));
        }

        private void OnFrameTick(object sender, EventArgs e)
        {
            if (_isExiting || _renderer == null || _simulation == null)
                return;

            // Check graceful remote stop signal (--stop / --replace)
            if (_stopEvent != null && _stopEvent.WaitOne(0))
            {
                CleanExit();
                return;
            }

            double nowSec = _clock.Elapsed.TotalSeconds;
            float dt = (float)(nowSec - _lastTickSec);
            _lastTickSec = nowSec;

            // Periodically check if a fullscreen app/game is covering the screen
            if (!_windowedPreview && _config.PauseOnFullscreen && (nowSec - _lastFullscreenCheckSec) >= 1.0)
            {
                _lastFullscreenCheckSec = nowSec;
                _autoPaused = DesktopHost.IsFullscreenAppActive(Handle);
            }
            else if (!_config.PauseOnFullscreen)
            {
                _autoPaused = false;
            }

            if (_userPaused || _autoPaused || _sessionLocked)
                return;

            // Optional subtle cursor shimmer when interacting on the desktop
            int mx = -1000;
            int my = -1000;
            if (_config.InteractiveMouseGlow)
            {
                if (_windowedPreview)
                {
                    Point pt = PointToClient(Cursor.Position);
                    if (pt.X >= 0 && pt.Y >= 0 && pt.X < Width && pt.Y < Height)
                    {
                        mx = pt.X;
                        my = pt.Y;
                    }
                }
                else if (DesktopHost.IsDesktopForeground())
                {
                    DesktopHost.POINT pt;
                    if (DesktopHost.GetCursorPos(out pt))
                    {
                        mx = pt.X - _bounds.Left;
                        my = pt.Y - _bounds.Top;
                    }
                }
            }

            _simulation.Update(dt, _config, mx, my);
            _renderer.Render(_simulation, _bgAtlas, _fgAtlas, _config);

            IntPtr hdc = GetDC(Handle);
            if (hdc != IntPtr.Zero)
            {
                try
                {
                    _renderer.PresentToHdc(hdc);
                }
                finally
                {
                    ReleaseDC(Handle, hdc);
                }
            }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (_windowedPreview || IsDisposed) return;
            BeginInvoke(new Action(ReattachToDesktop));
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock)
            {
                _sessionLocked = true;
            }
            else if (e.Reason == SessionSwitchReason.SessionUnlock)
            {
                _sessionLocked = false;
                _lastTickSec = _clock.Elapsed.TotalSeconds;
                if (!_windowedPreview && !IsDisposed)
                {
                    BeginInvoke(new Action(ReattachToDesktop));
                }
            }
        }

        private void ReattachToDesktop()
        {
            if (_isExiting || IsDisposed || _windowedPreview) return;

            Rectangle newBounds = SystemInformation.VirtualScreen;
            bool sizeChanged = (newBounds.Width != _bounds.Width || newBounds.Height != _bounds.Height);
            _bounds = newBounds;

            _workerW = DesktopHost.AttachToDesktop(Handle, _bounds);

            if (sizeChanged && _bounds.Width > 0 && _bounds.Height > 0)
            {
                InitializeEngine(_bounds.Width, _bounds.Height);
            }
        }

        private void BuildTrayMenu()
        {
            var menu = new ContextMenuStrip();

            var header = new ToolStripMenuItem("Matrix Rain Wallpaper");
            header.Enabled = false;
            menu.Items.Add(header);
            menu.Items.Add(new ToolStripSeparator());

            _pauseMenuItem = new ToolStripMenuItem("Pause Animation", null, delegate
            {
                _userPaused = !_userPaused;
                _pauseMenuItem.Checked = _userPaused;
                _pauseMenuItem.Text = _userPaused ? "Resume Animation" : "Pause Animation";
                _lastTickSec = _clock.Elapsed.TotalSeconds;
            });
            menu.Items.Add(_pauseMenuItem);
            menu.Items.Add(new ToolStripSeparator());

            // Magenta frequency submenu
            var magentaMenu = new ToolStripMenuItem("Magenta Letters");
            AddRadioOption(magentaMenu, "Subtle (10%)", Math.Abs(_config.MagentaChance - 0.10) < 0.03, delegate
            {
                _config.MagentaChance = 0.10;
                _config.MagentaGlitchChance = 0.025;
                _config.Save();
            });
            AddRadioOption(magentaMenu, "Balanced (20%)", Math.Abs(_config.MagentaChance - 0.20) < 0.05, delegate
            {
                _config.MagentaChance = 0.20;
                _config.MagentaGlitchChance = 0.045;
                _config.Save();
            });
            AddRadioOption(magentaMenu, "Vibrant (35%)", Math.Abs(_config.MagentaChance - 0.35) < 0.06, delegate
            {
                _config.MagentaChance = 0.35;
                _config.MagentaGlitchChance = 0.07;
                _config.Save();
            });
            AddRadioOption(magentaMenu, "50 / 50 Split", _config.MagentaChance >= 0.45, delegate
            {
                _config.MagentaChance = 0.50;
                _config.MagentaGlitchChance = 0.08;
                _config.Save();
            });
            menu.Items.Add(magentaMenu);

            // Speed submenu
            var speedMenu = new ToolStripMenuItem("Rain Speed");
            AddRadioOption(speedMenu, "Chill (0.65x)", _config.SpeedMultiplier < 0.8, delegate
            {
                _config.SpeedMultiplier = 0.65;
                _config.Save();
            });
            AddRadioOption(speedMenu, "Classic (1.0x)", _config.SpeedMultiplier >= 0.8 && _config.SpeedMultiplier <= 1.2, delegate
            {
                _config.SpeedMultiplier = 1.0;
                _config.Save();
            });
            AddRadioOption(speedMenu, "Fast (1.45x)", _config.SpeedMultiplier > 1.2 && _config.SpeedMultiplier <= 1.75, delegate
            {
                _config.SpeedMultiplier = 1.45;
                _config.Save();
            });
            AddRadioOption(speedMenu, "Hyper (2.0x)", _config.SpeedMultiplier > 1.75, delegate
            {
                _config.SpeedMultiplier = 2.0;
                _config.Save();
            });
            menu.Items.Add(speedMenu);

            // Density submenu
            var densityMenu = new ToolStripMenuItem("Rain Density");
            AddRadioOption(densityMenu, "Minimal", _config.DensityMultiplier < 0.8, delegate
            {
                _config.DensityMultiplier = 0.65;
                _config.Save();
            });
            AddRadioOption(densityMenu, "Balanced", _config.DensityMultiplier >= 0.8 && _config.DensityMultiplier <= 1.2, delegate
            {
                _config.DensityMultiplier = 1.0;
                _config.Save();
            });
            AddRadioOption(densityMenu, "Heavy Storm", _config.DensityMultiplier > 1.2, delegate
            {
                _config.DensityMultiplier = 1.5;
                _config.Save();
            });
            menu.Items.Add(densityMenu);

            // Character style submenu
            var charsetMenu = new ToolStripMenuItem("Character Style");
            AddRadioOption(charsetMenu, "Matrix Mix (Letters + Katakana)", _config.Charset == CharsetMode.MatrixMix, delegate
            {
                _config.Charset = CharsetMode.MatrixMix;
                _config.Save();
                RebuildAtlasesOnly();
            });
            AddRadioOption(charsetMenu, "Letters & Digits Only", _config.Charset == CharsetMode.LettersAndDigits, delegate
            {
                _config.Charset = CharsetMode.LettersAndDigits;
                _config.Save();
                RebuildAtlasesOnly();
            });
            AddRadioOption(charsetMenu, "Classic Katakana", _config.Charset == CharsetMode.ClassicKatakana, delegate
            {
                _config.Charset = CharsetMode.ClassicKatakana;
                _config.Save();
                RebuildAtlasesOnly();
            });
            menu.Items.Add(charsetMenu);

            // Color Theme submenu
            var themeMenu = new ToolStripMenuItem("Color Theme");
            AddRadioOption(themeMenu, "Matrix Green & Magenta", _config.Theme == ColorTheme.GreenAndMagenta, delegate
            {
                _config.Theme = ColorTheme.GreenAndMagenta;
                _config.Save();
                RebuildAtlasesOnly();
            });
            AddRadioOption(themeMenu, "Cyber Cyan & Magenta", _config.Theme == ColorTheme.CyanAndMagenta, delegate
            {
                _config.Theme = ColorTheme.CyanAndMagenta;
                _config.Save();
                RebuildAtlasesOnly();
            });
            AddRadioOption(themeMenu, "Classic Pure Green", _config.Theme == ColorTheme.ClassicGreen, delegate
            {
                _config.Theme = ColorTheme.ClassicGreen;
                _config.Save();
                RebuildAtlasesOnly();
            });
            menu.Items.Add(themeMenu);

            // FPS submenu
            var fpsMenu = new ToolStripMenuItem("Frame Rate");
            AddRadioOption(fpsMenu, "30 FPS (Ultra Low CPU)", _config.TargetFps <= 32, delegate
            {
                _config.TargetFps = 30;
                _config.Save();
                UpdateTimerInterval();
            });
            AddRadioOption(fpsMenu, "45 FPS (Smooth Default)", _config.TargetFps > 32 && _config.TargetFps <= 52, delegate
            {
                _config.TargetFps = 45;
                _config.Save();
                UpdateTimerInterval();
            });
            AddRadioOption(fpsMenu, "60 FPS (Silky)", _config.TargetFps > 52, delegate
            {
                _config.TargetFps = 60;
                _config.Save();
                UpdateTimerInterval();
            });
            menu.Items.Add(fpsMenu);

            menu.Items.Add(new ToolStripSeparator());

            // Visual toggles
            var parallaxItem = new ToolStripMenuItem("3D Parallax Depth Layer");
            parallaxItem.Checked = _config.EnableParallax;
            parallaxItem.Click += delegate
            {
                _config.EnableParallax = !_config.EnableParallax;
                parallaxItem.Checked = _config.EnableParallax;
                _config.Save();
            };
            menu.Items.Add(parallaxItem);

            var scanlineItem = new ToolStripMenuItem("Subtle CRT Scanlines");
            scanlineItem.Checked = _config.EnableScanlines;
            scanlineItem.Click += delegate
            {
                _config.EnableScanlines = !_config.EnableScanlines;
                scanlineItem.Checked = _config.EnableScanlines;
                _config.Save();
            };
            menu.Items.Add(scanlineItem);

            var mouseGlowItem = new ToolStripMenuItem("Subtle Cursor Glow on Desktop");
            mouseGlowItem.Checked = _config.InteractiveMouseGlow;
            mouseGlowItem.Click += delegate
            {
                _config.InteractiveMouseGlow = !_config.InteractiveMouseGlow;
                mouseGlowItem.Checked = _config.InteractiveMouseGlow;
                _config.Save();
            };
            menu.Items.Add(mouseGlowItem);

            var autoPauseItem = new ToolStripMenuItem("Auto-Pause in Fullscreen Apps");
            autoPauseItem.Checked = _config.PauseOnFullscreen;
            autoPauseItem.Click += delegate
            {
                _config.PauseOnFullscreen = !_config.PauseOnFullscreen;
                autoPauseItem.Checked = _config.PauseOnFullscreen;
                _config.Save();
            };
            menu.Items.Add(autoPauseItem);

            menu.Items.Add(new ToolStripSeparator());

            _startupMenuItem = new ToolStripMenuItem("Start with Windows");
            _startupMenuItem.Checked = DesktopHost.IsStartupEnabled();
            _startupMenuItem.Click += delegate
            {
                bool next = !DesktopHost.IsStartupEnabled();
                DesktopHost.SetStartupEnabled(next);
                _startupMenuItem.Checked = DesktopHost.IsStartupEnabled();
            };
            menu.Items.Add(_startupMenuItem);

            var exitItem = new ToolStripMenuItem("Exit & Restore Wallpaper", null, delegate
            {
                CleanExit();
            });
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _appIcon;
            _trayIcon.Text = "Matrix Rain Desktop Wallpaper";
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate
            {
                _userPaused = !_userPaused;
                _pauseMenuItem.Checked = _userPaused;
                _pauseMenuItem.Text = _userPaused ? "Resume Animation" : "Pause Animation";
                _lastTickSec = _clock.Elapsed.TotalSeconds;
            };
        }

        private static void AddRadioOption(ToolStripMenuItem parent, string label, bool isChecked, EventHandler onSelect)
        {
            var item = new ToolStripMenuItem(label);
            item.Checked = isChecked;
            item.Click += delegate(object s, EventArgs e)
            {
                for (int i = 0; i < parent.DropDownItems.Count; i++)
                {
                    var sibling = parent.DropDownItems[i] as ToolStripMenuItem;
                    if (sibling != null)
                        sibling.Checked = (sibling == item);
                }
                onSelect(s, e);
            };
            parent.DropDownItems.Add(item);
        }

        private static Icon CreateMatrixIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.FromArgb(4, 10, 8));

                using (var borderPen = new Pen(Color.FromArgb(0, 220, 75), 2.0f))
                {
                    g.DrawRectangle(borderPen, 1, 1, 29, 29);
                }

                // Small vertical matrix streams in green & magenta
                using (var font = new Font("Consolas", 16f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var greenBrush = new SolidBrush(Color.FromArgb(0, 255, 85)))
                using (var magentaBrush = new SolidBrush(Color.FromArgb(255, 40, 220)))
                {
                    g.DrawString("M", font, greenBrush, 3, 6);
                    g.FillRectangle(magentaBrush, 23, 5, 4, 4);
                    g.FillRectangle(magentaBrush, 23, 11, 4, 4);
                    g.FillRectangle(greenBrush, 23, 17, 4, 4);
                    g.FillRectangle(Brushes.White, 23, 23, 4, 4);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        public void CleanExit()
        {
            if (_isExiting) return;
            _isExiting = true;

            _frameTimer.Stop();

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            if (!_windowedPreview)
            {
                DesktopHost.DetachAndRestoreWallpaper(Handle, _workerW);
            }

            Close();
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_isExiting)
            {
                _isExiting = true;
                _frameTimer.Stop();

                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }

                if (!_windowedPreview)
                {
                    DesktopHost.DetachAndRestoreWallpaper(Handle, _workerW);
                }
            }

            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;

            if (_renderer != null)
            {
                _renderer.Dispose();
                _renderer = null;
            }

            base.OnFormClosing(e);
        }
    }
}
