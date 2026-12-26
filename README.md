<p align="center"><img src="assets/icon.png" width="96" alt="Claude Alert icon"></p>
<h1 align="center">Claude Alert</h1>
<p align="center">A little pixel pet by your clock for every Claude session, so you can see which are busy, which are done, and which are waiting on you.</p>
<p align="center">
<a href="https://github.com/RetchERez/ClaudeAlert/releases/latest"><img src="https://img.shields.io/github/v/release/RetchERez/ClaudeAlert?label=download" alt="Latest release"></a>
<a href="https://github.com/RetchERez/ClaudeAlert/actions/workflows/build.yml"><img src="https://github.com/RetchERez/ClaudeAlert/actions/workflows/build.yml/badge.svg?branch=main" alt="Build and test"></a>
<img src="https://img.shields.io/badge/Windows-10%20%7C%2011-blue" alt="Windows 10 and 11">
<a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT license"></a>
</p>
<p align="center"><a href="#features">Features</a> · <a href="#install">Install</a> · <a href="#decks-optional">Decks</a> · <a href="#options">Options</a> · <a href="#privacy">Privacy</a> · <a href="SECURITY.md">Security</a> · <a href="#troubleshooting">Troubleshooting</a> · <a href="CHANGELOG.md">Changelog</a></p>

![Claude Alert pets, cropped from a real Windows taskbar](assets/taskbar.png)

Made for the **Claude desktop app on Windows** (the Code tab's sessions).

> **Not an official app.** Claude Alert is an independent project; it is not made, endorsed or supported by Anthropic. See [Disclaimer](#disclaimer).

## Features

**See every session at a glance**

- One pet per session on the taskbar, in a color that says what it's doing
- Knows about agents and background jobs, so a session only turns green when everything it started has finished
- Follows sessions running in the cloud too, for example ones you started from your phone
- Keeps up while Claude is minimized
- Hover a pet to see its session, what it's doing and for how long (for example "working for 4 min")

**Get told when it matters**

- Pop-ups and soft chimes when a session finishes or needs you, only while you're in another window
- Spoken alerts, like "My Project is done", in any voice installed in Windows (off by default)
- Separate volume sliders for the chimes and the voice
- Quiet hours, and mute for single sessions

**Get there in one click**

- Click a pet or its pop-up to open that session in Claude
- Right-click any pet for a list of all your sessions
- Put your sessions on the keys of an Elgato Stream Deck, a Stream Dock (Mirabox, Ajazz, Fifine) or a Ulanzi deck, with live colors; press one to open it

**Make it yours**

- High contrast colors, for when red and green are hard to tell apart
- Turn pulsing and blinking on or off, sort pets by color, close or keep single pets

**Private and safe**

- Works offline: no networking code, no telemetry, no accounts; every build is checked for it
- No admin rights needed, and a clean uninstall
- Open source, built by GitHub from this code, with a signed record you can [check](SECURITY.md#check-your-download)

## What the colors mean

![The four colors up close](assets/pets.png)

| Color | Means |
|---|---|
| Yellow | Working: the session is replying, or agents and background jobs it started are still running |
| Red | Needs you: a question or an approval is waiting |
| Green | Done: the reply and everything it started have finished |
| Black | The Claude desktop app is closed (one pet stands in for all of them) |

- **Pulsing means something is still running.** A pulsing red pet is waiting for you while its agents keep going; solid red means nothing is running. Green never pulses
- A question stays red until you answer it, even after you've looked; that includes a question at the end of a reply (the box with answer buttons)
- With **High contrast** colors, needs you is magenta and done is blue; working stays yellow

![Hovering a pet shows its session and state](assets/hover.png)

## Install

1. Download **ClaudeAlert.exe** from the [latest release](../../releases/latest)
2. Double-click it; if Windows says "Windows protected your PC" (the app isn't code-signed), click **More info**, then **Run anyway**
3. Click **Yes** to install

That's it. It installs for your Windows user only (no admin rights needed), starts with Windows, and adds a Start menu entry. Your sessions get pets as soon as they start working.

To check that a download is the real one, see [Security](SECURITY.md#check-your-download).

To update, download the new ClaudeAlert.exe and run it the same way; your settings and pets are kept.

**Windows 10:** Windows hides new tray icons behind the ^ arrow. Right-click a pet > **Settings...** > **Keep all pets on the taskbar...** to turn on Windows' "Always show all icons" option.

**Windows 11:** go to Settings > Personalization > Taskbar > Other system tray icons and turn on Claude Alert.

## Decks (optional)

If you have a deck with picture keys, your sessions can live there too, with the same pets and colors as the taskbar.

![Sessions on deck keys](assets/deck.png)

| Deck | Get | Tested |
|---|---|---|
| Elgato Stream Deck (app 7.1 or newer) | `ClaudeAlert.streamDeckPlugin` | Not on a real deck yet |
| Decks used with [OpenDeck](https://github.com/nekename/OpenDeck) | `ClaudeAlert.streamDeckPlugin` | In OpenDeck 2.14.4, with a simulated deck |
| Mirabox, Ajazz, Fifine and others that use the Stream Dock app (3.10.188 or newer) | `ClaudeAlert-StreamDock-plugin.zip` | Not on a real deck yet |
| Ulanzi, with Ulanzi Studio | `ClaudeAlert-Ulanzi-plugin.zip` | On a D200X with Studio 3.5.10 |

The Stream Deck and Stream Dock plugins pass automatic tests against pretend versions of those apps, but nobody has tried them on a real deck yet. If you do, please [say how it went](../../issues).

1. Install Claude Alert 2.8.0 or newer
2. Download the file for your deck from the [latest release](../../releases/latest)
3. Install the plugin:
   - **Stream Deck:** double-click the file and confirm
   - **OpenDeck:** install [Node.js](https://nodejs.org) 20 or newer, rename the file so it ends in `.zip`, unzip it into `%APPDATA%\opendeck\plugins`, and restart OpenDeck
   - **Stream Dock:** unzip it into `%APPDATA%\HotSpot\StreamDock\plugins`, then close the Stream Dock app completely (also from the tray) and open it again
   - **Ulanzi:** unzip it into `%APPDATA%\Ulanzi\UlanziDeck\Plugins`, then close Ulanzi Studio completely (also from the tray) and open it again
4. Drag **Claude session** onto as many keys as you like

How it works on the deck:

- Keys fill up from the top left, in taskbar order; spare keys stay dark
- Press a key to open that session in Claude
- With more sessions than keys, the red and yellow ones go first
- To remove it, uninstall the plugin in your deck's app, or delete its folder and restart the app

The plugins are unofficial and not made or endorsed by Elgato, Mirabox, Ajazz, Fifine, OpenDeck or Ulanzi.

## Uninstall

Settings > Apps > **Claude Alert** > Uninstall, or right-click a pet > **Uninstall Claude Alert...**. This removes the app, its startup entry, its Start menu shortcut and its settings.

## Requirements

- Windows 10 or 11
- .NET Framework 4.8, which is already part of Windows 10 (version 1903 or newer) and Windows 11
- The Claude desktop app

Tested on Windows 10 22H2 with Claude desktop 20.3155. Windows 11 should work the same way but hasn't been tested yet; reports are welcome.

## Options

Right-click any pet for its menu; **Settings...** opens the rest.

<details>
<summary><b>Everything in the right-click menu</b></summary>

- **Sessions**: every session with a pet, in its color, with what it's doing and for how long; click one to open it in Claude; pets you closed are listed too, and clicking one shows it again
- **Close this pet**: hides just that pet until its session changes state, for example starts working again
- **Mute this session**: keeps the pet and its colors, but no pop-ups, sounds or voice for that session
- **Keep this pet**: **Remove finished (green) pets** leaves it alone
- **Remove finished (green) pets**
- **Settings...**: opens the settings window
- **Exit Claude Alert** asks before closing; Exit and **Uninstall** sit at the top of the menu, away from the cursor, and the options for one pet sit at the bottom, just above **Open Claude**

</details>

<details>
<summary><b>Everything in the settings window</b></summary>

Changes are saved right away.

- **General:** Start with Windows (on by default); on Windows 10, Keep all pets on the taskbar
- **Alerts:** pop-ups; sounds (a soft two-note chime when a session is done, a brighter double chime when one needs you); only alert when Claude isn't the active window; repeat the done sound every 10 seconds until you look (off by default); say alerts out loud (off by default), with a choice of the voices installed in Windows; separate volume sliders for the sounds and the voice; quiet hours, with no sounds or voice between two times you pick (off by default); unmute all sessions
- **Look:** colors (Standard or High contrast); pulse while working (on by default); blink when done, until you look at the session (on by default); sort pets by color, red, yellow, green from left to right (off by default; the pets keep their spots on the taskbar and swap sessions instead of jumping around); show the overall pet that sums up all sessions
- **Reading Claude:** update while Claude is minimized (on by default; reads Claude Code's session logs, see How it works)
- **Privacy:** keep session names out of the log (off by default; turning it on also clears the log); clear saved data (the log, the pet list, and which sessions are muted or kept)
- **Help:** troubleshooting scan; open the log; open the settings file; uninstall

</details>

If Claude updates and Claude Alert can't read Claude's session list afterwards, it tells you once and offers the troubleshooting scan.

Settings are kept in `%LOCALAPPDATA%\ClaudeAlert\settings.ini`. Claude Alert reloads it as soon as you save it.

## Privacy

Claude Alert does not collect any data about you or how you use it.

- No telemetry, analytics, crash reports, accounts or ads
- No network connections of any kind; it never sends anything anywhere, and the developer receives nothing
- What it reads (session names and statuses, see How it works) is used only to color the pets and is never saved, except as noted below
- Spoken alerts use the voices built into Windows, on your PC
- It keeps three small files on your PC (plus the previous log, log.old.txt), in `%LOCALAPPDATA%\ClaudeAlert`: your settings, the list of session names that have pets, and a short log of pet color changes and clicks (with session names) for troubleshooting; they never leave your PC, and uninstalling deletes them; you can clear them or keep names out of the log at any time (Settings > **Privacy**)
- With a deck plugin installed, it also keeps `deck.json` there (the session names and key pictures), and the plugin writes `deck-open.txt` for a moment when you press a key; the plugin talks only to the deck's own app on the same PC (127.0.0.1)

What it can and can't do, and what it can't protect you from, is on the [Security](SECURITY.md) page.

## How it works

The Claude desktop app has no plugin or status API, so Claude Alert uses two sources, both on your PC:

1. **Claude's window**, read the same way a screen reader does (Windows accessibility). Every couple of seconds it looks at the session list in Claude's sidebar, where each session shows a status such as "Running", "Awaiting input" or "Unread response"
2. **Claude Code's session logs**: each session writes a log file in `%USERPROFILE%\.claude\projects` as it works, with an entry the moment a reply starts or ends. Claude stops updating its window for accessibility tools while it's minimized, but the logs keep going, so pets still change on time; they turn green within a couple of seconds of a reply finishing, about when Claude's own pop-up notification appears

- Everything stays on your PC; it makes no network connections and sends nothing anywhere
- From Claude's window it only reads the names of buttons and sidebar entries; from the session logs it only reads each entry's type and time and the session's name, never what was said; it stores none of it (the optional Troubleshooting scan also lists on-screen text that mentions words like Stop or Allow, and saves it only to your Desktop)
- You can turn the session logs off (Settings > **Update while Claude is minimized**); pets then follow Claude's window only
- It never clicks anything in Claude, except opening a session when you click its pet or press its deck key

## Troubleshooting

**A pet stays green while the session is clearly working, or never turns red.** A Claude update may have renamed something. Right-click a pet > **Settings...** > **Troubleshooting scan...**, then make Claude reply (and show an approval prompt if you can) during the 15-second scan. It writes `ClaudeAlert-scan.txt` to your Desktop; the button names and sidebar statuses in it go into `WorkingButtons`, `NeedsButtons`, `WorkingRows`, `NeedsRows` and `DoneRows` in settings.ini. If you find a change, please open an issue and include the relevant lines from the scan (read it first and leave out anything private, like session names).

**Pets don't update while I'm in Claude's Chat tab.** The per-session pets follow the Code tab's session list; they keep their last color until the list is back in view. The right-click menu tells you when it can't see the list and how old the colors are.

**A cloud session's pet doesn't change while Claude is minimized.** Sessions running in the cloud (for example started from your phone) keep no log on your PC, so Claude Alert can only follow them through Claude's sidebar; their pets catch up when you open Claude again.

**A pet turns green and then yellow again.** A session can stop for a moment between steps while its helpers keep working, and the pet shows that honestly. If you'd rather it waited, set `GreenAfterSeconds` in settings.ini (for example `8`) and pets turn green only after that many quiet seconds.

## Build from source

No Visual Studio or SDK needed; Windows already includes the C# compiler this uses.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

This writes `dist\ClaudeAlert.exe` and the deck plugins. It also draws the app icon (`assets\ClaudeAlert.ico`) and the color preview (`assets\pets.png`) from the app's own pet drawing. It then runs the tests, including damaged and hostile files, and checks that nothing in the program can go online. Run `ClaudeAlert.exe /portable` to try a build without installing it.

Up to version 1.9 this app was called Claude Light; installing Claude Alert replaces it and keeps its settings and pets.

Command-line options: `/install` (install without asking), `/uninstall` (add `/quiet` to skip the prompts), `/quit` (close a running copy), `/portable` (run without installing).

## Contributing

Bug reports, ideas and pull requests are welcome; see [CONTRIBUTING](CONTRIBUTING.md).

## Disclaimer

Claude Alert is an independent, unofficial project. It is not made, endorsed, sponsored or supported by Anthropic, and it isn't affiliated with Anthropic in any way. "Claude" is a trademark of Anthropic, PBC, and is used here only to say which app Claude Alert works with.

Claude Alert works by reading what the Claude desktop app shows on screen, so a Claude update can change or break it at any time. Please report problems here, not to Anthropic. The software is provided as is, without warranty; see the [license](LICENSE).

## License

[MIT](LICENSE)
