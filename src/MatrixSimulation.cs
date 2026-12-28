using System;

namespace MatrixWallpaper
{
    public struct CellState
    {
        public byte GlyphIndex;
        public byte Palette;     // 0 = Primary (Green/Cyan), 1 = Magenta
        public float Brightness; // 0.0 .. 1.0
        public float DecayRate;  // Brightness lost per second
        public float GlitchTimer;
        public byte BasePalette;
    }

    public struct RainStream
    {
        public bool Active;
        public int Column;
        public float HeadRow;
        public float Speed;        // Rows per second
        public int LastPaintedRow;
        public float DecayRate;    // Derived from speed & trail length
        public byte Palette;       // 0 = Primary, 1 = Magenta
        public float Cooldown;     // Seconds until stream respawns
        public float HeadShimmerTimer;
    }

    public sealed class MatrixLayer
    {
        public int Columns { get; private set; }
        public int Rows { get; private set; }
        public int CellWidth { get; private set; }
        public int CellHeight { get; private set; }
        public CellState[] Cells { get; private set; }
        public RainStream[] Streams { get; private set; }

        private readonly bool _isBackground;
        private readonly int _glyphCount;
        private readonly Random _rng;
        private readonly int _streamsPerColumn;

        public MatrixLayer(
            int screenWidth,
            int screenHeight,
            int cellWidth,
            int cellHeight,
            int glyphCount,
            bool isBackground,
            int seed)
        {
            CellWidth = cellWidth;
            CellHeight = cellHeight;
            Columns = (screenWidth + cellWidth - 1) / cellWidth;
            Rows = (screenHeight + cellHeight - 1) / cellHeight;
            _glyphCount = glyphCount;
            _isBackground = isBackground;
            _rng = new Random(seed);
            _streamsPerColumn = isBackground ? 1 : 2;

            Cells = new CellState[Columns * Rows];
            Streams = new RainStream[Columns * _streamsPerColumn];

            // Pre-populate grid so startup immediately looks rich and cinematic
            InitializeStreams();
        }

        private void InitializeStreams()
        {
            for (int i = 0; i < Streams.Length; i++)
            {
                int col = i % Columns;
                int slot = i / Columns;
                Streams[i].Column = col;
                Streams[i].Active = false;
                Streams[i].LastPaintedRow = -999;

                // Stagger initial spawn times organically across the ultrawide screen
                if (slot == 0)
                {
                    Streams[i].Cooldown = (float)(_rng.NextDouble() * 2.2);
                }
                else
                {
                    Streams[i].Cooldown = (float)(1.4 + _rng.NextDouble() * 5.2);
                }
            }
        }

        public void PreWarm(WallpaperConfig config, float seconds)
        {
            const float step = 0.05f;
            int steps = (int)(seconds / step);
            for (int i = 0; i < steps; i++)
            {
                Update(step, config, 0.0f, -1000, -1000);
            }
        }

        public void Update(float dt, WallpaperConfig config, float magentaWaveBoost, int mouseX, int mouseY)
        {
            float speedMult = (float)config.SpeedMultiplier;
            float densityMult = (float)config.DensityMultiplier;
            double magentaProb = config.MagentaChance;
            if (config.Theme == ColorTheme.ClassicGreen)
            {
                magentaProb = 0.0;
            }
            else
            {
                magentaProb = Math.Min(0.85, magentaProb + magentaWaveBoost);
            }

            double glitchProb = (config.Theme == ColorTheme.ClassicGreen) ? 0.0 : config.MagentaGlitchChance;

            // 1) Update all active falling streams & spawn new ones
            for (int i = 0; i < Streams.Length; i++)
            {
                if (!Streams[i].Active)
                {
                    Streams[i].Cooldown -= dt * densityMult;
                    if (Streams[i].Cooldown <= 0.0f)
                    {
                        SpawnStream(ref Streams[i], magentaProb);
                    }
                    continue;
                }

                float oldRow = Streams[i].HeadRow;
                float newRow = oldRow + Streams[i].Speed * speedMult * dt;
                Streams[i].HeadRow = newRow;

                int headInt = (int)Math.Floor(newRow);
                int prevInt = Streams[i].LastPaintedRow;

                // Paint every row stepped through this frame (handles fast drops smoothly)
                if (headInt > prevInt)
                {
                    int startR = Math.Max(0, prevInt + 1);
                    int endR = Math.Min(Rows - 1, headInt);

                    for (int r = startR; r <= endR; r++)
                    {
                        int cellIdx = r * Columns + Streams[i].Column;
                        bool isActualHead = (r == headInt);

                        // Demote previous head slightly so only the leading glyph blazes white-hot
                        if (r > 0)
                        {
                            int aboveIdx = (r - 1) * Columns + Streams[i].Column;
                            if (Cells[aboveIdx].Brightness > 0.92f)
                            {
                                Cells[aboveIdx].Brightness = 0.89f;
                            }
                        }

                        byte pal = Streams[i].Palette;
                        float glitchTimer = 0.0f;

                        // Occasional magenta anomaly glyph inside a falling green stream!
                        if (!_isBackground && pal == 0 && glitchProb > 0.0 && _rng.NextDouble() < glitchProb)
                        {
                            pal = 1;
                            glitchTimer = (float)(0.8 + _rng.NextDouble() * 2.2);
                        }

                        Cells[cellIdx].GlyphIndex = (byte)_rng.Next(_glyphCount);
                        Cells[cellIdx].Palette = pal;
                        Cells[cellIdx].BasePalette = Streams[i].Palette;
                        Cells[cellIdx].Brightness = isActualHead ? 1.0f : 0.90f;
                        Cells[cellIdx].DecayRate = Streams[i].DecayRate * speedMult;
                        Cells[cellIdx].GlitchTimer = glitchTimer;
                    }

                    Streams[i].LastPaintedRow = headInt;
                }
                else if (!_isBackground && headInt >= 0 && headInt < Rows)
                {
                    // Rapid shimmer on the blazing leading character
                    Streams[i].HeadShimmerTimer -= dt;
                    if (Streams[i].HeadShimmerTimer <= 0.0f)
                    {
                        int cellIdx = headInt * Columns + Streams[i].Column;
                        Cells[cellIdx].GlyphIndex = (byte)_rng.Next(_glyphCount);
                        Cells[cellIdx].Brightness = 1.0f;
                        Streams[i].HeadShimmerTimer = 0.055f + (float)_rng.NextDouble() * 0.045f;
                    }
                }

                // Stream completed passing off the bottom of the screen
                if (headInt >= Rows + 2)
                {
                    Streams[i].Active = false;
                    float baseGap = _isBackground ? 1.8f : 1.3f;
                    float randGap = _isBackground ? 4.8f : 4.2f;
                    Streams[i].Cooldown = (float)(baseGap + _rng.NextDouble() * randGap) / Math.Max(0.4f, densityMult);
                }
            }

            // 2) Decay all lit cells + living code in-place mutations
            int totalCells = Cells.Length;
            float mutateProb = (_isBackground ? 0.12f : 0.42f) * dt;
            float glitchSparkProb = (!_isBackground && glitchProb > 0.0) ? (float)(glitchProb * 0.35 * dt) : 0.0f;

            for (int idx = 0; idx < totalCells; idx++)
            {
                float b = Cells[idx].Brightness;
                if (b <= 0.0f)
                    continue;

                // Fade trail smoothly
                b -= Cells[idx].DecayRate * dt;
                if (b <= 0.01f)
                {
                    Cells[idx].Brightness = 0.0f;
                    Cells[idx].GlitchTimer = 0.0f;
                    continue;
                }

                // Update temporary magenta anomaly shimmer
                if (Cells[idx].GlitchTimer > 0.0f)
                {
                    Cells[idx].GlitchTimer -= dt;
                    if (Cells[idx].GlitchTimer <= 0.0f)
                    {
                        Cells[idx].Palette = Cells[idx].BasePalette;
                    }
                }
                else if (glitchSparkProb > 0.0f && b > 0.28f && b < 0.88f && Cells[idx].Palette == 0)
                {
                    // Occasional live magenta flicker inside an existing green trail
                    if (_rng.NextDouble() < glitchSparkProb)
                    {
                        Cells[idx].Palette = 1;
                        Cells[idx].GlyphIndex = (byte)_rng.Next(_glyphCount);
                        Cells[idx].GlitchTimer = (float)(0.35 + _rng.NextDouble() * 0.85);
                        b = Math.Min(0.92f, b + 0.18f);
                    }
                }

                // In-place Matrix glyph mutation ("living code")
                if (b > 0.14f && b < 0.94f && _rng.NextDouble() < mutateProb)
                {
                    Cells[idx].GlyphIndex = (byte)_rng.Next(_glyphCount);
                    if (!_isBackground)
                    {
                        b = Math.Min(0.91f, b + 0.06f);
                    }
                }

                Cells[idx].Brightness = b;
            }

            // 3) Subtle interactive cursor aura on foreground desktop layer
            if (!_isBackground && config.InteractiveMouseGlow && mouseX >= 0 && mouseY >= 0)
            {
                int centerCol = mouseX / CellWidth;
                int centerRow = mouseY / CellHeight;
                const int radius = 3;

                int rMin = Math.Max(0, centerRow - radius);
                int rMax = Math.Min(Rows - 1, centerRow + radius);
                int cMin = Math.Max(0, centerCol - radius);
                int cMax = Math.Min(Columns - 1, centerCol + radius);

                for (int r = rMin; r <= rMax; r++)
                {
                    int dy = r - centerRow;
                    for (int c = cMin; c <= cMax; c++)
                    {
                        int dx = c - centerCol;
                        float distSq = dx * dx + dy * dy;
                        if (distSq > radius * radius) continue;

                        int cellIdx = r * Columns + c;
                        if (Cells[cellIdx].Brightness > 0.12f)
                        {
                            float boost = (1.0f - (float)Math.Sqrt(distSq) / (radius + 0.5f)) * 0.9f * dt;
                            Cells[cellIdx].Brightness = Math.Min(0.95f, Cells[cellIdx].Brightness + boost);
                            if (config.Theme != ColorTheme.ClassicGreen && distSq <= 2.2f && _rng.NextDouble() < 0.04)
                            {
                                Cells[cellIdx].Palette = 1;
                                Cells[cellIdx].GlitchTimer = 0.65f;
                            }
                        }
                    }
                }
            }
        }

        private void SpawnStream(ref RainStream s, double magentaProb)
        {
            s.Active = true;
            s.HeadRow = -1.0f - (float)(_rng.NextDouble() * 4.0);
            s.LastPaintedRow = -1;
            s.HeadShimmerTimer = 0.05f;

            if (_isBackground)
            {
                s.Speed = (float)(3.8 + _rng.NextDouble() * 5.6);
                float trailRows = (float)(18.0 + _rng.NextDouble() * 26.0);
                s.DecayRate = s.Speed / trailRows;
                s.Palette = (_rng.NextDouble() < magentaProb * 0.90) ? (byte)1 : (byte)0;
            }
            else
            {
                // Rich velocity distribution: graceful slow rivers + fast bright bolts
                double u = _rng.NextDouble();
                if (u < 0.20)
                    s.Speed = (float)(16.5 + _rng.NextDouble() * 8.5); // fast streak
                else if (u < 0.78)
                    s.Speed = (float)(9.2 + _rng.NextDouble() * 7.2);  // classic Matrix rain
                else
                    s.Speed = (float)(5.5 + _rng.NextDouble() * 3.8);  // slow moody drop

                float trailRows = (float)(16.0 + _rng.NextDouble() * 26.0);
                s.DecayRate = s.Speed / trailRows;
                s.Palette = (_rng.NextDouble() < magentaProb) ? (byte)1 : (byte)0;
            }
        }
    }

    public sealed class MatrixSimulation
    {
        public MatrixLayer BackgroundLayer { get; private set; }
        public MatrixLayer ForegroundLayer { get; private set; }

        private float _elapsed;

        public MatrixSimulation(
            int width,
            int height,
            int bgCellW, int bgCellH, int bgGlyphCount,
            int fgCellW, int fgCellH, int fgGlyphCount,
            WallpaperConfig config)
        {
            int seed = Environment.TickCount;
            BackgroundLayer = new MatrixLayer(width, height, bgCellW, bgCellH, bgGlyphCount, true, seed ^ 0x5A17);
            ForegroundLayer = new MatrixLayer(width, height, fgCellW, fgCellH, fgGlyphCount, false, seed ^ 0x3C91);

            // Pre-warm 10 seconds so the desktop opens immediately full of graceful Matrix rain
            BackgroundLayer.PreWarm(config, 12.0f);
            ForegroundLayer.PreWarm(config, 9.0f);
        }

        public void Update(float dt, WallpaperConfig config, int mouseX, int mouseY)
        {
            if (dt > 0.1f) dt = 0.1f;
            if (dt <= 0.0f) return;

            _elapsed += dt;

            // Gentle periodic magenta wave every ~24s so magenta presence ebbs & flows organically
            float wave = (float)Math.Sin(_elapsed * (Math.PI * 2.0 / 24.0));
            float magentaWaveBoost = (wave > 0.70f) ? (wave - 0.70f) * 0.35f : 0.0f;

            if (config.EnableParallax)
            {
                BackgroundLayer.Update(dt, config, magentaWaveBoost * 0.7f, -1000, -1000);
            }

            ForegroundLayer.Update(dt, config, magentaWaveBoost, mouseX, mouseY);
        }
    }
}
