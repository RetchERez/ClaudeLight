# Claude Alert 2.0 plan (was Claude Light)

Status: built 2026-12-21, except: the pet marks in section 4 were tried and dropped (the owner didn't like them), and section 7 (Windows 11) is still untested; the app was renamed Claude Alert.

Rules that don't change: the four colors and what they mean, pulsing = something still running, green never pulses, one pet per session, no network connections of any kind, unofficial and not affiliated with Anthropic, never driving your desktop to test.

## Goal

Two things: make it easier to live with day to day (one place to see and open every session, less noise from sessions you don't care about), and move the growing list of switches out of the right-click menu.

## 1. Sessions in the menu

- A "Sessions" list at the bottom of the right-click menu, just above Open Claude: one line per session with a small pet in its color, its short name and how long ("working 4 min", "done 12 min ago")
- Click a line to open that session in Claude, same as clicking its pet
- Closed pets are listed too (greyed), with "Show this pet again"
- Sorted the same way as Sort pets by color when that's on; otherwise in taskbar order
- Why: with many sessions the tray gets crowded, and closed pets currently can't be brought back by hand

## 2. Per-session options

In each pet's own menu, under Close this pet:

- **Mute this session:** keeps the pet and its colors, but no pop-ups or chimes for it (for long jobs you don't care about); a muted pet's hover text says "muted"
- **Keep this pet:** never hidden by "Remove finished pets"
- Both remembered across restarts (by session name, following renames)

## 3. Settings window

The menu has about 15 switches now. 2.0 moves them to a small window ("Settings..." in the menu), grouped:

- **Alerts:** pop-ups, sounds, only when Claude isn't the active window, repeat "done" chime, quiet hours (below)
- **Look:** pulse while working, blink when done, sort by color, colors (below), show overall pet
- **Reading Claude:** update while minimized, troubleshooting scan, open log
- **General:** start with Windows, keep all pets on the taskbar (Windows 10), uninstall

The right-click menu keeps: the status line, Sessions, Settings..., Close this pet, Open Claude, and Exit / Uninstall at the top. Settings still save to settings.ini as now, so hand edits keep working.

## 4. Colors for color blindness

- A "Colors" choice: Standard (yellow / red / green) or High contrast (yellow / magenta / blue), plus an option to add a small mark on the pet: "!" on needs you and a dot on done, drawn in the pixel grid so it stays sharp
- The README color table and screenshots show both

## 5. Quiet hours

- No chimes between two times you set (for example 23:00 to 08:00); pets and pop-ups keep working
- Off by default

## 6. Reliability

- **Self-check after a Claude update:** if Claude's version changes and the session list can't be found for a few minutes while Claude is open, the menu says so and offers the troubleshooting scan (today it only says colors are old)
- **Pets.txt and settings written safely:** write to a temp file and swap it in, so a crash or power cut can't leave them half written
- **Log tidy-up:** log.txt trimmed by a fixed size without reading the whole file each time
- **Test harness:** keep a folder of real (trimmed, anonymized) session logs and expected colors, and replay them on every build so fixes like 1.6 to 1.8 can't come undone

## 7. Windows 11

- Test install, tray pets, sorting, Close this pet and the settings window on Windows 11 (needs a Windows 11 PC or VM)
- If the tray behaves differently there, adjust; then remove "hasn't been tested yet" from the README

## Not planned (and why)

- Update checker or anything else online: you ruled out network connections
- Code signing: costs money every year; the "More info, Run anyway" step stays documented
- A ChatGPT version: handed off separately (handoff zip)

## Open decisions for you

1. Which of sections 1 to 7 go in 2.0, and which wait
2. High-contrast colors: yellow / magenta / blue, or another set you prefer
3. Settings window, or keep everything in the right-click menu
4. Windows 11 testing: is there a Windows 11 PC or VM to test on

## Order of work, once decided

1. Reliability items (safe saving, log trim, replay harness) first, so everything after them is checked by the harness
2. Sessions list and per-session options
3. Settings window, then colors and quiet hours inside it
4. Windows 11 pass, README and screenshots, release as 2.0
