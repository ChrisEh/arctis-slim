# Arctis Slim

A small Windows app for the SteelSeries Arctis Pro Wireless (USB `1038:1290`). One small file, no service.
The base station stores its own settings, so nothing has to keep running unless you want profiles per game, a battery warning or automatic updates. Unofficial; not affiliated with SteelSeries.

![The Arctis Slim window with the orange theme](docs/window-orange.png)

Six accent colors on the same dark background, picked with the dots at the top of the window:

![The mixer in orange, purple, blue, teal, pink and red](docs/themes.png)

<details><summary>The whole window in purple</summary>

![The Arctis Slim window with the purple theme](docs/window-purple.png)

</details>

## Compared with SteelSeries GG

Only what matters for this headset. GG also supports other devices and has features that are left out here.

### Load

| | Arctis Slim | SteelSeries GG 126 |
|---|---|---|
| Download | 0.2 MB | 442 MB |
| Space on disk | 0.2 MB | about 1.4 GB |
| Processes | 1, or none when closed | 4 |
| Memory, window minimized (private / working set) | 33 / 61 MB | 209 / 355 MB |
| Memory, notification area only (private / working set) | 23 / 35 MB | not measured |
| CPU time, window minimized | 16 ms in 20 s | 31 ms in 25 s |
| CPU time, notification area only, watching for games | 0 ms in 24 s | not measured |

Measured once each on one Windows 11 PC, with nothing playing; your numbers will differ. For GG, all of its processes are added up,
so shared memory counts more than once in its working set. Both use next to no CPU when idle: the real difference is memory, disk
space and what has to keep running. Frame rates in games were not measured.

### Features

| | Arctis Slim | SteelSeries GG |
|---|---|---|
| Sidetone, mic mute light, live mic preview | yes | yes |
| Auto-off, Bluetooth options | yes | yes |
| Station screen: brightness, idle time, idle mode | yes | yes |
| DTS Headphone:X with surround, stereo, bass and dialogue settings | yes, the driver comes straight from SteelSeries | yes |
| Equalizer | the station's presets | own curves in [Sonar](https://steelseries.com/gg/sonar) |
| Game / chat volume | Windows volumes of both outputs | in Sonar |
| Several named profiles | yes, and it imports the ones from GG | yes |
| A profile switched on by a game | yes | not tested |
| Low battery warning | yes, if you switch it on | not tested |
| Headset firmware | finds and downloads it, GG flashes it | yes |
| Settings from the command line | yes | not known |
| Works without a background process | yes | not tested |

**Keep GG if** you want Sonar or draw your own equalizer curves.

## Install

1. Download `ArctisSlim.exe` from the [latest release](https://github.com/ChrisEh/arctis-slim/releases/latest) and start it.
2. Click **Install** at the top right. That copies the app to `%LOCALAPPDATA%\Programs\Arctis Slim` and adds a desktop and a
   Start menu shortcut. No admin rights needed. You can also skip this and run the file from anywhere.

The app is not code-signed, so Windows SmartScreen may warn on the first start.

**Uninstalling:** open "Installed apps" in the Windows settings and choose Arctis Slim. That removes the app, its shortcuts, its settings and your profiles.
The headset keeps its current settings, and an installed DTS driver stays.

**Updating:** when the window opens, the app asks GitHub for the newest release. If there is one, click **Update**: it downloads the
file, compares it with the SHA-256 checksum GitHub publishes, replaces itself and restarts.

Each kind of update has its own switch in the Updates card. All of them are off at first:

- **App:** a new version is installed without asking and used from the next start. Switched off, the app only tells you about it.
- **Firmware:** the app looks for a newer GG package (the only source of firmware), downloads it (about 440 MB) and verifies it, but not on
  metered connections.
- **Driver:** the app looks for a headset driver on Windows Update and tells you if there is one.

The checks run when you open the app. With **Start with Windows, run in the background**, the app starts with Windows, stays in the
notification area and checks right away and then once a day, but not while a full-screen game runs. It then also tells you about new firmware if that switch is off.

**Installing GG, flashing firmware and installing drivers always need your click:** Windows asks for permission before GG is installed or removed, GG does the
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

![The profile view with four profiles, one of them switched on by a program](docs/profiles.png)

The button at the top of the window shows the active profile and opens the profile view. There you create, rename, duplicate, compare and
delete profiles, and switch between them. In background mode, the icon in the notification area switches them too.

- **You start with one profile, "Default".** It takes over what the headset is set to.
- **Every change is saved in the active profile by itself.** There is no save button. For a variant, create or duplicate a profile first.
- A profile holds all headset, microphone, base station, Bluetooth and DTS settings. The game and chat volumes are not part of it, so
  that switching never makes anything louder.
- If the headset was changed outside the app, for example at the base station, the profile view shows the difference. You choose whether to
  apply the profile again or keep the new values.

Profiles are stored in `HKCU\Software\ArctisSlim\Profiles`.

**Switch on with a game:** under this heading, **Choose…** lists the programs that are open now; you can also pick any other program file.
When one of them comes to the front, its profile is used. When it ends, the app goes back to the earlier profile, unless you chose another one
meanwhile. This works in background mode or while the window is open. Windows reports which program is in front, so nothing is polled, and
the app only reads the name of the program file: it does not touch the game itself.

**Import from SteelSeries GG:** the profile view also lists the headset configurations GG has saved on this PC. Importing one creates a
new profile and changes nothing on the headset until you use it. The app opens GG's database read-only, with the SQLite library that is
part of Windows, and asks only for the rows of this headset. An equalizer curve you drew yourself is not imported, because no public
command for it is known.

## Status icons and mixer

- The icons show the headset connection, the battery in the headset and the one in the station's charger. The station reports only
  bars (0 to 4) and no charge state, so "charging" means: in the charger and not yet at four bars.
- The mixer sets the Windows volumes of the headset's Game and Chat outputs. The balance keeps the louder one and lowers the other.
  It does not read or move the ChatMix dial setting of the base station; no public command for that is known.
- **Low battery warning** (off at first): with this switch and background mode on, the app reads the battery every five minutes and warns you at
  one bar, and again when it is almost empty. During a
  full-screen game Windows holds the message back, so a sound plays as well. The icon's menu shows the battery and has the same switch.

## DTS and microphone

- **DTS Headphone:X v2** is a Windows driver effect on the "Arctis Pro Wireless Game" output. The app uses the
  control library that DTS installs with the driver (`dtscnt64.dll`), so changing its settings needs no admin rights and no running GG.
- **DTS without GG:** GG does not contain the DTS driver either. It downloads a
  [package from SteelSeries](https://steelseries.com/sshz-dtshpx/installer/2.4.0.0) (26 MB) and runs the setup program in it. **Get DTS** does
  the same without GG: it compares the package with a known SHA-256 checksum, checks who signed the setup program and runs it without a window.
  It then restarts the Windows sound service, because otherwise the driver is there but changes nothing. All sound stops for a few seconds, and
  Windows asks for permission once. The driver files are not part of this repository. On one PC, the driver was installed this way and a sound
  test confirmed the effect; the sound service was still restarted by hand there.
- **When GG is uninstalled:** GG's uninstaller also removes DTS. If you uninstall GG through this app, DTS stays. If it went missing another way,
  **Get DTS** adds it again, and **Repair DTS** appears if the driver is there but does not answer. The app keeps the package in
  `%LOCALAPPDATA%\ArctisSlim\DTS`, so it is only downloaded once.
- **Live preview** plays the microphone to the headset's Chat output and shows its level. Nothing is recorded or stored.
  It stops when the window is minimized or closed.

## Updates

- **Firmware:** SteelSeries ships headset firmware only inside the GG package. One click on **Install** does the rest: the app downloads GG, checks
  its checksum and publisher signature, installs it without a window and compares the firmware versions. The card shows the progress. GG's silent
  installer reports none, so that part is estimated from the size of its folder. Windows still asks for permission.
- **Flashing** is the one step where GG has to be opened, and only if the firmware is really older: the flashing protocol is not
  public, and a wrong guess could brick the headset.
- **Cleaning up:** downloaded files are deleted after the installation, after a failed download, and when the app starts or closes.
  With automatic firmware downloads or background mode, a verified package that still waits for your click is kept.
- **Removing GG automatically:** if there was no GG on the PC and the app installed it for the firmware, the app removes it again, also without a window,
  once the firmware is current. **A GG that was already there is never removed without you asking for it**, and neither is one you install yourself later.
- **Uninstalling GG yourself:** if GG is installed, the Updates card has an **Uninstall** button. After a confirmation the app runs GG's own
  uninstaller without a window, once its signature is checked. That removes GG for all your SteelSeries devices.
- **Tested so far:** the whole sequence with a stand-in for GG, and removing GG 126 without a window on one PC. Installing the real GG without a
  window has not been tried yet.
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
