# Changelog

## 1.1 (2026-11-28)

- Sounds are off by default; updating from 1.0 turns them off once, and you can turn them back on under Sounds in the menu
- New sounds: a soft two-note chime for "done" and a brighter double chime for "needs you", instead of the stock Windows dings
- Pop-ups no longer play Windows' notification sound, so there's never a double sound
- Sounds menu with previews of both chimes

## 1.0 (2026-11-28)

First release.

- One tray pet per Claude desktop session: yellow while it works, red when it needs you, green when it's done
- While the Claude app is closed, a single black pet stands in for all of them
- Pets are drawn pixel-sharp at the tray's real size, at any display scaling
- Hover a pet for the session's name and state; click it to open that session in Claude
- Pop-ups and sounds when a session finishes or needs you, naming the session
- Pets stay until their session leaves Claude's sidebar, and come back after a restart
- One-file install for your Windows user (no admin), with a Start menu entry, start with Windows, and Uninstall in Settings > Apps
- Windows 10: a menu option to keep every pet on the taskbar instead of behind the ^ arrow
- Button names and status words live in a settings file, so a Claude update that renames them can be fixed without a new build
- Troubleshooting menu: scan Claude's buttons, open the settings file, open a log of each pet's changes and clicks
- Clearly marked as unofficial; not made, endorsed or supported by Anthropic
