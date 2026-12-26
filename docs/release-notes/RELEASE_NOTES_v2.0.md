Claude Light is now **Claude Alert**, with a sessions list, per-session mute, a settings window, high contrast colors and quiet hours.

Already using Claude Light? Download ClaudeAlert.exe and run it: it replaces Claude Light and keeps your settings and pets.

![Claude Alert pets](https://raw.githubusercontent.com/RetchERez/ClaudeAlert/v2.0/assets/taskbar.png)

## What's new in 2.0

- New name: Claude Light is now Claude Alert; installing it replaces Claude Light (program, startup entry, Start menu shortcut, Settings > Apps entry) and keeps your settings and pets
- Sessions list in the right-click menu: every session in its color with what it's doing and for how long; click one to open it; closed pets can be shown again from here
- Mute this session (no pop-ups or sounds for it) and Keep this pet (not removed with the finished ones), in each pet's own menu; both follow renames
- Settings window: all the switches moved out of the right-click menu into one window, grouped as General, Alerts, Look and Reading Claude
- High contrast colors: needs you in magenta and done in blue, for people who find red and green hard to tell apart
- Quiet hours: no sounds between two times you pick
- Tells you once if Claude was updated and its session list can't be read since, and offers the troubleshooting scan
- Settings and the pet list are written to a new file first and then swapped in, so a crash can't leave them half written
- The log no longer rereads itself to trim: at about 200 KB it moves to log.old.txt and starts fresh
- Fixed: when a Claude session ran the installer, the Start menu shortcut ended up in Claude's private copy of the Start menu
- Every build now replays a set of test session logs and checks the colors, so earlier fixes can't come undone

## Privacy

Claude Alert collects no data: no telemetry, analytics, crash reports or accounts, and it makes no network connections at all. Everything it reads stays on your PC and is used only to color the pets. See [Privacy](https://github.com/RetchERez/ClaudeAlert#privacy) in the README.

## Install or update

1. Download **ClaudeAlert.exe** below
2. Double-click it; if Windows says "Windows protected your PC", click **More info**, then **Run anyway** (the app isn't code-signed)
3. Click **Yes**

Updating keeps your pets and settings. New here? See the [README](https://github.com/RetchERez/ClaudeAlert#readme) for what each color means.

Requires Windows 10 or 11 and the Claude desktop app; tested on Windows 10 22H2 with Claude desktop 6.28899.

**Not an official app.** Claude Alert is an independent project; it is not made, endorsed or supported by Anthropic. "Claude" is a trademark of Anthropic, PBC, used only to say which app this works with. Please report problems on this repo, not to Anthropic.
