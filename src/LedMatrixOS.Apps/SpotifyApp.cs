using System.Globalization;
using LedMatrixOS.Apps.Services;
using LedMatrixOS.Apps.Spotify;
using LedMatrixOS.Core;
using LedMatrixOS.Core.Data;
using LedMatrixOS.Core.Settings;
using LedMatrixOS.Graphics;
using LedMatrixOS.Graphics.Text;
using LedMatrixOS.Graphics.UI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LedMatrixOS.Apps;

/// <summary>
/// Now-playing display for Spotify, built to set a mood in the room: the album cover with a vinyl record spinning out of the sleeve, the
/// title and artist, a hi-fi spectrum analyser and twinkling sparkles in the album's colours, and a confetti burst when a new track starts.
/// Everything is drawn on black in full-brightness colours (an LED panel has little range in dim shades), and moves to a shared beat
/// (<see cref="Groove"/>): live audio when it streams, otherwise a synthetic one. Data comes from <see cref="SpotifyDataService"/> through
/// <see cref="SpotifyFeed"/>; art is decoded once per track there, and progress is interpolated from the app clock between polls.
/// </summary>
[AppMeta(AppCategory.Info, "Now playing on Spotify", "music", "song", "track", "now playing", "album", "player", "vinyl", "visualiser")]
public sealed class SpotifyApp : WidgetApp
{
    public override string Id => "spotify";
    public override string Name => "Spotify";
    public override int FrameRate => 30;

    [Setting("Show Next Track", Description = "Show the next track in the queue under the artist.")]
    public bool ShowNextTrack { get; set; } = true;

    [Setting("Show Visualiser", Description = "Show the spectrum analyser (reacts to live audio when it is streaming, otherwise dances to a steady beat).")]
    public bool ShowVisualiser { get; set; } = true;

    [Setting("Background", Description = "Twinkling sparkles in the album colours behind the text, or plain black.", Options = ["Sparkles", "Off"])]
    public string Background { get; set; } = "Sparkles";

    [Setting("Text Size", Description = "Normal shows title, artist and the next track; Large enlarges the title and artist and drops the next line.", Options = ["Normal", "Large"])]
    public string TextSize { get; set; } = "Normal";

    [Setting("Album Art", Description = "Sleeve: the cover with a record spinning out of it. Record: the cover as a spinning record label. Cover: just the cover. Hide: text gets the full width.", Options = ["Sleeve", "Record", "Cover", "Hide"])]
    public string AlbumArt { get; set; } = "Sleeve";

    [Setting("Celebrate New Tracks", Description = "Burst of confetti in the album colours when the song changes.")]
    public bool CelebrateNewTracks { get; set; } = true;

    [Setting("Show Progress", Description = "Show the progress bar along the bottom.")]
    public bool ShowProgress { get; set; } = true;

    [Setting("Scroll Speed", Description = "How fast long titles scroll, in pixels per second.", Min = 10, Max = 100)]
    public int ScrollSpeed { get; set; } = 30;

    [Setting("Dim When Paused", Description = "How much the display dims while playback is paused (0-100 percent).", Min = 0, Max = 100)]
    public int DimWhenPaused { get; set; } = 40;

    private const int SleeveWidth = NowPlaying.ArtSize + RecordNode.PeekWidth;

    private readonly HttpClient _http;
    private readonly AudioDataService? _audio;
    private readonly SpotifyFeed _feed = new();
    private readonly Groove _groove = new();
    private volatile ILiveData<NowPlaying>? _data;
    private bool _authMissing;

    // View
    private SparklesNode? _sparkles;
    private Node? _playing, _scene, _artPanel, _coverPanel;
    private RecordNode? _record;
    private ConfettiNode? _confetti;
    private StateCard? _card;
    private Clock? _idleClock;
    private Icon? _art;
    private ArtPlaceholder? _placeholder;
    private PauseBadge? _pauseBadge;
    private MarqueeLabel? _title, _artist, _next;
    private Label? _posLabel, _durLabel;
    private HeartNode? _heart;
    private SpectrumNode? _spectrum;
    private Node? _spacer, _barSpacer;
    private ProgressBar? _bar;

    // Track state, rebuilt on a track change only
    private string _trackKey = "";
    private string _titleText = "", _artistText = "", _nextText = "";
    private SpotifyColors _colors = SpotifyColors.Default;
    private Pixel _low = SpotifyColors.SpotifyGreen, _high = SpotifyColors.SpotifyGreen;
    private string _posText = "", _durText = "";
    private int _shownSecond = -1, _shownDuration = -1;
    private int _durationMs;
    private string _appliedSize = "", _appliedArt = "";
    private float _appliedOpacity = -1f;
    private TimeSpan _trackStart;
    private bool _artLoading;
    private bool _settled;

    // Progress interpolation: the position at an anchor time, advanced by the app clock while playing
    private NowPlaying? _lastSnapshot;
    private int _anchorMs;
    private TimeSpan _anchorTime;
    private bool _isPlaying;
    private TimeSpan _now;

    public SpotifyApp(HttpClient httpClient)
    {
        _http = httpClient;
    }

    [ActivatorUtilitiesConstructor]
    public SpotifyApp(HttpClient httpClient, AudioDataService audioService)
    {
        _http = httpClient;
        _audio = audioService;
    }

    /// <summary>The state currently shown (tests and diagnostics).</summary>
    internal SpotifyState State { get; private set; } = SpotifyState.Loading;

    /// <summary>Playback position, interpolated from the app clock.</summary>
    internal int PositionMs => !_isPlaying ? _anchorMs : Math.Min(_durationMs > 0 ? _durationMs : int.MaxValue, _anchorMs + (int)(_now - _anchorTime).TotalMilliseconds);

    /// <summary>True while a new-track confetti burst is in the air (tests).</summary>
    internal bool Celebrating => _confetti?.Busy ?? false;

    /// <summary>How far the record is out of its sleeve, 0..1 (tests).</summary>
    internal float RecordSlide => _record?.Slide ?? 0f;

    // ---- view -------------------------------------------------------------------------------------------------------------------

    protected override Node Build()
    {
        _sparkles = new SparklesNode { Groove = _groove, StartX = SleeveWidth };

        _record = new RecordNode();
        _art = new Icon();
        _placeholder = new ArtPlaceholder();
        _pauseBadge = new PauseBadge { HAlign = Align.End, VAlign = Align.End, Margin = new Thickness(0, 0, 3, 3), Visible = false };
        _coverPanel = new Panel { Width = NowPlaying.ArtSize, Height = NowPlaying.ArtSize, HAlign = Align.Start, Children = { _placeholder, _art, _pauseBadge } };
        _artPanel = new Panel { Width = SleeveWidth, Height = NowPlaying.ArtSize, Children = { _record, _coverPanel } };

        _title = new MarqueeLabel(() => _titleText) { Style = new TextStyle(Fonts.Big, Pixel.White) };
        _artist = new MarqueeLabel(() => _artistText) { Style = ArtistStyle(_high) };
        _next = new MarqueeLabel(() => _nextText) { Style = new TextStyle(Fonts.QuiteSmall, new Pixel(175, 175, 188), Shadow: true), Margin = new Thickness(0, 1, 0, 0) };

        _spectrum = new SpectrumNode { Groove = _groove, Grow = 1, Margin = new Thickness(0, 2, 0, 2) };
        _spacer = new Panel { Grow = 1, Visible = false };

        var timeStyle = new TextStyle(Fonts.QuiteSmall, new Pixel(225, 225, 232), Shadow: false);
        _posLabel = new Label(() => _posText) { Style = timeStyle, VAlign = Align.Center };
        _durLabel = new Label(() => _durText) { Style = timeStyle, VAlign = Align.Center };
        _heart = new HeartNode { Groove = _groove, VAlign = Align.Center, Margin = new Thickness(0, 0, 4, 0) };
        _bar = new ProgressBar(() => Progress01()) { Thickness = 2, Background = new Pixel(48, 48, 58), Grow = 1, VAlign = Align.Center, Margin = new Thickness(4, 0, 4, 0) };
        _barSpacer = new Panel { Grow = 1, Visible = false };
        var bottomRow = new Stack(Orientation.Horizontal)
        {
            CrossAlign = Align.Center,
            Children = { _posLabel, _bar, _barSpacer, _heart, _durLabel },
        };

        var info = new Stack(Orientation.Vertical)
        {
            HAlign = Align.Stretch,
            VAlign = Align.Stretch,
            CrossAlign = Align.Stretch,
            Padding = new Thickness(5, 1, 4, 1),
            Children = { _title, _artist, _next, _spectrum, _spacer, bottomRow },
        };

        _playing = new Dock { HAlign = Align.Stretch, VAlign = Align.Stretch, Left = _artPanel, Fill = info };

        _card = new StateCard();
        _idleClock = new Clock("HH:mm", Time)
        {
            Style = new TextStyle(Fonts.Small, new Pixel(130, 130, 140), Shadow: false),
            HAlign = Align.End,
            VAlign = Align.Start,
            Margin = new Thickness(0, 4, 6, 0),
        };
        _confetti = new ConfettiNode();

        // The sparkles and the track view share one group so pausing can dim them together; confetti flies over everything.
        _scene = new Panel { HAlign = Align.Stretch, VAlign = Align.Stretch, Children = { _sparkles, _playing } };
        _appliedSize = _appliedArt = "";
        _appliedOpacity = -1f;
        _settled = false;
        return new Panel { _scene, _card, _idleClock, _confetti };
    }

    private TextStyle ArtistStyle(Pixel color) => new(Large ? Fonts.Big : Fonts.Small, Pixel.Lerp(color, Pixel.White, 0.12f), Shadow: true);

    private float Progress01() => _durationMs > 0 ? Math.Clamp(PositionMs / (float)_durationMs, 0f, 1f) : 0f;

    // ---- per frame --------------------------------------------------------------------------------------------------------------

    public override void Update(FrameContext context, CancellationToken cancellationToken)
    {
        _ = Host;   // builds the tree on the first frame
        _now = context.Time;

        var data = _data;
        var np = data?.Value;
        State = StateFor(data, np);
        if (State == SpotifyState.Playing) Follow(np!);

        bool playing = State == SpotifyState.Playing;
        _groove.Update(context, _audio, playing && _isPlaying);
        ApplyLayoutSettings();
        _playing!.Visible = playing;
        _card!.Visible = !playing;
        _card.State = State;
        _idleClock!.Visible = State == SpotifyState.Idle;
        _sparkles!.Visible = playing;
        _sparkles.Enabled = Background != "Off";

        if (playing)
        {
            var mode = ArtModeSetting;
            bool hasArt = _lastSnapshot!.Art is not null;
            _art!.Visible = mode != ArtMode.Record;
            _placeholder!.Visible = mode != ArtMode.Record && !hasArt;
            _placeholder.Loading = _artLoading && !hasArt && _now - _trackStart < ArtLoadingGrace;
            _pauseBadge!.Visible = !_isPlaying && mode != ArtMode.Hide;
            _record!.Playing = _isPlaying;
            if (!_settled) { _record.Settle(); _settled = true; }

            _next!.Visible = ShowNextTrack && _nextText.Length > 0 && !Large;
            _spectrum!.Visible = ShowVisualiser;
            _spacer!.Visible = !ShowVisualiser;
            _bar!.Visible = ShowProgress;
            _barSpacer!.Visible = !ShowProgress;
            float opacity = _isPlaying ? 1f : 1f - Math.Clamp(DimWhenPaused, 0, 100) / 100f;
            if (opacity != _appliedOpacity) { _appliedOpacity = opacity; _scene!.Opacity = opacity; }
            _heart!.Visible = _lastSnapshot.IsSaved;
            UpdateTime();
        }

        base.Update(context, cancellationToken);
    }

    private static readonly TimeSpan ArtLoadingGrace = TimeSpan.FromSeconds(6);

    private bool Large => TextSize == "Large";

    /// <summary>The album art mode; values from older versions ("Show") mean the default sleeve.</summary>
    private ArtMode ArtModeSetting => AlbumArt switch
    {
        "Hide" => ArtMode.Hide,
        "Record" => ArtMode.Record,
        "Cover" => ArtMode.Cover,
        _ => ArtMode.Sleeve,
    };

    /// <summary>Applies Text Size, Album Art and Scroll Speed; the heavier parts only when the setting actually changed.</summary>
    private void ApplyLayoutSettings()
    {
        if (_title is null) return;
        int speed = Math.Clamp(ScrollSpeed, 10, 100);
        _title.Speed = speed;
        _artist!.Speed = speed;
        _next!.Speed = speed;

        if (!string.Equals(_appliedSize, TextSize, StringComparison.Ordinal))
        {
            _appliedSize = TextSize;
            _title.Style = new TextStyle(Large ? SpotifyFonts.Large : Fonts.Big, Pixel.White);
            _artist.Style = ArtistStyle(_high);
        }

        if (!string.Equals(_appliedArt, AlbumArt, StringComparison.Ordinal))
        {
            _appliedArt = AlbumArt;
            var mode = ArtModeSetting;
            _artPanel!.Visible = mode != ArtMode.Hide;
            _artPanel.Width = mode == ArtMode.Sleeve ? SleeveWidth : NowPlaying.ArtSize;
            _record!.Visible = mode is ArtMode.Sleeve or ArtMode.Record;
            _record.Mode = mode;
            _record.Settle();
            _sparkles!.StartX = mode switch { ArtMode.Hide => 0, ArtMode.Sleeve => SleeveWidth, _ => NowPlaying.ArtSize };
        }
    }

    private SpotifyState StateFor(ILiveData<NowPlaying>? data, NowPlaying? np)
    {
        if (_authMissing) return SpotifyState.NoLogin;
        if (data is null) return SpotifyState.Loading;
        if (data.Error is not null && np is null) return SpotifyState.Offline;
        if (np is null) return SpotifyState.Loading;
        return np.HasTrack ? SpotifyState.Playing : SpotifyState.Idle;
    }

    /// <summary>Applies a new snapshot: a different track resets the view; otherwise progress is only re-anchored if it drifted.</summary>
    private void Follow(NowPlaying np)
    {
        if (!ReferenceEquals(np, _lastSnapshot))
        {
            bool newTrack = np.Key != _trackKey || _lastSnapshot is null;
            bool firstTrack = _trackKey.Length == 0;
            _lastSnapshot = np;

            if (newTrack) ApplyTrack(np, celebrate: !firstTrack && np.IsPlaying);
            _durationMs = np.DurationMs;

            bool resync = newTrack || np.IsPlaying != _isPlaying || Math.Abs(np.ProgressMs - PositionMs) > 1500;
            _isPlaying = np.IsPlaying;
            if (resync)
            {
                _anchorMs = np.ProgressMs;
                _anchorTime = _now;
                _shownSecond = -1;
            }

            _nextText = string.IsNullOrEmpty(np.NextTitle) ? "" : "Next: " + np.NextTitle;
        }
    }

    private void ApplyTrack(NowPlaying np, bool celebrate)
    {
        _trackKey = np.Key;
        _titleText = np.Title;
        _artistText = np.Artist;
        _colors = SpotifyColors.From(np.Palette);
        (_low, _high) = _colors.Lit();

        _art!.Sprite = np.Art;
        _trackStart = _now;
        _artLoading = np.ArtLoading;
        _placeholder!.Colors = _colors;
        _artist!.Style = ArtistStyle(_high);
        _bar!.Fill = _high;
        _heart!.Color = _high;
        _spectrum!.Low = _low;
        _spectrum.High = _high;
        _sparkles!.Low = _low;
        _sparkles.High = _high;
        _record!.Art = np.Art;
        _record.Label = _high;
        _record.Sheen = _low;

        if (celebrate)
        {
            var mode = ArtModeSetting;
            if (mode == ArtMode.Sleeve) _record.Swap();
            if (CelebrateNewTracks)
                _confetti!.Celebrate(mode switch { ArtMode.Hide => 4, ArtMode.Sleeve => SleeveWidth - 4, _ => NowPlaying.ArtSize - 4 }, _low, _high);
        }
    }

    private void UpdateTime()
    {
        int seconds = PositionMs / 1000;
        if (seconds != _shownSecond)
        {
            _shownSecond = seconds;
            _posText = Mmss(seconds);
        }
        if (_durationMs != _shownDuration)
        {
            _shownDuration = _durationMs;
            _durText = _durationMs > 0 ? Mmss(_durationMs / 1000) : "";
        }
    }

    private static string Mmss(int totalSeconds) => string.Create(CultureInfo.InvariantCulture, $"{totalSeconds / 60}:{totalSeconds % 60:00}");

    // ---- lifecycle & data -------------------------------------------------------------------------------------------------------

    public override async Task OnActivatedAsync((int height, int width) dimensions, IConfiguration configuration, CancellationToken cancellationToken)
    {
        await base.OnActivatedAsync(dimensions, configuration, cancellationToken);

        var clientId = configuration["Spotify:ClientId"];
        var clientSecret = configuration["Spotify:ClientSecret"];
        _authMissing = string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret);
        _lastSnapshot = null;
        _trackKey = "";
        _settled = false;
        if (_authMissing) return;

        var service = new SpotifyDataService(_http, clientId!, clientSecret!);
        RunInBackground(ct => _feed.RunServiceAsync(service, ct));
        _data = Poll(TimeSpan.FromSeconds(1), ct => _feed.ReadAsync(ct))!;
    }

    /// <summary>Test seam: replaces the data source (call before the first frame).</summary>
    internal void UseData(ILiveData<NowPlaying>? data, bool authMissing = false)
    {
        _data = data;
        _authMissing = authMissing;
        _lastSnapshot = null;
        _trackKey = "";
        _settled = false;
    }
}
