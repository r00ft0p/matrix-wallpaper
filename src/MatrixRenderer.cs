using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace MatrixWallpaper
{
    public sealed unsafe class MatrixRenderer : IDisposable
    {
        private const int BI_RGB = 0;
        private const uint DIB_RGB_COLORS = 0;
        private const int SRCCOPY = 0x00CC0020;

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(
            IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(
            IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
            IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        private static extern void CopyMemory(IntPtr dest, IntPtr src, UIntPtr count);

        public int Width { get; private set; }
        public int Height { get; private set; }

        private IntPtr _memDc;
        private IntPtr _hBitmap;
        private IntPtr _oldBitmap;
        private uint* _frameBits;
        private uint[] _backdrop;
        private GCHandle _backdropPin;
        private IntPtr _backdropPtr;
        private bool _scanlinesEnabled;
        private ColorTheme _backdropTheme;
        private bool _disposed;

        public MatrixRenderer(int width, int height, WallpaperConfig config)
        {
            Width = width;
            Height = height;

            _memDc = CreateCompatibleDC(IntPtr.Zero);

            BITMAPINFO bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = width;
            bmi.bmiHeader.biHeight = -height; // Top-down 32-bit BGRA DIB
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = BI_RGB;

            IntPtr bitsPtr;
            _hBitmap = CreateDIBSection(_memDc, ref bmi, DIB_RGB_COLORS, out bitsPtr, IntPtr.Zero, 0);
            _oldBitmap = SelectObject(_memDc, _hBitmap);
            _frameBits = (uint*)bitsPtr.ToPointer();

            _backdrop = new uint[width * height];
            _backdropPin = GCHandle.Alloc(_backdrop, GCHandleType.Pinned);
            _backdropPtr = _backdropPin.AddrOfPinnedObject();

            RebuildBackdrop(config.EnableScanlines, config.Theme);
        }

        public void RebuildBackdrop(bool enableScanlines, ColorTheme theme)
        {
            _scanlinesEnabled = enableScanlines;
            _backdropTheme = theme;

            float cx = Width * 0.5f;
            float cy = Height * 0.48f;
            float invRx = 1.0f / (Width * 0.62f);
            float invRy = 1.0f / (Height * 0.72f);

            // Subtle dark obsidian backdrop with whisper of emerald/violet atmosphere near center
            for (int y = 0; y < Height; y++)
            {
                float dy = (y - cy) * invRy;
                float dy2 = dy * dy;
                float scanFactor = (enableScanlines && (y & 1) == 1) ? 0.55f : 1.0f;
                int row = y * Width;

                for (int x = 0; x < Width; x++)
                {
                    float dx = (x - cx) * invRx;
                    float dist2 = dx * dx + dy2;
                    float glow = (float)Math.Exp(-dist2 * 1.9f) * scanFactor;

                    int r, g, b;
                    if (theme == ColorTheme.CyanAndMagenta)
                    {
                        r = (int)(3.0f + 5.0f * glow);
                        g = (int)(3.0f + 9.0f * glow);
                        b = (int)(5.0f + 13.0f * glow);
                    }
                    else if (theme == ColorTheme.ClassicGreen)
                    {
                        r = (int)(1.0f + 2.0f * glow);
                        g = (int)(3.0f + 10.0f * glow);
                        b = (int)(2.0f + 4.0f * glow);
                    }
                    else
                    {
                        // Deep obsidian with ultra-subtle dark emerald & midnight-magenta vignette
                        r = (int)(2.0f + 4.0f * glow);
                        g = (int)(3.0f + 9.0f * glow);
                        b = (int)(3.0f + 6.0f * glow);
                    }

                    _backdrop[row + x] = (uint)((r << 16) | (g << 8) | b);
                }
            }
        }

        public void Render(
            MatrixSimulation sim,
            GlyphAtlas bgAtlas,
            GlyphAtlas fgAtlas,
            WallpaperConfig config)
        {
            if (_scanlinesEnabled != config.EnableScanlines || _backdropTheme != config.Theme)
            {
                RebuildBackdrop(config.EnableScanlines, config.Theme);
            }

            // 1) Fast memcpy of pre-baked obsidian vignette backdrop
            UIntPtr byteCount = new UIntPtr((ulong)(Width * Height) * 4UL);
            CopyMemory(new IntPtr(_frameBits), _backdropPtr, byteCount);

            // 2) Render background parallax layer
            if (config.EnableParallax)
            {
                RenderLayer(sim.BackgroundLayer, bgAtlas, config.EnableScanlines);
            }

            // 3) Render crisp glowing foreground layer with additive neon bloom
            RenderLayer(sim.ForegroundLayer, fgAtlas, config.EnableScanlines);
        }

        private void RenderLayer(MatrixLayer layer, GlyphAtlas atlas, bool applyScanlines)
        {
            int rows = layer.Rows;
            int halfEven = (rows + 1) / 2;
            int halfOdd = rows / 2;

            // Because PadY < CellHeight / 2, row r and row r+2 never overlap vertically.
            // Rendering even rows in parallel then odd rows in parallel is 100% race-free!
            Parallel.For(0, halfEven, delegate(int idx)
            {
                RenderLayerRow(layer, atlas, applyScanlines, idx * 2);
            });
            Parallel.For(0, halfOdd, delegate(int idx)
            {
                RenderLayerRow(layer, atlas, applyScanlines, idx * 2 + 1);
            });
        }

        private void RenderLayerRow(MatrixLayer layer, GlyphAtlas atlas, bool applyScanlines, int r)
        {
            int cols = layer.Columns;
            int cellW = layer.CellWidth;
            int cellH = layer.CellHeight;
            CellState[] cells = layer.Cells;
            int maxShade = GlyphAtlas.ShadeCount - 1;
            int screenW = Width;
            int screenH = Height;
            uint* dstBase = _frameBits;

            int rowOffset = r * cols;
            int baseY = r * cellH;

            for (int c = 0; c < cols; c++)
            {
                int cellIdx = rowOffset + c;
                float brightness = cells[cellIdx].Brightness;
                if (brightness <= 0.015f)
                    continue;

                int shade = (int)(brightness * maxShade + 0.5f);
                if (shade <= 0) continue;
                if (shade > maxShade) shade = maxShade;

                GlyphSprite sprite = atlas.GetSprite(cells[cellIdx].Palette, shade, cells[cellIdx].GlyphIndex);
                if (sprite.Width == 0 || sprite.Height == 0)
                    continue;

                int dstX0 = c * cellW + sprite.OffsetX;
                int dstY0 = baseY + sprite.OffsetY;
                int srcX0 = 0;
                int srcY0 = 0;
                int copyW = sprite.Width;
                int copyH = sprite.Height;

                // Clip horizontally
                if (dstX0 < 0)
                {
                    srcX0 = -dstX0;
                    copyW += dstX0;
                    dstX0 = 0;
                }
                if (dstX0 + copyW > screenW)
                {
                    copyW = screenW - dstX0;
                }
                if (copyW <= 0) continue;

                // Clip vertically
                if (dstY0 < 0)
                {
                    srcY0 = -dstY0;
                    copyH += dstY0;
                    dstY0 = 0;
                }
                if (dstY0 + copyH > screenH)
                {
                    copyH = screenH - dstY0;
                }
                if (copyH <= 0) continue;

                int spW = sprite.Width;

                fixed (uint* srcBase = sprite.Pixels)
                {
                    for (int sy = 0; sy < copyH; sy++)
                    {
                        int py = dstY0 + sy;
                        uint* dstRow = dstBase + py * screenW + dstX0;
                        uint* srcRow = srcBase + (srcY0 + sy) * spW + srcX0;

                        // Subtle CRT micro-scanline modulation on odd rows (7/8 brightness)
                        bool dimScanline = applyScanlines && ((py & 1) == 1);

                        if (!dimScanline)
                        {
                            for (int sx = 0; sx < copyW; sx++)
                            {
                                uint s = srcRow[sx];
                                if (s == 0) continue;

                                uint d = dstRow[sx];
                                // Exact branchless SWAR saturated 8-bit add across R, G, B
                                uint sumLow = (d & 0x007F7F7Fu) + (s & 0x007F7F7Fu);
                                uint msbD = d & 0x00808080u;
                                uint msbS = s & 0x00808080u;
                                uint ov = (msbD & msbS) | ((msbD | msbS) & (sumLow & 0x00808080u));
                                uint satMask = ov | (ov - (ov >> 7));
                                uint raw = (sumLow & 0x007F7F7Fu) | ((sumLow ^ msbD ^ msbS) & 0x00808080u);
                                dstRow[sx] = raw | satMask;
                            }
                        }
                        else
                        {
                            for (int sx = 0; sx < copyW; sx++)
                            {
                                uint s = srcRow[sx];
                                if (s == 0) continue;

                                // Dim sprite by ~12.5% on scanline rows (s - (s >> 3))
                                uint sDim = s - ((s >> 3) & 0x001F1F1Fu);
                                uint d = dstRow[sx];
                                uint sumLow = (d & 0x007F7F7Fu) + (sDim & 0x007F7F7Fu);
                                uint msbD = d & 0x00808080u;
                                uint msbS = sDim & 0x00808080u;
                                uint ov = (msbD & msbS) | ((msbD | msbS) & (sumLow & 0x00808080u));
                                uint satMask = ov | (ov - (ov >> 7));
                                uint raw = (sumLow & 0x007F7F7Fu) | ((sumLow ^ msbD ^ msbS) & 0x00808080u);
                                dstRow[sx] = raw | satMask;
                            }
                        }
                    }
                }
            }
        }

        public void PresentToHdc(IntPtr targetHdc)
        {
            BitBlt(targetHdc, 0, 0, Width, Height, _memDc, 0, 0, SRCCOPY);
        }

        public void SaveSnapshotPng(string filePath)
        {
            using (var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppRgb))
            {
                BitmapData data = bmp.LockBits(
                    new Rectangle(0, 0, Width, Height),
                    ImageLockMode.WriteOnly,
                    PixelFormat.Format32bppRgb);
                try
                {
                    int rowBytes = Width * 4;
                    for (int y = 0; y < Height; y++)
                    {
                        IntPtr src = new IntPtr(_frameBits + y * Width);
                        IntPtr dst = new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride);
                        CopyMemory(dst, src, new UIntPtr((uint)rowBytes));
                    }
                }
                finally
                {
                    bmp.UnlockBits(data);
                }

                bmp.Save(filePath, ImageFormat.Png);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_backdropPin.IsAllocated)
                _backdropPin.Free();

            if (_memDc != IntPtr.Zero)
            {
                if (_oldBitmap != IntPtr.Zero)
                    SelectObject(_memDc, _oldBitmap);
                if (_hBitmap != IntPtr.Zero)
                    DeleteObject(_hBitmap);
                DeleteDC(_memDc);
            }

            _memDc = IntPtr.Zero;
            _hBitmap = IntPtr.Zero;
            _oldBitmap = IntPtr.Zero;
            _frameBits = null;
        }
    }
}
