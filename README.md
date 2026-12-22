# Claude Light

A little pixel pet by your clock for every Claude session you're working in. Each one changes color so you can see at a glance which sessions are busy, which are done, and which are waiting on you, without switching to the Claude app.

![Claude Light pets, cropped from a real Windows taskbar](assets/taskbar.png)

| Color | Means |
|---|---|
| Yellow | That session is replying, or agents and background jobs it started are still running |
| Red | That session needs you: a question or an approval is waiting; a question that Claude can't continue without stays red until you answer it, even after you've looked; so does a question Claude asks at the end of a reply (the box with answer buttons), until you reply |
| Green | That session is absolutely done: the reply and everything it started have finished |
| Black | The Claude desktop app is closed (a single pet stands in for all of them until Claude opens again) |

**Pulsing means something is still running:** the reply itself, or agents and background jobs the session started. A pulsing red pet is waiting for you while its agents keep going; solid red means nothing is running. Green never pulses: it only appears once everything has finished.

![The four colors up close](assets/pets.png)

- Hover a pet to see which session it is, what it's doing and for how long (for example "working for 4 min" or "done 12 min ago")
- Click a pet to jump straight to that session in Claude
- Get a pop-up and a soft chime when a session finishes or needs you (only while Claude isn't the window you're in, so it doesn't nag)
- Right-click any pet for options

![Hovering a pet shows its session and state](assets/hover.png)

Made for the **Claude desktop app on Windows** (the Code tab's sessions).

> **Not an official app.** Claude Light is an independent project; it is not made, endorsed or supported by Anthropic. See [Disclaimer](#disclaimer).

## Install

1. Download **ClaudeLight.exe** from the [latest release](../../releases/latest)
2. Double-click it; if Windows says "Windows protected your PC" (the app isn't code-signed), click **More info**, then **Run anyway**
3. Click **Yes** to install

That's it. It installs for your Windows user only (no admin rights needed), starts with Windows, and adds a Start menu entry. Your sessions get pets as soon as they start working.

To update, download the new ClaudeLight.exe and run it the same way; your settings and pets are kept.

**Windows 10:** Windows hides new tray icons behind the ^ arrow. Right-click a pet and pick **Keep all pets on the taskbar...** to turn on Windows' "Always show all icons" option.

**Windows 11:** go to Settings > Personalization > Taskbar > Other system tray icons and turn on Claude Light.

## Uninstall

Settings > Apps > **Claude Light** > Uninstall, or right-click a pet > **Uninstall Claude Light...**. This removes the app, its startup entry, its Start menu shortcut and its settings.

## Requirements

- Windows 10 or 11
- .NET Framework 4.8, which is already part of Windows 10 (version 1903 or newer) and Windows 11
- The Claude desktop app

Tested on Windows 10 22H2 with Claude desktop 6.28899. Windows 11 should work the same way but hasn't been tested yet; reports are welcome.

## How it works

The Claude desktop app has no plugin or status API, so Claude Light uses two sources, both on your PC:

1. **Claude's window**, read the same way a screen reader does (Windows accessibility). Every couple of seconds it looks at the session list in Claude's sidebar, where each session shows a status such as "Running", "Awaiting input" or "Unread response"
2. **Claude Code's session logs**: each session writes a log file in `%USERPROFILE%\.claude\projects` as it works, with an entry the moment a reply starts or ends. Claude stops updating its window for accessibility tools while it's minimized, but the logs keep going, so pets still change on time; they turn green within a couple of seconds of a reply finishing, about when Claude's own pop-up notification appears

- Everything stays on your PC; it makes no network connections and sends nothing anywhere
- From Claude's window it only reads the names of buttons and sidebar entries; from the session logs it only reads each entry's type and time and the session's name, never what was said; it stores none of it (the optional Troubleshooting scan also lists on-screen text that mentions words like Stop or Allow, and saves it only to your Desktop)
- You can turn the session logs off (right-click > **Update while Claude is minimized**); pets then follow Claude's window only
- It never clicks anything in Claude, except opening a session when you click its pet

## Privacy

Claude Light does not collect any data about you or how you use it.

- No telemetry, analytics, crash reports, accounts or ads
- No network connections of any kind; it never sends anything anywhere, and the developer receives nothing
- What it reads (session names and statuses, see How it works) is used only to color the pets and is never saved, except as noted below
- It keeps three small files on your PC, in `%LOCALAPPDATA%\ClaudeLight`: your settings, the list of session names that have pets, and a short log of pet color changes and clicks (with session names) for troubleshooting; they never leave your PC, and uninstalling deletes them

## Options

Right-click any pet:

- **Pop-up alerts**, **Only alert when Claude isn't the active window**
- **Sounds**: a soft two-note chime when a session is done and a brighter double chime when one needs you; preview both or turn them off from the menu; you can also have the done chime repeat every 10 seconds until you look at the session (off by default)
- **Pulse while working** (on by default): pets slowly fade bright to dark and back while anything in their session is running (the reply, or agents and background jobs)
- **Blink when done** (on by default): after a session finishes, its green pet turns white for a moment every few seconds until you look at that session in Claude (or click the pet), like an unread message
- **Sort pets by color** (off by default): pets line up red, yellow, green from left to right, so finished sessions move to the right; the pets keep their spots on the taskbar and swap sessions instead of jumping around
- **Update while Claude is minimized** (on by default): also reads Claude Code's session logs, so pets change on time even while Claude is minimized (see How it works)
- **Show overall pet**: an extra pet that sums up all sessions
- **Close this pet** (near the bottom of a pet's own menu): hides just that pet until its session changes state, for example starts working again
- **Remove finished (green) pets**
- **Troubleshooting**: scan Claude's buttons, open the settings file, open the log file (each pet's color changes and clicks)
- **Start with Windows** (on by default), with the other switches
- **Exit Claude Light** asks before closing; Exit and **Uninstall** sit at the top of the menu, away from the cursor, and **Close this pet** sits at the bottom, just above **Open Claude**

Settings are kept in `%LOCALAPPDATA%\ClaudeLight\settings.ini`. Claude Light reloads it as soon as you save it.

## Troubleshooting

**A pet stays green while the session is clearly working, or never turns red.** A Claude update may have renamed something. Right-click a pet > Troubleshooting > **Scan Claude's buttons**, then make Claude reply (and show an approval prompt if you can) during the 15-second scan. It writes `ClaudeLight-scan.txt` to your Desktop; the button names and sidebar statuses in it go into `WorkingButtons`, `NeedsButtons`, `WorkingRows`, `NeedsRows` and `DoneRows` in settings.ini. If you find a change, please open an issue and include the relevant lines from the scan (read it first and leave out anything private, like session names).

**Pets don't update while I'm in Claude's Chat tab.** The per-session pets follow the Code tab's session list; they keep their last color until the list is back in view. The right-click menu tells you when it can't see the list and how old the colors are.

**A pet turns green and then yellow again.** A session can stop for a moment between steps while its helpers keep working, and the pet shows that honestly. If you'd rather it waited, set `GreenAfterSeconds` in settings.ini (for example `8`) and pets turn green only after that many quiet seconds.

## Build from source

No Visual Studio or SDK needed; Windows already includes the C# compiler this uses.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

This writes `dist\ClaudeLight.exe`. It also draws the app icon (`assets\ClaudeLight.ico`) and the color preview (`assets\pets.png`) from the app's own pet drawing. Run `ClaudeLight.exe /portable` to try a build without installing it.

Command-line options: `/install` (install without asking), `/uninstall` (add `/quiet` to skip the prompts), `/quit` (close a running copy), `/portable` (run without installing).

## Disclaimer

Claude Light is an independent, unofficial project. It is not made, endorsed, sponsored or supported by Anthropic, and it isn't affiliated with Anthropic in any way. "Claude" is a trademark of Anthropic, PBC, and is used here only to say which app Claude Light works with.

Claude Light works by reading what the Claude desktop app shows on screen, so a Claude update can change or break it at any time. Please report problems here, not to Anthropic. The software is provided as is, without warranty; see the [license](LICENSE).

## License

[MIT](LICENSE)
