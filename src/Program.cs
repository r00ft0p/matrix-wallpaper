using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace MatrixWallpaper
{
    public static class Program
    {
        private const string MutexName = "Global\\Andre_MatrixWallpaper_SingleInstance_v1";
        public const string StopEventName = "Global\\Andre_MatrixWallpaper_StopSignal_v1";

        [STAThread]
        public static int Main(string[] args)
        {
            DesktopHost.EnablePerMonitorDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool windowed = false;
            bool replaceExisting = false;
            bool stopOnly = false;
            string snapshotPath = null;
            int snapWidth = 0;
            int snapHeight = 0;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--windowed" || a == "-w")
                {
                    windowed = true;
                }
                else if (a == "--replace" || a == "-r")
                {
                    replaceExisting = true;
                }
                else if (a == "--stop" || a == "--exit")
                {
                    stopOnly = true;
                }
                else if ((a == "--snapshot" || a == "-s") && i + 1 < args.Length)
                {
                    snapshotPath = args[++i];
                }
                else if (a == "--size" && i + 2 < args.Length)
                {
                    int.TryParse(args[++i], out snapWidth);
                    int.TryParse(args[++i], out snapHeight);
                }
            }

            if (stopOnly)
            {
                StopOtherInstances();
                return 0;
            }

            WallpaperConfig config = WallpaperConfig.Load();

            // Offline snapshot mode for fast visual inspection & verification
            if (!string.IsNullOrEmpty(snapshotPath))
            {
                return RenderSnapshot(config, snapshotPath, snapWidth, snapHeight);
            }

            if (replaceExisting)
            {
                StopOtherInstances();
            }

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // Another instance is already running
                    return 0;
                }

                using (var stopEvent = new EventWaitHandle(false, EventResetMode.AutoReset, StopEventName))
                using (var form = new WallpaperForm(config, windowed, stopEvent))
                {
                    Application.Run(form);
                }
            }

            return 0;
        }

        private static void StopOtherInstances()
        {
            // First try graceful shutdown via named event so the original wallpaper is restored cleanly
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(StopEventName))
                {
                    ev.Set();
                }
            }
            catch
            {
                // No existing event open
            }

            int myPid = Process.GetCurrentProcess().Id;
            string myName = Process.GetCurrentProcess().ProcessName;
            Process[] procs = Process.GetProcessesByName(myName);
            for (int i = 0; i < procs.Length; i++)
            {
                if (procs[i].Id == myPid) continue;
                try
                {
                    if (!procs[i].WaitForExit(1800))
                        procs[i].Kill();
                }
                catch { }
            }
            Thread.Sleep(200);
        }

        private static int RenderSnapshot(WallpaperConfig config, string outPath, int reqW, int reqH)
        {
            Rectangle screen = SystemInformation.VirtualScreen;
            int w = reqW > 0 ? reqW : screen.Width;
            int h = reqH > 0 ? reqH : screen.Height;

            var sw = Stopwatch.StartNew();
            var bgAtlas = new GlyphAtlas(15, 19, 13.5f, false, 4, 4, 0.44, true, config.Charset, config.Theme);
            var fgAtlas = new GlyphAtlas(24, 28, 23.0f, true, 7, 7, 1.0, false, config.Charset, config.Theme);
            long atlasMs = sw.ElapsedMilliseconds;

            var sim = new MatrixSimulation(w, h, 15, 19, bgAtlas.GlyphCount, 24, 28, fgAtlas.GlyphCount, config);
            using (var renderer = new MatrixRenderer(w, h, config))
            {
                // Benchmark 30 frames of live simulation + rendering
                sw.Restart();
                for (int i = 0; i < 30; i++)
                {
                    sim.Update(1.0f / 45.0f, config, -1000, -1000);
                    renderer.Render(sim, bgAtlas, fgAtlas, config);
                }
                double avgFrameMs = sw.Elapsed.TotalMilliseconds / 30.0;

                renderer.SaveSnapshotPng(outPath);
                Console.WriteLine(string.Format(
                    "Snapshot saved: {0} ({1}x{2}) | Atlas build: {3} ms | Avg frame render: {4:0.00} ms",
                    outPath, w, h, atlasMs, avgFrameMs));
            }

            return 0;
        }
    }
}
