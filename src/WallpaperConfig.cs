using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MatrixWallpaper
{
    public enum CharsetMode
    {
        MatrixMix = 0,
        LettersAndDigits = 1,
        ClassicKatakana = 2
    }

    public enum ColorTheme
    {
        GreenAndMagenta = 0,
        CyanAndMagenta = 1,
        ClassicGreen = 2
    }

    public class WallpaperConfig
    {
        public int TargetFps { get; set; }
        public double SpeedMultiplier { get; set; }
        public double DensityMultiplier { get; set; }
        public double MagentaChance { get; set; }
        public double MagentaGlitchChance { get; set; }
        public bool EnableParallax { get; set; }
        public bool EnableScanlines { get; set; }
        public bool PauseOnFullscreen { get; set; }
        public bool InteractiveMouseGlow { get; set; }
        public CharsetMode Charset { get; set; }
        public ColorTheme Theme { get; set; }

        public WallpaperConfig()
        {
            TargetFps = 45;
            SpeedMultiplier = 1.0;
            DensityMultiplier = 1.0;
            MagentaChance = 0.20;
            MagentaGlitchChance = 0.045;
            EnableParallax = true;
            EnableScanlines = true;
            PauseOnFullscreen = true;
            InteractiveMouseGlow = true;
            Charset = CharsetMode.MatrixMix;
            Theme = ColorTheme.GreenAndMagenta;
        }

        public static string GetConfigPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(baseDir, "config.ini");
        }

        public static WallpaperConfig Load()
        {
            var cfg = new WallpaperConfig();
            string path = GetConfigPath();
            if (!File.Exists(path))
            {
                return cfg;
            }

            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                        continue;

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    int intVal;
                    double dblVal;
                    bool boolVal;

                    if (key == "TargetFps" && int.TryParse(val, out intVal))
                        cfg.TargetFps = Math.Max(15, Math.Min(75, intVal));
                    else if (key == "SpeedMultiplier" && double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dblVal))
                        cfg.SpeedMultiplier = Math.Max(0.3, Math.Min(3.0, dblVal));
                    else if (key == "DensityMultiplier" && double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dblVal))
                        cfg.DensityMultiplier = Math.Max(0.4, Math.Min(2.0, dblVal));
                    else if (key == "MagentaChance" && double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dblVal))
                        cfg.MagentaChance = Math.Max(0.0, Math.Min(0.8, dblVal));
                    else if (key == "MagentaGlitchChance" && double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dblVal))
                        cfg.MagentaGlitchChance = Math.Max(0.0, Math.Min(0.3, dblVal));
                    else if (key == "EnableParallax" && bool.TryParse(val, out boolVal))
                        cfg.EnableParallax = boolVal;
                    else if (key == "EnableScanlines" && bool.TryParse(val, out boolVal))
                        cfg.EnableScanlines = boolVal;
                    else if (key == "PauseOnFullscreen" && bool.TryParse(val, out boolVal))
                        cfg.PauseOnFullscreen = boolVal;
                    else if (key == "InteractiveMouseGlow" && bool.TryParse(val, out boolVal))
                        cfg.InteractiveMouseGlow = boolVal;
                    else if (key == "Charset" && int.TryParse(val, out intVal) && Enum.IsDefined(typeof(CharsetMode), intVal))
                        cfg.Charset = (CharsetMode)intVal;
                    else if (key == "Theme" && int.TryParse(val, out intVal) && Enum.IsDefined(typeof(ColorTheme), intVal))
                        cfg.Theme = (ColorTheme)intVal;
                }
            }
            catch
            {
                // Fall back to defaults if config is unreadable
            }

            return cfg;
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                sb.AppendLine("# Matrix Wallpaper Configuration");
                sb.AppendLine("TargetFps=" + TargetFps.ToString(inv));
                sb.AppendLine("SpeedMultiplier=" + SpeedMultiplier.ToString("0.###", inv));
                sb.AppendLine("DensityMultiplier=" + DensityMultiplier.ToString("0.###", inv));
                sb.AppendLine("MagentaChance=" + MagentaChance.ToString("0.###", inv));
                sb.AppendLine("MagentaGlitchChance=" + MagentaGlitchChance.ToString("0.###", inv));
                sb.AppendLine("EnableParallax=" + EnableParallax.ToString());
                sb.AppendLine("EnableScanlines=" + EnableScanlines.ToString());
                sb.AppendLine("PauseOnFullscreen=" + PauseOnFullscreen.ToString());
                sb.AppendLine("InteractiveMouseGlow=" + InteractiveMouseGlow.ToString());
                sb.AppendLine("Charset=" + ((int)Charset).ToString(inv));
                sb.AppendLine("Theme=" + ((int)Theme).ToString(inv));

                File.WriteAllText(GetConfigPath(), sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Ignore save failures
            }
        }
    }
}
