using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace MatrixWallpaper
{
    public struct GlyphSprite
    {
        public uint[] Pixels; // Packed 0x00RRGGBB for additive blending
        public int Width;
        public int Height;
        public int OffsetX;   // Offset relative to cell top-left
        public int OffsetY;
    }

    public sealed class GlyphAtlas
    {
        public const int ShadeCount = 32; // 0 = off, 1..29 = fading trail, 30..31 = blazing head
        public const int PaletteCount = 2; // 0 = primary (Green/Cyan), 1 = accent (Magenta)

        public int CellWidth { get; private set; }
        public int CellHeight { get; private set; }
        public int SpriteWidth { get; private set; }
        public int SpriteHeight { get; private set; }
        public int PadX { get; private set; }
        public int PadY { get; private set; }
        public int GlyphCount { get; private set; }

        // Indexed by [palette * (ShadeCount * GlyphCount) + shade * GlyphCount + glyph]
        private readonly GlyphSprite[] _sprites;

        public GlyphAtlas(
            int cellWidth,
            int cellHeight,
            float fontSizePx,
            bool bold,
            int padX,
            int padY,
            double intensityScale,
            bool isBackgroundLayer,
            CharsetMode charsetMode,
            ColorTheme theme)
        {
            CellWidth = cellWidth;
            CellHeight = cellHeight;
            PadX = padX;
            PadY = padY;
            SpriteWidth = cellWidth + padX * 2;
            SpriteHeight = cellHeight + padY * 2;

            string latinFontName = PickFontFamily(new string[] { "Cascadia Mono", "Consolas", "Courier New", "MS Gothic" });
            string katakanaFontName = PickFontFamilyOrNull(new string[] { "MS Gothic", "Yu Gothic", "Yu Gothic UI", "Meiryo", "Malgun Gothic" });
            bool hasKatakanaFont = (katakanaFontName != null);
            if (!hasKatakanaFont)
            {
                katakanaFontName = latinFontName;
            }

            char[] glyphs = BuildGlyphSet(charsetMode, hasKatakanaFont);
            bool[] isKatakana = BuildKatakanaFlags(glyphs);
            GlyphCount = glyphs.Length;

            _sprites = new GlyphSprite[PaletteCount * ShadeCount * GlyphCount];

            // Pre-render each glyph's crisp alpha mask + dual-radius glow masks
            float[][] coreMasks = new float[GlyphCount][];
            float[][] innerGlowMasks = new float[GlyphCount][];
            float[][] outerGlowMasks = new float[GlyphCount][];

            FontStyle fontStyle = bold ? FontStyle.Bold : FontStyle.Regular;

            using (var latinFont = new Font(latinFontName, fontSizePx * 0.96f, fontStyle, GraphicsUnit.Pixel))
            using (var katakanaFont = new Font(katakanaFontName, fontSizePx * 1.06f, fontStyle, GraphicsUnit.Pixel))
            using (var bmp = new Bitmap(SpriteWidth, SpriteHeight, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;

                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                RectangleF drawRect = new RectangleF(0, 0, SpriteWidth, SpriteHeight);

                for (int gi = 0; gi < GlyphCount; gi++)
                {
                    g.Clear(Color.Black);
                    g.ResetTransform();

                    if (isKatakana[gi])
                    {
                        // Classic Matrix horizontally mirrored Katakana
                        g.TranslateTransform(SpriteWidth, 0);
                        g.ScaleTransform(-1.0f, 1.0f);
                        g.DrawString(glyphs[gi].ToString(), katakanaFont, Brushes.White, drawRect, sf);
                    }
                    else
                    {
                        g.DrawString(glyphs[gi].ToString(), latinFont, Brushes.White, drawRect, sf);
                    }

                    float[] core = ExtractMask(bmp);
                    coreMasks[gi] = core;
                }
            }

            // Compute dual-radius Gaussian glow masks in parallel
            float innerSigma = isBackgroundLayer ? 1.3f : 1.75f;
            float outerSigma = isBackgroundLayer ? 2.6f : 4.2f;

            Parallel.For(0, GlyphCount, delegate(int gi)
            {
                innerGlowMasks[gi] = GaussianBlur(coreMasks[gi], SpriteWidth, SpriteHeight, innerSigma);
                outerGlowMasks[gi] = GaussianBlur(coreMasks[gi], SpriteWidth, SpriteHeight, outerSigma);
            });

            // Bake shaded neon sprites in parallel across palettes & shades
            Parallel.For(0, PaletteCount * (ShadeCount - 1), delegate(int taskIdx)
            {
                int pal = taskIdx / (ShadeCount - 1);
                int shade = (taskIdx % (ShadeCount - 1)) + 1;

                Color coreColor;
                Color innerGlowColor;
                Color outerGlowColor;
                ComputePaletteColors(theme, pal, shade, isBackgroundLayer, intensityScale,
                    out coreColor, out innerGlowColor, out outerGlowColor);

                bool isHead = (shade >= ShadeCount - 2) && !isBackgroundLayer;
                float innerWeight = isHead ? 0.95f : (isBackgroundLayer ? 0.55f : 0.78f);
                float outerWeight = isHead ? 0.85f : (isBackgroundLayer ? 0.42f : 0.62f);

                for (int gi = 0; gi < GlyphCount; gi++)
                {
                    int idx = GetSpriteIndex(pal, shade, gi);
                    _sprites[idx] = BakeSprite(
                        coreMasks[gi],
                        innerGlowMasks[gi],
                        outerGlowMasks[gi],
                        coreColor,
                        innerGlowColor,
                        outerGlowColor,
                        innerWeight,
                        outerWeight);
                }
            });
        }

        public int GetSpriteIndex(int palette, int shade, int glyph)
        {
            return (palette * ShadeCount + shade) * GlyphCount + glyph;
        }

        public GlyphSprite GetSprite(int palette, int shade, int glyph)
        {
            return _sprites[(palette * ShadeCount + shade) * GlyphCount + glyph];
        }

        private static string PickFontFamilyOrNull(string[] candidates)
        {
            using (var installed = new InstalledFontCollection())
            {
                foreach (string candidate in candidates)
                {
                    for (int i = 0; i < installed.Families.Length; i++)
                    {
                        if (string.Equals(installed.Families[i].Name, candidate, StringComparison.OrdinalIgnoreCase))
                            return candidate;
                    }
                }
            }
            return null;
        }

        private static string PickFontFamily(string[] candidates)
        {
            string found = PickFontFamilyOrNull(candidates);
            return found != null ? found : FontFamily.GenericMonospace.Name;
        }

        private static char[] BuildGlyphSet(CharsetMode mode, bool hasKatakanaFont)
        {
            const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            const string digits = "0123456789";
            const string symbols = ":*+=<>";
            // Authentic half-width Japanese Katakana (U+FF66..U+FF9D)
            const string katakana =
                "\uFF66\uFF71\uFF72\uFF73\uFF74\uFF75\uFF76\uFF77\uFF78\uFF79\uFF7A\uFF7B\uFF7C\uFF7D\uFF7E\uFF7F" +
                "\uFF80\uFF81\uFF82\uFF83\uFF84\uFF85\uFF86\uFF87\uFF88\uFF89\uFF8A\uFF8B\uFF8C\uFF8D\uFF8E\uFF8F" +
                "\uFF90\uFF91\uFF92\uFF93\uFF94\uFF95\uFF96\uFF97\uFF98\uFF99\uFF9A\uFF9B\uFF9C\uFF9D";

            string combined;
            if (mode == CharsetMode.LettersAndDigits || !hasKatakanaFont)
            {
                combined = letters + digits + symbols;
            }
            else if (mode == CharsetMode.ClassicKatakana)
            {
                combined = katakana + digits + symbols;
            }
            else
            {
                // MatrixMix: crisp Latin letters + digits + classic Matrix Katakana
                combined = letters + digits + katakana.Substring(0, 30) + symbols;
            }

            return combined.ToCharArray();
        }

        private static bool[] BuildKatakanaFlags(char[] glyphs)
        {
            bool[] flags = new bool[glyphs.Length];
            for (int i = 0; i < glyphs.Length; i++)
            {
                flags[i] = (glyphs[i] >= '\uFF61' && glyphs[i] <= '\uFF9F');
            }
            return flags;
        }

        private static float[] ExtractMask(Bitmap bmp)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            float[] mask = new float[w * h];

            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] buf = new byte[data.Stride * h];
                Marshal.Copy(data.Scan0, buf, 0, buf.Length);

                for (int y = 0; y < h; y++)
                {
                    int rowOffset = y * data.Stride;
                    int dstRow = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        byte v = buf[rowOffset + x * 4 + 1];
                        mask[dstRow + x] = v / 255.0f;
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }

            return mask;
        }

        private static float[] GaussianBlur(float[] src, int w, int h, float sigma)
        {
            int radius = Math.Max(1, (int)Math.Ceiling(sigma * 2.4f));
            float[] kernel = new float[radius * 2 + 1];
            float sum = 0.0f;
            float inv2Sigma2 = 1.0f / (2.0f * sigma * sigma);

            for (int i = -radius; i <= radius; i++)
            {
                float k = (float)Math.Exp(-(i * i) * inv2Sigma2);
                kernel[i + radius] = k;
                sum += k;
            }
            for (int i = 0; i < kernel.Length; i++)
            {
                kernel[i] /= sum;
            }

            // Horizontal pass
            float[] tmp = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    float acc = 0.0f;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int sx = x + k;
                        if (sx >= 0 && sx < w)
                            acc += src[row + sx] * kernel[k + radius];
                    }
                    tmp[row + x] = acc;
                }
            }

            // Vertical pass
            float[] dst = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    float acc = 0.0f;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int sy = y + k;
                        if (sy >= 0 && sy < h)
                            acc += tmp[sy * w + x] * kernel[k + radius];
                    }
                    dst[row + x] = acc;
                }
            }

            return dst;
        }

        private static void ComputePaletteColors(
            ColorTheme theme,
            int palette,
            int shade,
            bool isBg,
            double intensityScale,
            out Color core,
            out Color innerGlow,
            out Color outerGlow)
        {
            double t = shade / (double)(ShadeCount - 1);
            bool isHead = (shade >= ShadeCount - 2) && !isBg;
            bool isMagenta = (palette == 1) && (theme != ColorTheme.ClassicGreen);
            bool isCyanPrimary = (palette == 0) && (theme == ColorTheme.CyanAndMagenta);

            // Luminous phosphor decay curve: stays vibrant longer near the head, fades gracefully to deep tail
            double curve = Math.Pow(t, 1.32) * intensityScale;
            double glowCurve = Math.Pow(t, 1.72) * intensityScale;

            double rCore, gCore, bCore;
            double rIn, gIn, bIn;
            double rOut, gOut, bOut;

            if (isMagenta)
            {
                // Electric Cyberpunk Magenta / Neon Orchid
                if (isHead)
                {
                    double headBoost = (shade == ShadeCount - 1) ? 1.0 : 0.72;
                    rCore = 255 * intensityScale;
                    gCore = Lerp(115, 236, headBoost) * intensityScale;
                    bCore = Lerp(240, 255, headBoost) * intensityScale;

                    rIn = 255 * intensityScale;
                    gIn = 42 * intensityScale;
                    bIn = 232 * intensityScale;

                    rOut = 235 * intensityScale;
                    gOut = 14 * intensityScale;
                    bOut = 205 * intensityScale;
                }
                else
                {
                    rCore = 255 * curve;
                    gCore = (24 + 62 * t * t) * curve;
                    bCore = (218 + 32 * t) * curve;

                    rIn = 248 * glowCurve;
                    gIn = 20 * glowCurve;
                    bIn = 212 * glowCurve;

                    rOut = 185 * glowCurve;
                    gOut = 8 * glowCurve;
                    bOut = 162 * glowCurve;
                }
            }
            else if (isCyanPrimary)
            {
                // Cyber Cyan Primary
                if (isHead)
                {
                    double headBoost = (shade == ShadeCount - 1) ? 1.0 : 0.72;
                    rCore = Lerp(130, 238, headBoost) * intensityScale;
                    gCore = 255 * intensityScale;
                    bCore = 255 * intensityScale;

                    rIn = 35 * intensityScale;
                    gIn = 242 * intensityScale;
                    bIn = 255 * intensityScale;

                    rOut = 14 * intensityScale;
                    gOut = 188 * intensityScale;
                    bOut = 230 * intensityScale;
                }
                else
                {
                    rCore = (18 + 68 * t * t) * curve;
                    gCore = 242 * curve;
                    bCore = 255 * curve;

                    rIn = 14 * glowCurve;
                    gIn = 212 * glowCurve;
                    bIn = 240 * glowCurve;

                    rOut = 6 * glowCurve;
                    gOut = 138 * glowCurve;
                    bOut = 182 * glowCurve;
                }
            }
            else
            {
                // Iconic Matrix Phosphor Emerald Green
                if (isHead)
                {
                    double headBoost = (shade == ShadeCount - 1) ? 1.0 : 0.72;
                    rCore = Lerp(120, 238, headBoost) * intensityScale;
                    gCore = 255 * intensityScale;
                    bCore = Lerp(140, 244, headBoost) * intensityScale;

                    rIn = 38 * intensityScale;
                    gIn = 255 * intensityScale;
                    bIn = 102 * intensityScale;

                    rOut = 12 * intensityScale;
                    gOut = 228 * intensityScale;
                    bOut = 72 * intensityScale;
                }
                else
                {
                    rCore = (14 + 68 * t * t * t) * curve;
                    gCore = 255 * curve;
                    bCore = (36 + 56 * t * t) * curve;

                    rIn = 12 * glowCurve;
                    gIn = 245 * glowCurve;
                    bIn = 70 * glowCurve;

                    rOut = 5 * glowCurve;
                    gOut = 178 * glowCurve;
                    bOut = 48 * glowCurve;
                }
            }

            core = Color.FromArgb(ClampByte(rCore), ClampByte(gCore), ClampByte(bCore));
            innerGlow = Color.FromArgb(ClampByte(rIn), ClampByte(gIn), ClampByte(bIn));
            outerGlow = Color.FromArgb(ClampByte(rOut), ClampByte(gOut), ClampByte(bOut));
        }

        private GlyphSprite BakeSprite(
            float[] coreMask,
            float[] innerMask,
            float[] outerMask,
            Color coreColor,
            Color innerColor,
            Color outerColor,
            float innerWeight,
            float outerWeight)
        {
            int w = SpriteWidth;
            int h = SpriteHeight;

            uint[] full = new uint[w * h];
            int minX = w, minY = h, maxX = -1, maxY = -1;

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x;
                    float c = coreMask[i];
                    float g1 = innerMask[i];
                    float g2 = outerMask[i];

                    float rf = c * coreColor.R + g1 * innerColor.R * innerWeight + g2 * outerColor.R * outerWeight;
                    float gf = c * coreColor.G + g1 * innerColor.G * innerWeight + g2 * outerColor.G * outerWeight;
                    float bf = c * coreColor.B + g1 * innerColor.B * innerWeight + g2 * outerColor.B * outerWeight;

                    int r = (int)(rf + 0.5f);
                    int g = (int)(gf + 0.5f);
                    int b = (int)(bf + 0.5f);
                    if (r > 255) r = 255;
                    if (g > 255) g = 255;
                    if (b > 255) b = 255;

                    if (r < 5 && g < 5 && b < 5)
                    {
                        full[i] = 0;
                    }
                    else
                    {
                        full[i] = (uint)((r << 16) | (g << 8) | b);
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxX < minX || maxY < minY)
            {
                return new GlyphSprite
                {
                    Pixels = new uint[0],
                    Width = 0,
                    Height = 0,
                    OffsetX = 0,
                    OffsetY = 0
                };
            }

            int cropW = maxX - minX + 1;
            int cropH = maxY - minY + 1;
            uint[] cropped = new uint[cropW * cropH];

            for (int y = 0; y < cropH; y++)
            {
                Array.Copy(full, (minY + y) * w + minX, cropped, y * cropW, cropW);
            }

            return new GlyphSprite
            {
                Pixels = cropped,
                Width = cropW,
                Height = cropH,
                OffsetX = minX - PadX,
                OffsetY = minY - PadY
            };
        }

        private static double Lerp(double a, double b, double t)
        {
            return a + (b - a) * t;
        }

        private static int ClampByte(double v)
        {
            if (v <= 0) return 0;
            if (v >= 255) return 255;
            return (int)(v + 0.5);
        }
    }
}
