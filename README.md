# LedMatrixOS

Software for a **256x64 RGB LED matrix** driven by a **Raspberry Pi**. It ships with 50 apps (clocks, live transport boards, weather, now-playing, generative art and gamepad games), a scheduler, overlays and a REST API. A phone app and a Home Assistant integration control it. Built with .NET 10. A simulator with a live browser preview means you can develop without the hardware.

![Spotify now playing](docs/images/spotify.png)

## Gallery

All images below come from the golden-image tests, enlarged to look like the panel.

| | |
|---|---|
| ![Home](docs/images/home.png) **Home**: clock with a sky that follows the sun | ![Weather](docs/images/weather.png) **Weather**: conditions plus an hourly chart |
| ![Tube departures](docs/images/tube-departures.png) **Tube Departures**: split by platform | ![Rail departures](docs/images/rail-departures.png) **Rail Departures**: National Rail board |
| ![Commute](docs/images/commute.png) **Commute**: when to leave for your train | ![Flip clock](docs/images/flip-clock.png) **Clock**: flip style |
| ![Plane spotter](docs/images/plane-spotter.png) **Plane Spotter**: aircraft overhead | ![ISS tracker](docs/images/iss-tracker.png) **ISS Tracker** |
| ![Home Assistant](docs/images/home-assistant.png) **Home Assistant** tiles with sparklines | ![Train Sim Live](docs/images/train-sim.png) **Train Sim Live**: cab display for Train Sim World |
| ![Demoscene](docs/images/demoscene.png) **Demoscene**: plasma, tunnels, metaballs | |

## Features

- 🎨 **50 apps** built on a widget, animation and particle toolkit, with smooth transitions between them
- 📱 **Phone app** (Flutter, Android/iOS): pick apps, edit settings with a live preview, set schedules, send notifications, upload media, design screens and play games with an on-screen gamepad
- 🧩 **Custom screens**: design your own layouts as JSON (text, clocks, live data bindings) without writing code
- 🗓️ **Scheduler**: playlists that rotate apps, and rules such as "weekdays 07:15-08:45: commute" or "23:00-07:00: dim"
- 🔔 **Overlays**: toasts, corner badges and full-screen alerts drawn over whatever is running
- 🎮 **Games**: Snake, Tetris, Breakout and Pong, played over a WebSocket gamepad
- 🖼️ **Media**: show uploaded images and animated GIFs
- 🎵 **Audio-reactive** visualisers fed by a streamed audio endpoint
- 🏠 **Home Assistant** integration (light, select, number and sensor entities)
- 🖥️ **Simulator** with a live WebSocket preview in the browser
- 🛡️ **Crash card**: an app that throws shows its error on the panel instead of freezing
- ✅ **Tested**: golden-image snapshots and zero-allocation checks for every app

## Built-in apps

| Category | Apps (id) |
|---|---|
| Clocks & day | Home (`home`), Clock (`clock`: digital, animated or flip), Sky Clock (`sky-clock`), Calendar (`calendar`), Morning Briefing (`morning-briefing`), Countdown Timer (`countdown-timer`), Pomodoro (`pomodoro`), Bin Day (`bin-day`) |
| Travel | Commute (`commute`), Tube Departures (`tube-departures`), Tube Status (`tube-status`), Tube Line (`tube-line`), Bus Arrivals (`bus-arrivals`), Rail Departures (`rail-departures`), Journey Planner (`journey`), Cycle Hub (`cycle-hub`), Road Disruptions (`road-disruptions`), Plane Spotter (`plane-spotter`) |
| Info | Weather (`weather`), Air Quality (`air-quality`), Tides (`tides`), ISS Tracker (`iss-tracker`), Stocks (`stocks`), RSS Ticker (`rss-ticker`), Home Assistant (`ha-tiles`), Spotify (`spotify`), Scrolling Text (`scrolling-text`), QR Code (`qr`, also Wi-Fi join codes) |
| Ambient | Demoscene (`demoscene`), Alive (`alive`: boids, falling sand, reaction-diffusion, Lenia), Aquarium (`aquarium`), Pet (`pet`), Life (`life`), Fire (`fire`), Matrix Rain (`matrix-rain`), Rainbow Spiral (`rainbow-spiral`), Geometric Patterns (`geometric-patterns`), Bouncing Balls (`bouncing-balls`), DVD Logo (`dvd-logo`), Equalizer (`equalizer`), Party Mode (`party`), Solid Color (`solid_color`) |
| Games | Snake (`snake`), Tetris (`tetris`), Breakout (`breakout`), Pong (`pong`), Train Sim Live (`train-sim`) |
| Media | Media Player (`media`) |
| Developer | Custom screens (`screen:<id>`), Widget Demo (`widget-demo`), Input Test (`input-test`) |

`GET /api/apps` lists every app with its category, description and search keywords. Apps with settings expose them through `GET /api/apps/{id}/settings`.

### Config keys

Settings you change from the phone app are stored per app. Data sources, locations and secrets come from configuration:

| Key | Used by |
|---|---|
| `Weather:Location`, `Weather:Units` | Weather, Home, Commute, Sky Clock (place name or `lat,lon`; Open-Meteo, no key needed) |
| `TFL:AppKey` | All TfL apps (Tube, Bus, Journey, Cycle Hub, Road Disruptions) |
| `Commute:StationId`, `Commute:WalkMinutes` | Commute |
| `TubeDeparturesApp:StationId`, `TubeLineApp:LineId` | Tube apps |
| `BusArrivals:StopIds`, `CycleHub:DockIds`, `Journey:From`, `Journey:To` | Bus, Cycle Hub, Journey |
| `Calendar:IcsUrl` | Calendar (an `.ics` feed; `webcal://` works) |
| `HomeAssistant:BaseUrl`, `HomeAssistant:Token`, `HomeAssistant:Entities` | Home Assistant tiles (long-lived access token) |
| `Spotify:ClientId`, `Spotify:ClientSecret` | Spotify |
| `PlaneSpotter:Latitude/Longitude`, `IssTracker:Latitude/Longitude` | Plane Spotter, ISS Tracker |
| `AirQuality:Location`, `Tides:Location`, `Rss:Feeds`, `BinDay:Bins` | Air Quality, Tides, RSS Ticker, Bin Day |
| `TrainSim:BridgeAddress` | Train Sim Live (`host:port` of the tsw-companion bridge, default `localhost:31280`) |
| `Display:Width`, `Display:Height` | Display size (default 256x64) |
| `DataDir` | Where app settings, screens and the schedule are stored |

Put secrets in `appsettings.local.json`, which is not committed. Private URLs and tokens are config only, so they can never be read back through the API.

### Train Sim Live

`train-sim` shows live Train Sim World telemetry (speed against the limit, next signal, next limit change, next stop with dwell countdown, power/brake, loco and game clock) from the tsw-companion bridge running on the gaming PC:

1. On the gaming PC run `npm start` in `tsw-companion` and allow Node.js through Windows Firewall (private networks) so the Pi can reach port 31280.
2. Set the app's **Bridge Address** to the PC's `IP:31280`, or put it in config as `TrainSim:BridgeAddress`.
3. Pick **Units**. The app connects over a WebSocket while it is on screen and reconnects with backoff if the bridge goes away.

## Getting started

### Requirements

- **Simulator:** .NET 10 SDK on Windows, Linux or macOS
- **Hardware:** Raspberry Pi (tested on Pi 3/4), .NET 10 runtime (ARM), RGB LED panels (4 chained 64x64 P5 panels by default), the [rpi-rgb-led-matrix](https://github.com/hzeller/rpi-rgb-led-matrix) library, and root for GPIO

### Run the simulator

```bash
git clone https://github.com/benfl3713/LedMatrixOS.git
cd LedMatrixOS/src/LedMatrixOS
dotnet run --environment Development
```

Open `http://localhost:5005` for the live preview. `appsettings.Development.json` already sets `Matrix:UseSimulator`.

### Run on a Raspberry Pi

```bash
cd src/LedMatrixOS
sudo dotnet run --environment Production
```

Panel wiring lives in the `Matrix` section of `appsettings.json`:

| Setting | Description | Default |
|---|---|---|
| `Rows` / `Cols` | Pixels per panel | 64 / 64 |
| `ChainLength` | Number of chained panels | 4 |
| `HardwareMapping` | Hardware mapping type | `adafruit-hat-pwm` |
| `GpioSlowdown` | GPIO slowdown factor (1-4) | 4 |
| `PwmBits` | PWM bits (1-11, lower = faster) | 7 |
| `ShowRefreshRate` | Print the refresh rate to the console | false |

`Display:Width`/`Display:Height` set the logical canvas; the `Matrix` values only describe the physical panels.

### Phone app

The Flutter app is in [`flutter_app/`](flutter_app/README.md). Point it at the Pi's address (for example `192.168.1.50:5005`) or let it scan your network.

## REST API

| Area | Endpoints |
|---|---|
| Apps | `GET /api/apps`, `POST /api/apps/{id}`, `GET`/`POST /api/apps/{id}/settings`, `GET /api/apps/{id}/settings/{key}/options` |
| Display | `GET /api/settings`, `POST /api/settings/brightness/{0-100}`, `POST /api/settings/power/{true\|false}`, `GET /api/transitions`, `POST /api/settings/transition/{name}` |
| Schedule | `GET`/`PUT /api/schedule`, `GET /api/schedule/status`, `POST /api/schedule/reload` |
| Overlays | `POST /api/overlays/toast`, `POST /api/overlays/badge`, `GET /api/overlays`, `DELETE /api/overlays/{id}`, `DELETE /api/overlays` |
| Notifications | `POST /api/notifications/message` (full-screen alert), `POST /api/notifications` (red flash) |
| Screens | `GET /api/screens`, `GET`/`PUT`/`DELETE /api/screens/{id}`, `GET /api/screens/schema`, `POST /api/screens/preview` |
| Media | `GET`/`POST /api/media`, `GET /api/media/capabilities`, `GET /api/media/{id}/thumb`, `DELETE /api/media/{id}` |
| Input | `POST /api/input`, `GET /ws/input` (WebSocket gamepad) |
| Audio | `POST /api/audio/stream`, `GET /api/audio/status` |
| Preview | `GET /ws/preview` (binary frames: `[width u16 LE][height u16 LE][RGB bytes]`), `GET /preview` (PNG, simulator only) |
| Health | `GET /api/health` |

Examples:

```bash
curl -X POST http://localhost:5005/api/apps/weather
curl -X POST http://localhost:5005/api/settings/brightness/50
curl -X POST http://localhost:5005/api/overlays/toast -H "Content-Type: application/json" \
     -d '{"message":"Dinner","seconds":4}'
```

The `*.http` files in `src/LedMatrixOS/` have more samples.

### Schedule

`schedule.json` holds `playlists` (apps with durations and optional per-entry `settings`) and `rules` (time window, `daysMask` where Sun=1, Mon=2, ... Sat=64, optional `brightnessOverride` and `priority`). Times are local. See `src/LedMatrixOS/schedule.example.json`, or edit it from the phone app. A manual app switch sticks until the playlist next rotates.

## Writing an app

Describe a tree of widgets once; the framework lays it out, animates and draws it. Settings come from attributes and data from `Poll`:

```csharp
[AppMeta(AppCategory.Info, "Says hello", "greeting")]
public class HelloApp : WidgetApp
{
    public override string Id => "hello";
    public override string Name => "Hello";

    [Setting("Greeting", Description = "Text to show")]
    public string Greeting { get; set; } = "HELLO";

    protected override Node Build() => new Stack(Orientation.Vertical)
    {
        Children =
        {
            new Label(() => Greeting) { Style = new TextStyle(Fonts.Big, new Pixel(120, 220, 240)) },
            new Clock("HH:mm", Time),
        },
    };
}
```

Then register it in `BuiltInApps.GetAll()` in `src/LedMatrixOS.Apps/Apps.cs`.

A few rules keep the display smooth:

- Use `Time` and the frame context, never `DateTime.Now`, so tests can drive the clock.
- Steady-state rendering must not allocate: cache `TextRun`s and rebuild strings only when data changes.
- Add a test with golden images and an allocation check. `CommuteApp` and `tests/LedMatrixOS.Tests/CommuteAppTests.cs` are a good template.

## Project layout

```
src/
  LedMatrixOS/                     ASP.NET Core host: DI, device selection, REST endpoints, schedule runner, web preview
  LedMatrixOS.Core/                Render engine, transitions, animation, scheduling, overlays, screens schema, crash guard
  LedMatrixOS.Graphics/            Fonts and text, widget layer, particles, effects
  LedMatrixOS.Apps/                The built-in apps
  LedMatrixOS.Hardware.RpiLedMatrix/  Raspberry Pi backend (librgbmatrix bindings)
  LedMatrixOS.Hardware.Simulator/  Simulated device
tests/LedMatrixOS.Tests/           Unit, golden-image and allocation tests
flutter_app/                       Phone app
homeassistant/                     Home Assistant custom integration
docs/                              Roadmaps and README images
```

## Development

```bash
dotnet build
dotnet test
```

Golden-image tests compare against `tests/LedMatrixOS.Tests/Snapshots`. When a visual change is intended, review the images and regenerate with `UPDATE_SNAPSHOTS=1 dotnet test`; set `LED_PREVIEW_DIR` to also write enlarged previews.

## Troubleshooting

**`librgbmatrix.so` not found:** install the rpi-rgb-led-matrix library (`sudo apt-get install librgbmatrix-dev`).

**Permission denied on the Pi:** the matrix needs root, so run with `sudo`.

**Settings, screens or schedule won't save:** the LED library drops root to the `daemon` user once the matrix starts, so files next to the binary can fail to write. Start with `--led-no-drop-privs`, or point `DataDir` at a directory that user can write:

```bash
sudo mkdir -p /var/lib/ledmatrixos && sudo chown daemon:daemon /var/lib/ledmatrixos
# then set DataDir=/var/lib/ledmatrixos
```

Existing files next to the binary are copied over on first start.

**Flickering:** raise `GpioSlowdown`, lower `PwmBits`, and check the power supply (LED panels draw a lot of current).

## Contributing

Contributions are welcome. Work on a branch and open a pull request against `main`.

## Acknowledgments

- [.NET 10](https://dotnet.microsoft.com/) and [SixLabors.ImageSharp](https://github.com/SixLabors/ImageSharp)
- [rpi-rgb-led-matrix](https://github.com/hzeller/rpi-rgb-led-matrix) by Henner Zeller
- [Open-Meteo](https://open-meteo.com/) and [TfL Unified API](https://api.tfl.gov.uk/) for data
