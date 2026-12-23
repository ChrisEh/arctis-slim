# Arctis Slim

A small Windows app for the SteelSeries Arctis Pro Wireless (USB `1038:1290`). One small file, no service.
The base station stores its own settings, so nothing has to keep running unless you want automatic updates. Unofficial; not affiliated with SteelSeries.

![The Arctis Slim window with the orange theme](docs/window-orange.png)

Six accent colors on the same dark background, picked with the dots at the top of the window:

![The mixer in orange, purple, blue, teal, pink and red](docs/themes.png)

<details><summary>The whole window in purple</summary>

![The Arctis Slim window with the purple theme](docs/window-purple.png)

</details>

## Compared with SteelSeries GG

Only what matters for this headset. GG also supports other devices and has features that are left out here.

### Load

| | Arctis Slim 1.3.0 | SteelSeries GG 126 |
|---|---|---|
| Download | 0.1 MB | 442 MB |
| Space on disk | 0.1 MB | about 1.4 GB |
| Processes | 1, or none when closed | 4 |
| Memory, window minimized (private / working set) | 33 / 61 MB | 209 / 355 MB |
| Memory, notification area only (private / working set) | 23 / 33 MB | not measured |
| CPU time, window minimized | 16 ms in 20 s | 31 ms in 25 s |

Measured once each on one Windows 11 PC, with nothing playing; your numbers will differ. For GG, all of its processes are added up,
so shared memory counts more than once in its working set. Both use next to no CPU when idle: the real difference is memory, disk
space and what has to keep running. Frame rates in games were not measured.

### Features

| | Arctis Slim | SteelSeries GG |
|---|---|---|
| Sidetone, mic mute light, live mic preview | yes | yes |
| Auto-off, Bluetooth options | yes | yes |
| Station screen: brightness, idle time, idle mode | yes | yes |
| DTS Headphone:X with surround, stereo, bass and dialogue settings | yes, with the driver GG installed | yes |
| Equalizer | the station's presets | own curves in [Sonar](https://steelseries.com/gg/sonar) |
| Game / chat volume | Windows volumes of both outputs | in Sonar |
| Several named profiles | yes, and it imports the ones from GG | yes |
| Headset firmware | finds and downloads it, GG flashes it | yes |
| Settings from the command line | yes | not known |
| Works without a background process | yes | not tested |

**Keep GG if** you want Sonar or draw your own equalizer curves.

## Install

1. Download `ArctisSlim.exe` from the [latest release](https://github.com/ChrisEh/arctis-slim/releases/latest) and start it.
2. Click **Install** at the top right. That copies the app to `%LOCALAPPDATA%\Programs\Arctis Slim` and adds a desktop and a
   Start menu shortcut. No admin rights needed. You can also skip this and run the file from anywhere.

The app is not code-signed, so Windows SmartScreen may warn on the first start. To uninstall, switch off background mode, then delete that folder and the two shortcuts.

**Updating:** when the window opens, the app asks GitHub for the newest release. If there is one, click **Update**: it downloads the
file, compares it with the SHA-256 checksum GitHub publishes, replaces itself and restarts.

Each kind of update has its own switch in the Updates card. All of them are off at first:

- **App:** a new version is installed without asking and used from the next start. Switched off, the app only tells you about it.
- **Firmware:** the app looks for a newer GG package (the only source of firmware), downloads it (about 440 MB) and verifies it, but not on
  metered connections.
- **Driver:** the app looks for a headset driver on Windows Update and tells you if there is one.

The checks run when you open the app. With **Keep running in the background**, the app stays in the notification area, starts with
Windows and checks once a day, but not while a full-screen game runs. It then also tells you about new firmware if that switch is off.

**Installing GG, flashing firmware and installing drivers always need your click:** the first asks for admin rights, GG does the
flashing, and Windows Update installs the drivers.
## Use

Start the app, change a setting, close the window. Each change is read back from the base station, then saved there.

From a shortcut or script:

    ArctisSlim.exe --status
    ArctisSlim.exe sidetone=5 brightness=8
    ArctisSlim.exe --profiles
    ArctisSlim.exe --profile "Night"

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
| `gamevolume`, `chatvolume` | 0 to 100 |

SteelSeries GG writes its own values when it runs. Quit it and turn off its autostart if you use this app instead.

## Profiles

![The profile view with four profiles and one found in SteelSeries GG](docs/profiles.png)

The button at the top of the window shows the active profile and opens the profile view. There you create, rename, duplicate, compare and
delete profiles, and switch between them. In background mode, the icon in the notification area switches them too.

- **You start with one profile, "Default".** It takes over what the headset is set to.
- **Every change is saved in the active profile by itself.** There is no save button. For a variant, create or duplicate a profile first.
- A profile holds all headset, microphone, base station, Bluetooth and DTS settings. The game and chat volumes are not part of it, so
  that switching never makes anything louder.
- If the headset was changed outside the app, for example at the base station, the profile view shows the difference. You choose whether to
  apply the profile again or keep the new values.

Profiles are stored in `HKCU\Software\ArctisSlim\Profiles`.
**Import from SteelSeries GG:** the profile view also lists the headset configurations GG has saved on this PC. Importing one creates a
new profile and changes nothing on the headset until you use it. The app opens GG's database read-only, with the SQLite library that is
part of Windows, and asks only for the rows of this headset. An equalizer curve you drew yourself is not imported, because no public
command for it is known.

## Status icons and mixer

- The icons show the headset connection, the battery in the headset and the one in the station's charger. The station reports only
  bars (0 to 4) and no charge state, so "charging" means: in the charger and not yet at four bars.
- The mixer sets the Windows volumes of the headset's Game and Chat outputs. The balance keeps the louder one and lowers the other.
  It does not read or move the ChatMix dial setting of the base station; no public command for that is known.

## DTS and microphone

- **DTS Headphone:X v2** is a Windows driver effect on the "Arctis Pro Wireless Game" output. It came with GG. The app uses the
  control library that DTS installs with the driver (`dtscnt64.dll`), so no admin rights and no running GG are needed.
- **Live preview** plays the microphone to the headset's Chat output and shows its level. Nothing is recorded or stored.
  It stops when the window is minimized or closed.

## Updates

- **Firmware:** SteelSeries ships headset firmware only inside the GG package. The app compares versions, downloads a newer GG,
  checks its checksum and publisher signature, and starts the installer. GG does the flashing: the flashing protocol is not
  public, and a wrong guess could brick the headset.
- **Cleaning up:** downloaded files are deleted after the installation, after a failed download, and when the app starts or closes.
  With automatic firmware downloads or background mode, a verified package that still waits for your click is kept.
- **Uninstalling GG yourself:** if GG is installed, the Updates card has an **Uninstall** button. After a confirmation it opens GG's own
  uninstaller, once its signature is checked. That removes GG for all your SteelSeries devices.
- **Removing GG automatically:** if there was no GG on the PC and the app installed it for a firmware update, the app removes it again once the
  firmware is current; in background mode it asks for a click first. **A GG that was already there is never removed without you asking for it**, and neither is one you install yourself later. Neither
  way has been tested with the real GG uninstaller yet, and it is not known whether that also removes the DTS driver.
- **Driver:** the headset uses Microsoft's own USB audio driver. The app searches Windows Update for a headset driver and opens
  the optional updates page if there is one.

## Build

`build.ps1` creates `ArctisSlim.exe` with the C# compiler that ships with Windows. `build.ps1 -Test` builds `tests\SelfTest.exe`.
`SelfTest.exe dts-sound` plays quiet tones and measures what DTS does to them, then restores your settings.

To release: raise the version in `src/Version.cs`, build, and publish a GitHub release with the tag `v<major>.<minor>.<patch>` and
`ArctisSlim.exe` attached. The updater refuses a file whose version differs from its tag.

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
