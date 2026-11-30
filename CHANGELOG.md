# Changelog

## 1.2 (2026-11-29)

- Fixed: pets could freeze for hours (out of sync) after Claude restarted or switched how its window exposes itself to accessibility tools; Claude Light now reads the window in both modes and never stops trying
- Fixed: pets turning green while a session was clearly still working; a session often pauses for a few seconds between steps while its helpers keep going, so pets now wait 20 seconds of quiet before turning green (yellow and red are still instant)
- Half-finished reads of Claude's window (taken while it redraws) are ignored instead of turning pets green or removing them
- The right-click menu says when Claude's session list can't be seen and how old the colors are
- Much lower CPU use: about 1% of one core instead of 10-20%; it remembers Claude's session rows and only asks them for their status
- Clicking a pet opens its session right away (it could take up to 20 seconds) and works in every window mode
- New, on by default (turn either off in the menu): Pulse while working (yellow pets fade bright to dark and back) and Blink when done (after a session finishes, its green pet turns white for a moment every few seconds until you click it, switch to that session, or it runs again; this works even if you were watching the session when it finished)
- Menu fixes: ticks drawn properly at 125% / 150% display scaling, and the Sounds submenu shows "Sounds: on / off" instead of a confusing tick

## 1.1 (2026-11-28)

- New sounds: a soft two-note chime for "done" and a brighter double chime for "needs you", instead of the stock Windows dings
- Pop-ups no longer play Windows' notification sound, so there's never a double sound
- Sounds menu with previews of both chimes and an on/off switch (on by default)
- Clearer install: it says whether it's installing, updating (from which version) or reinstalling, shows a small progress window, and confirms with a pop-up once it's running
- Install never hangs when security software is slow to approve a new program; anything that didn't finish in time is reported instead
- Opening Claude Light again while it's running (for example from the Start menu) now shows where it is instead of doing nothing
- Clearer uninstall: it says exactly what's removed, says so when Claude Light isn't installed, and removes the program folder reliably
- Fixed: after a clean update, a new copy could sometimes close itself right after starting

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
