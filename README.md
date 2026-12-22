# Arctis Slim

A small Windows app for the SteelSeries Arctis Pro Wireless (USB `1038:1290`). One file, no installer, no service, no tray icon.
The base station stores its own settings, so nothing has to keep running. Unofficial; not affiliated with SteelSeries.

## Use

Run `build.ps1` once to create `ArctisSlim.exe`. Start it, change a setting, close the window. Each change is read back from the base station, then saved there.

From a shortcut or script:

    ArctisSlim.exe --status
    ArctisSlim.exe sidetone=5 brightness=8

| Key | Values |
|---|---|
| `sidetone` | 0 to 9 |
| `mutelight`, `brightness` | 0 to 10 |
| `autooff` | 0 (never), 1, 2, 3, 6, 9 (x 10 minutes) |
| `timeout` | 3 to 60 in steps of 3 (x 10 seconds) |
| `idlemode` | 0 dim, 1 screen off, 2 screensaver |
| `eq` | 0 to 6 |
| `limiter`, `btautostart`, `btmutegame` | 0 or 1 |
| `dts` | 0 or 1 |
| `surround` | 0 studio, 1 game, 2 cinema |
| `stereo` | 1 small room, 2 large room, 3 default |
| `bass` | 0 (off) to 80 |
| `dialogue` | 0 (off) to 75 |

SteelSeries GG writes its own values when it runs. Quit it and turn off its autostart if you use this app instead.

## DTS and microphone

- **DTS Headphone:X v2** is a Windows driver effect on the "Arctis Pro Wireless Game" output. It came with GG. The app uses the
  control library that DTS installs with the driver (`dtscnt64.dll`), so no admin rights and no running GG are needed.
- **Live preview** plays the microphone to the headset's Chat output and shows its level. Nothing is recorded or stored.
  It stops when the window is minimized or closed.

## Updates

- **Firmware:** SteelSeries ships headset firmware only inside the GG package. The app compares versions, downloads a newer GG,
  checks its checksum and publisher signature, and starts the installer. GG does the flashing: the flashing protocol is not
  public, and a wrong guess could brick the headset.
- **Driver:** the headset uses Microsoft's own USB audio driver. The app searches Windows Update for a headset driver and opens
  the optional updates page if there is one.

## Build

`build.ps1` uses the C# compiler that ships with Windows. `build.ps1 -Test` builds `tests\SelfTest.exe`.
`SelfTest.exe dts-sound` plays quiet tones and measures what DTS does to them, then restores your settings.

## Protocol

Each command is a 33-byte HID report on interface 0: `00 <command> AA <value>`. `90 AA` saves. `12 AA` returns the settings:

| Setting | Command | Byte in the `12` reply |
|---|---|---|
| Sidetone | `39` | 0 |
| Volume limiter | `27` | 1 (inferred, not tested by switching) |
| Auto-off | `3C` | 2 |
| Equalizer preset | `2E` | 3 |
| Mic mute light | `3E` | 4 |
| Screen brightness | `85` | 6 |
| Screen idle timeout | `60` | 11 |
| Idle mode | `89` | 12 |
| Bluetooth auto-start | `62` | 13 |
| Mute game audio in calls | `63` | 14 |

Sources: [Chris Smith's write-up](https://chameth.com/reverse-engineering-arctis-pro-wireless-headset/),
[HeadsetControl](https://github.com/Sapd/HeadsetControl/blob/master/lib/devices/steelseries_arctis_pro_wireless.hpp),
[ReSteel](https://github.com/pcnorden/ReSteel),
[Arctis Sound Manager](https://github.com/loteran/Arctis-Sound-Manager),
[clawd-series](https://github.com/alex-cortina/clawd-series) (equalizer names).
The reply bytes were measured on firmware 1.17 / 1.10 / 1.12.
