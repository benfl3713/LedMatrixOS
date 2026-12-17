using LedMatrixOS.Apps.Party;
using LedMatrixOS.Core;
using LedMatrixOS.Graphics;
using LedMatrixOS.Graphics.Particles;
using LedMatrixOS.Graphics.Text;
using LedMatrixOS.Graphics.UI;
using SixLabors.ImageSharp;

namespace LedMatrixOS.Apps.Spotify;

/// <summary>
/// The shared musical clock the visuals dance to. With live audio it carries the frequency bands and a detected beat; without, a synthetic
/// beat at a typical pop tempo so the spectrum, sparkles and heart still move together. Updated once per frame by the app, before the tree.
/// </summary>
internal sealed class Groove
{
    public readonly BeatSignal Beat = new() { Bpm = 118f };
    public readonly float[] Bands = new float[AudioDataService.FrequencyBandCount];

    /// <summary>How many of <see cref="Bands"/> hold live audio this frame (0 when there is none).</summary>
    public int BandCount { get; private set; }

    /// <summary>Seconds since the app started, and the last frame's length.</summary>
    public float Time { get; private set; }
    public float Dt { get; private set; }

    /// <summary>False while paused: the visuals settle instead of dancing.</summary>
    public bool Active { get; private set; }

    /// <summary>Beat pulse 0..1, zero while paused.</summary>
    public float Pulse => Active ? Beat.Pulse : 0f;

    public void Update(FrameContext ctx, AudioDataService? audio, bool active)
    {
        Time = (float)ctx.Time.TotalSeconds;
        Dt = Math.Clamp((float)ctx.Delta.TotalSeconds, 0f, 0.1f);
        Active = active;
        BandCount = active && audio is { } a && a.HasRecentData() ? a.CopyFrequencyBands(Bands) : 0;
        Beat.Update(Dt, Bands.AsSpan(0, BandCount), BandCount > 0);
    }
}

internal enum ArtMode { Sleeve, Record, Cover, Hide }

/// <summary>
/// A vinyl record. In <see cref="ArtMode.Sleeve"/> it peeks out from behind the album cover, sliding out while playing and back in when
/// paused (and swapping out and in on a track change); in <see cref="ArtMode.Record"/> it fills the art square with the cover as the spinning
/// label. Black vinyl is invisible on an LED panel, so it is drawn as a bright rim, faint groove rings and a rotating sheen that makes the
/// spin readable. Per-pixel, but from precomputed radius/angle tables and only over the visible part; nothing allocates.
/// </summary>
internal sealed class RecordNode : Node
{
    public const int Size = 64;
    public const int PeekWidth = 22;
    private const float Radius = 31.5f;
    private const float RevsPerSecond = 33.333f / 60f;

    private static readonly float[] R = new float[Size * Size];
    private static readonly float[] Theta = new float[Size * Size];

    static RecordNode()
    {
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dx = x - 31.5f, dy = y - 31.5f;
                R[y * Size + x] = MathF.Sqrt(dx * dx + dy * dy);
                Theta[y * Size + x] = MathF.Atan2(dy, dx);
            }
    }

    private float _angle, _speed, _slide, _swapLeft;

    public RecordNode()
    {
        HAlign = Align.Stretch;
        VAlign = Align.Stretch;
    }

    public ArtMode Mode { get; set; } = ArtMode.Sleeve;
    public bool Playing { get; set; }
    public Sprite? Art { get; set; }
    public Pixel Label { get; set; } = SpotifyColors.SpotifyGreen;
    public Pixel Sheen { get; set; } = Pixel.White;

    /// <summary>How far the record is out of the sleeve, 0..1.</summary>
    internal float Slide => _slide;

    /// <summary>Tucks the record back into the sleeve and brings it out again (a new track).</summary>
    public void Swap() => _swapLeft = 0.45f;

    /// <summary>Jumps straight to the resting state for the current <see cref="Playing"/> (first frame, so it does not slide in from nothing).</summary>
    public void Settle()
    {
        _slide = Playing ? 1f : 0f;
        _speed = Playing ? 1f : 0f;
        _swapLeft = 0f;
    }

    public override void Update(FrameContext ctx)
    {
        base.Update(ctx);
        float dt = Math.Clamp((float)ctx.Delta.TotalSeconds, 0f, 0.1f);

        _speed += ((Playing ? 1f : 0f) - _speed) * Math.Min(1f, dt * (Playing ? 2.5f : 1.6f));
        _angle += _speed * RevsPerSecond * MathF.Tau * dt;
        if (_angle > MathF.Tau) _angle -= MathF.Tau;

        if (_swapLeft > 0f) _swapLeft -= dt;
        float target = Playing && _swapLeft <= 0f ? 1f : 0f;
        float rate = target > _slide ? 2.6f : 5f;
        _slide = target > _slide ? Math.Min(target, _slide + rate * dt) : Math.Max(target, _slide - rate * dt);
    }

    protected override void OnRender(FrameBuffer frame, Rectangle bounds)
    {
        bool sleeve = Mode == ArtMode.Sleeve;
        int offset = sleeve ? (int)MathF.Round(Ease(_slide) * PeekWidth) : 0;
        if (sleeve && offset <= 0) return;

        int left = bounds.X + offset;
        int firstX = sleeve ? Size - offset : 0;   // the cover hides everything left of this
        float labelR = sleeve ? 10f : 21f;
        var art = Mode == ArtMode.Record ? Art : null;
        var artPixels = art is { Width: Size, Height: Size } ? art.Frames[0].Pixels : null;
        float cos = MathF.Cos(_angle), sin = MathF.Sin(_angle);
        var sheen = Pixel.Lerp(Pixel.White, Sheen, 0.35f);
        var rim = new Pixel(120, 120, 132);

        for (int y = 0; y < Size; y++)
        {
            int sy = bounds.Y + y;
            for (int x = firstX; x < Size; x++)
            {
                int i = y * Size + x;
                float r = R[i];
                if (r > Radius) continue;

                Pixel c;
                if (r < 1.6f) c = Pixel.Black;   // spindle hole
                else if (r <= labelR)
                {
                    if (artPixels is not null)
                    {
                        // The cover as a spinning label: rotate the sample point, scale the label circle to (most of) the cover.
                        float dx = x - 31.5f, dy = y - 31.5f;
                        float u = dx * cos + dy * sin, v = -dx * sin + dy * cos;
                        float k = 30f / labelR;
                        int ax = Math.Clamp((int)(31.5f + u * k), 0, Size - 1), ay = Math.Clamp((int)(31.5f + v * k), 0, Size - 1);
                        c = artPixels[ay * Size + ax];
                    }
                    else c = Label;
                    if (r > labelR - 1f) c = c.WithBrightness(0.55f);
                }
                else if (r > Radius - 1.2f) c = rim;
                else
                {
                    // Grooves: a faint ring every third pixel, plus two rotating light wedges.
                    c = ((int)r % 3 == 0) ? new Pixel(38, 38, 44) : new Pixel(14, 14, 17);
                    float s = MathF.Cos(2f * (Theta[i] - _angle));
                    if (s > 0f)
                    {
                        s *= s; s *= s; s *= s;
                        c = Pixel.Lerp(c, sheen, s * 0.6f);
                    }
                }
                frame.SetPixel(left + x, sy, c);
            }
        }
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);
}

/// <summary>
/// A hi-fi style spectrum analyser across the text area: segmented bars in two full-brightness bands of the album colours with falling peak
/// caps. Follows live audio when it streams, otherwise a synthetic groove (kick on the low end, snare in the mids on the off-beat, a restless
/// shimmer everywhere) driven by <see cref="Groove"/>. Paused, the bars sink to a row of dim stubs.
/// </summary>
internal sealed class SpectrumNode : Node
{
    private const int BarWidth = 2, Gap = 1, MaxBars = 128;

    private readonly float[] _level = new float[MaxBars];
    private readonly float[] _peak = new float[MaxBars];
    private readonly float[] _hold = new float[MaxBars];

    public SpectrumNode()
    {
        HAlign = Align.Stretch;
        VAlign = Align.Stretch;
    }

    public Groove? Groove { get; set; }
    public Pixel Low { get; set; } = SpotifyColors.SpotifyGreen;
    public Pixel High { get; set; } = SpotifyColors.SpotifyGreen;

    private static int BarCount(int width) => Math.Clamp((width + Gap) / (BarWidth + Gap), 0, MaxBars);

    protected override Size MeasureCore(int availW, int availH) => new(0, 8);

    public override void Update(FrameContext ctx)
    {
        base.Update(ctx);
        var g = Groove;
        if (g is null) return;
        int n = BarCount(Bounds.Width);
        if (n == 0) return;
        float t = g.Time, dt = g.Dt, pulse = g.Pulse;
        bool snare = (g.Beat.Count & 1) == 1;

        for (int i = 0; i < n; i++)
        {
            float f = n > 1 ? i / (float)(n - 1) : 0f;
            float target;
            if (!g.Active) target = 0f;
            else if (g.BandCount > 0)
            {
                // Live: the bands are linear in frequency, so give the low end more bars than the top.
                float pos = f * f * (g.BandCount - 1);
                int a = (int)pos;
                int b = Math.Min(a + 1, g.BandCount - 1);
                float v = g.Bands[a] + (g.Bands[b] - g.Bands[a]) * (pos - a);
                target = Math.Clamp(v * (2.2f + 2.5f * f), 0f, 1f);
            }
            else
            {
                float seed = i * 12.9898f;
                float wobble = 0.5f + 0.5f * MathF.Sin(t * (3.1f + 2.3f * Frac(seed)) + seed);
                wobble *= 0.6f + 0.4f * MathF.Sin(t * (5.3f + 3.1f * Frac(seed * 1.7f)) + seed * 2.3f);
                float drift = 0.75f + 0.25f * MathF.Sin(t * 0.83f + i * 0.37f);
                float slope = 0.8f - 0.35f * f;
                float kick = pulse * MathF.Max(0f, 0.75f - 1.6f * f);
                float mid = snare ? pulse * 0.4f * MathF.Exp(-(f - 0.55f) * (f - 0.55f) / 0.02f) : 0f;
                float hat = !snare ? pulse * 0.3f * MathF.Max(0f, f - 0.7f) / 0.3f : 0f;
                target = 0.15f + 1.3f * slope * (0.1f + wobble * drift) + kick + mid + hat;
                target = Math.Clamp(target, 0f, 1f);
            }

            float rate = target > _level[i] ? 22f : 7f;
            _level[i] += (target - _level[i]) * Math.Min(1f, rate * dt);

            if (_level[i] >= _peak[i]) { _peak[i] = _level[i]; _hold[i] = 0.3f; }
            else if ((_hold[i] -= dt) <= 0f) _peak[i] = Math.Max(0f, _peak[i] - dt * 0.8f);
        }
    }

    protected override void OnRender(FrameBuffer frame, Rectangle bounds)
    {
        int n = BarCount(bounds.Width);
        int h = bounds.Height;
        if (n == 0 || h < 3) return;
        bool active = Groove?.Active ?? false;
        var low = active ? Low : Low.WithBrightness(0.3f);
        var high = active ? High : High.WithBrightness(0.3f);
        var cap = active ? Pixel.Lerp(High, Pixel.White, 0.65f) : Pixel.Lerp(High, Pixel.White, 0.5f).WithBrightness(0.3f);
        int split = h * 9 / 20;
        int left = bounds.X + (bounds.Width - (n * (BarWidth + Gap) - Gap)) / 2;

        for (int i = 0; i < n; i++)
        {
            int x = left + i * (BarWidth + Gap);
            int bar = Math.Clamp((int)MathF.Round(_level[i] * h), 1, h);
            // Rows counted up from the bottom; every third row is left dark so the bars read as LED segments.
            for (int row = 0; row < bar; row++)
            {
                if (row % 3 == 2) continue;
                frame.Fill(new Rectangle(x, bounds.Bottom - 1 - row, BarWidth, 1), row >= split ? high : low);
            }

            int peakRow = (int)MathF.Round(_peak[i] * h);
            if (peakRow > bar && peakRow <= h) frame.Fill(new Rectangle(x, bounds.Bottom - peakRow, BarWidth, 1), cap);
        }
    }

    private static float Frac(float v) => v - MathF.Floor(v);
}

/// <summary>
/// Twinkling points of light in the album colours behind the text, flaring on the beat. Points and tiny crosses read crisply on an LED panel
/// where a dim wash would just look muddy. A fixed set of stars that hop to a new spot each time they fade out; seeded, so tests are stable.
/// </summary>
internal sealed class SparklesNode : Node
{
    private const int Count = 40;

    private readonly float[] _x = new float[Count], _y = new float[Count], _phase = new float[Count], _speed = new float[Count];
    private readonly byte[] _tint = new byte[Count];
    private readonly bool[] _lit = new bool[Count];
    private readonly Random _rng = new(1234);
    private float _t;

    public SparklesNode()
    {
        HAlign = Align.Stretch;
        VAlign = Align.Stretch;
        for (int i = 0; i < Count; i++)
        {
            _phase[i] = (float)_rng.NextDouble() * MathF.Tau;
            _speed[i] = 0.9f + (float)_rng.NextDouble() * 1.6f;
            Place(i);
        }
    }

    public Groove? Groove { get; set; }
    public Pixel Low { get; set; } = SpotifyColors.SpotifyGreen;
    public Pixel High { get; set; } = SpotifyColors.SpotifyGreen;
    public bool Enabled { get; set; } = true;

    /// <summary>Stars stay right of this x (the album art covers the rest).</summary>
    public int StartX { get; set; }

    private void Place(int i)
    {
        _x[i] = (float)_rng.NextDouble();
        _y[i] = (float)_rng.NextDouble();
        _tint[i] = (byte)_rng.Next(5);
    }

    public override void Update(FrameContext ctx)
    {
        base.Update(ctx);
        float dt = Groove?.Dt ?? (float)ctx.Delta.TotalSeconds;
        float pace = Groove is { Active: true } ? 1f : 0.35f;
        _t += dt * pace;
        for (int i = 0; i < Count; i++)
        {
            bool lit = MathF.Sin(_phase[i] + _t * _speed[i]) > 0f;
            if (_lit[i] && !lit) Place(i);
            _lit[i] = lit;
        }
    }

    protected override void OnRender(FrameBuffer frame, Rectangle bounds)
    {
        if (!Enabled) return;
        int x0 = bounds.X + StartX + 1, w = bounds.Width - StartX - 2, h = bounds.Height - 2;
        if (w <= 0 || h <= 0) return;
        float flare = 0.7f + 0.3f * (Groove?.Pulse ?? 0f);

        for (int i = 0; i < Count; i++)
        {
            float s = MathF.Sin(_phase[i] + _t * _speed[i]);
            if (s <= 0f) continue;
            float b = s * s * flare;
            var c = _tint[i] switch { 0 or 1 => Low, 2 or 3 => High, _ => Pixel.White };
            int x = x0 + (int)(_x[i] * w), y = bounds.Y + 1 + (int)(_y[i] * h);
            frame.SetPixel(x, y, c.WithBrightness(b));
            if (b > 0.5f)
            {
                var arm = c.WithBrightness((b - 0.5f) * 1.1f);
                frame.SetPixel(x - 1, y, arm);
                frame.SetPixel(x + 1, y, arm);
                frame.SetPixel(x, y - 1, arm);
                frame.SetPixel(x, y + 1, arm);
            }
        }
    }
}

/// <summary>A burst of chunky confetti in the album colours when a new track starts, flying out from the album art across the screen.</summary>
internal sealed class ConfettiNode : Node
{
    private readonly ParticleSystem _particles = new(256, 64, 140, new Random(99));
    private readonly Emitter _emitter;

    public ConfettiNode()
    {
        HAlign = Align.Stretch;
        VAlign = Align.Stretch;
        _emitter = _particles.Add(new Emitter
        {
            Rate = 0f,
            Width = 2, Height = 40,
            LifetimeMin = 1.2f, LifetimeMax = 2.2f,
            SpeedMin = 45f, SpeedMax = 140f,
            Angle = -25f, Spread = 70f,
            GravityY = 70f,
            Size = 2f,
            AlphaStart = 1f, AlphaEnd = 0.7f,
            Palette = [Pixel.White],
        });
    }

    public bool Busy => _particles.Count > 0;

    public void Celebrate(int x, Pixel low, Pixel high)
    {
        _emitter.X = x;
        _emitter.Y = 12;
        _emitter.Palette = [low, high, Pixel.White, Pixel.Lerp(low, high, 0.5f)];
        _particles.Burst(_emitter, 70);
    }

    public override void Update(FrameContext ctx)
    {
        base.Update(ctx);
        if (_particles.Count > 0) _particles.Update(Math.Clamp((float)ctx.Delta.TotalSeconds, 0f, 0.1f));
    }

    protected override void OnRender(FrameBuffer frame, Rectangle bounds)
    {
        if (_particles.Count > 0) _particles.Render(frame);
    }
}

/// <summary>A 7x6 pixel heart, shown when the current track is in the user's library. It beats with the music.</summary>
internal sealed class HeartNode : Node
{
    private static readonly string[] Rows = ["0110110", "1111111", "1111111", "0111110", "0011100", "0001000"];

    public HeartNode()
    {
        Width = 7;
        Height = 6;
    }

    public Pixel Color { get; set; } = SpotifyColors.SpotifyGreen;
    public Groove? Groove { get; set; }

    protected override Size MeasureCore(int availW, int availH) => new(7, 6);

    protected override void OnRender(FrameBuffer frame, Rectangle bounds)
    {
        float pulse = Groove?.Pulse ?? 0f;
        var c = Pixel.Lerp(Color, Pixel.White, 0.55f * pulse);
        for (int y = 0; y < Rows.Length; y++)
            for (int x = 0; x < 7; x++)
                if (Rows[y][x] == '1') frame.SetPixel(bounds.X + x, bounds.Y + y, c);

        // On the strongest part of a beat, a one-pixel halo makes the heart "thump".
        if (pulse > 0.55f)
        {
            var halo = Color.WithBrightness((pulse - 0.55f) * 1.6f);
            frame.SetPixel(bounds.X + 1, bounds.Y - 1, halo);
            frame.SetPixel(bounds.X + 5, bounds.Y - 1, halo);
            frame.SetPixel(bounds.X - 1, bounds.Y + 1, halo);
            frame.SetPixel(bounds.X + 7, bounds.Y + 1, halo);
            frame.SetPixel(bounds.X + 3, bounds.Y + 6, halo);
        }
    }
}

/// <summary>Stand-in for album art that is missing or failed to decode: a palette gradient with a music note.</summary>
internal sealed class ArtPlaceholder : Node
{
    public ArtPlaceholder()
    {
        HAlign = Align.Stretch;
        VAlign = Align.Stretch;
    }

    public SpotifyColors Colors { get; set; } = SpotifyColors.Default;

    /// <summary>True while the artwork is still being fetched: a breathing gradient with three travelling dots instead of the note.</summary>
    public bool Loading { get; set; }

    private TimeSpan _time;

    public override void Update(FrameContext ctx)
    {
        base.Update(ctx);
        _time = ctx.Time;
    }

    protected override void OnRender(FrameBuffer frame, Rectangle bounds)
    {
        if (Loading)
        {
            float t = (float)_time.TotalSeconds;
            float breathe = 0.7f + 0.3f * MathF.Sin(t * 3f);
            frame.FillLinearGradient(bounds, Colors.A.WithBrightness(0.45f * breathe), Colors.B.WithBrightness(0.25f * breathe), vertical: true);
            for (int i = 0; i < 3; i++)
            {
                float k = MathF.Max(0f, MathF.Sin(t * 5f - i * 1.1f));
                frame.FillCircle(bounds.X + bounds.Width / 2 - 10 + i * 10, bounds.Y + bounds.Height / 2, 2, Colors.Accent.WithBrightness(0.25f + 0.75f * k));
            }
            return;
        }

        frame.FillLinearGradient(bounds, Colors.A.WithBrightness(0.55f), Colors.B.WithBrightness(0.3f), vertical: true);
        int cx = bounds.X + bounds.Width / 2, cy = bounds.Y + bounds.Height / 2;
        var ink = Colors.Accent;
        frame.FillCircle(cx - 6, cy + 9, 6, ink);
        frame.Fill(new Rectangle(cx + 1, cy - 15, 3, 25), ink);
        frame.Fill(new Rectangle(cx + 4, cy - 15, 9, 4), ink);
        frame.Fill(new Rectangle(cx + 8, cy - 11, 4, 6), ink);
    }
}

/// <summary>A small "paused" badge over the corner of the album art.</summary>
internal sealed class PauseBadge : Node
{
    public PauseBadge()
    {
        Width = 16;
        Height = 16;
    }

    protected override Size MeasureCore(int availW, int availH) => new(16, 16);

    protected override void OnRender(FrameBuffer frame, Rectangle bounds)
    {
        SimpleGraphics.FillRoundedRect(frame, bounds, 3, new Pixel(8, 8, 10));
        frame.Fill(new Rectangle(bounds.X + 4, bounds.Y + 3, 3, 10), new Pixel(235, 235, 235));
        frame.Fill(new Rectangle(bounds.X + 9, bounds.Y + 3, 3, 10), new Pixel(235, 235, 235));
    }
}

internal enum SpotifyState { Loading, Idle, Offline, NoLogin, Playing }

/// <summary>
/// Full-screen card for everything that is not a track: a breathing Spotify-style disc on the left, a headline and a hint on the right.
/// </summary>
internal sealed class StateCard : Node
{
    private readonly TextRun _title = new();
    private readonly TextRun _subtitle = new();
    private TimeSpan _time;
    private SpotifyState _state = SpotifyState.Loading;

    public StateCard()
    {
        HAlign = Align.Stretch;
        VAlign = Align.Stretch;
    }

    public SpotifyState State
    {
        get => _state;
        set => _state = value;
    }

    public override void Update(FrameContext ctx)
    {
        base.Update(ctx);
        _time = ctx.Time;
        _title.Set(Fonts.Big, _state switch
        {
            SpotifyState.Idle => "NOTHING PLAYING",
            SpotifyState.Offline => "SPOTIFY OFFLINE",
            SpotifyState.NoLogin => "NO SPOTIFY LOGIN",
            _ => "LOADING",
        });
        _subtitle.Set(Fonts.Small, _state switch
        {
            SpotifyState.Idle => "Start a track in Spotify",
            SpotifyState.Offline => "Retrying shortly",
            SpotifyState.NoLogin => "Spotify keys missing in config",
            _ => "Connecting to Spotify",
        });
    }

    protected override void OnRender(FrameBuffer frame, Rectangle bounds)
    {
        float t = (float)_time.TotalSeconds;
        bool offline = _state is SpotifyState.Offline or SpotifyState.NoLogin;
        var color = offline ? new Pixel(215, 60, 50) : SpotifyColors.SpotifyGreen;
        float breathe = 0.6f + 0.4f * (0.5f + 0.5f * MathF.Sin(t * 2.4f));

        int cx = bounds.X + 32, cy = bounds.Y + bounds.Height / 2;
        var disc = color.WithBrightness(breathe);
        frame.FillCircle(cx, cy, 24, disc);

        // Three "sound wave" arcs, flattened to bars; while loading they pulse one after another.
        var ink = new Pixel(10, 12, 10);
        for (int i = 0; i < 3; i++)
        {
            int w = 34 - i * 8;
            var c = _state == SpotifyState.Loading
                ? Pixel.Lerp(ink, disc, 0.55f * MathF.Max(0f, MathF.Sin(t * 5f - i * 1.2f)))
                : ink;
            SimpleGraphics.FillRoundedRect(frame, new Rectangle(cx - w / 2 + i * 2, cy - 11 + i * 8, w, 4), 2, c);
        }

        int x = bounds.X + 68;
        int top = cy - (_title.Height + 3 + _subtitle.Height) / 2;
        _title.Draw(frame, x, top, color, shadow: true);
        _subtitle.Draw(frame, x, top + _title.Height + 3, new Pixel(150, 150, 160));
    }
}

/// <summary>Fonts only the Spotify app needs.</summary>
internal static class SpotifyFonts
{
    private static BdfFontParser.BdfFont? _large;
    private static BdfFontParser.BdfFont? _largeFor;

    /// <summary>The 10x20 font for the large title (falls back to the regular big font when the file is missing).</summary>
    public static BdfFontParser.BdfFont Large
    {
        get
        {
            if (_large is null || !ReferenceEquals(_largeFor, Fonts.Big))
            {
                _largeFor = Fonts.Big;
                var path = Path.Combine(Path.GetDirectoryName(typeof(Fonts).Assembly.Location)!, "Text", "Fonts", "10x20.bdf");
                _large = File.Exists(path) ? new BdfFontParser.BdfFont(path) : Fonts.Big;
            }
            return _large;
        }
    }
}
