using LedMatrixOS.Core;
using LedMatrixOS.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace LedMatrixOS.Apps.Spotify;

/// <summary>
/// One snapshot of what Spotify is doing. The album art is already decoded and resized to a <see cref="Sprite"/> (once per track, off the
/// render thread), so the app never touches ImageSharp while drawing. An empty <see cref="Title"/> means nothing is playing.
/// </summary>
public sealed class NowPlaying
{
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public int ProgressMs { get; init; }
    public int DurationMs { get; init; }
    public bool IsPlaying { get; init; }
    public bool IsSaved { get; init; }
    public string? NextTitle { get; init; }

    /// <summary>Album art at <see cref="ArtSize"/> square, or null if there is none or it failed to load.</summary>
    public Sprite? Art { get; init; }

    /// <summary>True when the artwork bytes have not arrived yet (so a missing <see cref="Art"/> is still loading rather than failed).</summary>
    public bool ArtLoading { get; init; }

    /// <summary>Dominant album colours, most prominent first.</summary>
    public IReadOnlyList<Pixel> Palette { get; init; } = [];

    public bool HasTrack => Title.Length > 0;

    /// <summary>Identifies the track, so a change of song can be told from a normal progress update.</summary>
    public string Key => Title + "\u0001" + Artist;

    public const int ArtSize = 64;

    public static readonly NowPlaying Nothing = new();

    /// <summary>Decodes and resizes album art to the display size; returns null (so a placeholder is shown) if the bytes are not an image.</summary>
    public static Sprite? DecodeArt(byte[]? bytes)
    {
        if (bytes is not { Length: > 0 }) return null;
        try
        {
            using var image = Image.Load<Rgba32>(bytes);
            image.Mutate(i => i.Resize(ArtSize, ArtSize));
            return Sprite.FromImage(image);
        }
        catch (Exception)
        {
            return null;
        }
    }
}

/// <summary>The few colours the UI is tinted with, derived once per track from the album palette.</summary>
public readonly record struct SpotifyColors(Pixel Accent, Pixel A, Pixel B)
{
    public static readonly Pixel SpotifyGreen = new(30, 215, 96);

    public static readonly SpotifyColors Default = new(SpotifyGreen, new Pixel(30, 150, 80), new Pixel(40, 90, 150));

    public static SpotifyColors From(IReadOnlyList<Pixel>? palette)
    {
        if (palette is null || palette.Count == 0) return Default;

        // Accent: the most vivid colour, lifted so it reads on a dark background.
        Pixel best = palette[0];
        float bestScore = -1;
        foreach (var c in palette)
        {
            int max = Peak(c), min = Math.Min(c.R, Math.Min(c.G, c.B));
            float score = (max - min) + max * 0.25f;
            if (score > bestScore) { bestScore = score; best = c; }
        }

        var accent = Peak(best) < 25 ? SpotifyGreen : Lift(best, 175);
        var a = Peak(palette[0]) < 25 ? Default.A : Lift(palette[0], 120);
        var b = palette.Count > 1 && Peak(palette[1]) >= 25 ? Lift(palette[1], 120) : Pixel.Lerp(a, accent, 0.6f);
        return new SpotifyColors(accent, a, b);
    }

    /// <summary>
    /// The two full-brightness colours the visuals are drawn in: <c>High</c> is the vivid accent, <c>Low</c> a palette colour with a clearly
    /// different hue (or the accent's hue turned if the album is all one colour). LED panels lose dim shades, so both are pushed to full value
    /// and a usable saturation instead of being blended down.
    /// </summary>
    public (Pixel Low, Pixel High) Lit()
    {
        var high = Vivid(Accent);
        float hHigh = Hue(Accent);
        float bestGap = -1;
        Pixel low = high;
        foreach (var c in (ReadOnlySpan<Pixel>)[A, B])
        {
            if (Saturation(c) < 0.15f) continue;
            float gap = HueGap(Hue(c), hHigh);
            if (gap > bestGap) { bestGap = gap; low = c; }
        }

        if (bestGap < 35f)
            return (Saturation(Accent) < 0.15f ? Vivid(SpotifyGreen) : Pixel.FromHsv(hHigh - 140f, 0.85f, 1f), high);
        return (Vivid(low), high);
    }

    /// <summary>Full brightness, at least moderately saturated; near-greys become a clean cool white.</summary>
    public static Pixel Vivid(Pixel c)
    {
        float s = Saturation(c);
        if (s < 0.15f) return new Pixel(225, 228, 240);
        return Pixel.FromHsv(Hue(c), Math.Max(s, 0.7f), 1f);
    }

    private static float Saturation(Pixel c)
    {
        int max = Peak(c), min = Math.Min(c.R, Math.Min(c.G, c.B));
        return max == 0 ? 0f : (max - min) / (float)max;
    }

    private static float Hue(Pixel c)
    {
        float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
        float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        if (d <= 0f) return 0f;
        float h = max == r ? (g - b) / d % 6f : max == g ? (b - r) / d + 2f : (r - g) / d + 4f;
        h *= 60f;
        return h < 0 ? h + 360f : h;
    }

    private static float HueGap(float a, float b)
    {
        float d = Math.Abs(a - b) % 360f;
        return d > 180f ? 360f - d : d;
    }

    private static int Peak(Pixel c) => Math.Max(c.R, Math.Max(c.G, c.B));

    private static Pixel Lift(Pixel c, int minPeak)
    {
        int peak = Peak(c);
        if (peak >= minPeak || peak == 0) return c;
        float k = minPeak / (float)peak;
        return new Pixel((byte)Math.Min(255, c.R * k), (byte)Math.Min(255, c.G * k), (byte)Math.Min(255, c.B * k));
    }
}
