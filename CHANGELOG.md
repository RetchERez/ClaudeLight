# Changelog

## 2.8.0 (2026-12-26)

- New: plugins for Elgato Stream Deck, and for the Stream Dock app that Mirabox, Ajazz and Fifine decks use; tested against pretend versions of both, not yet on real decks
- The Stream Deck plugin also works in OpenDeck (tested in OpenDeck 2.14.4 with a simulated deck)
- All deck plugins now share one program, so a fix for one is a fix for all; the Ulanzi plugin (1.2.0) works as before
- With two decks connected to the Stream Deck or Stream Dock app, each one shows all your sessions

## 2.7.0 (2026-12-26)

Safety:

- Releases are now built by GitHub from the public source, with a signed record of where each file came from; see SECURITY.md for how to check a download
- Every build is checked for networking code and fails if there is any
- Settings, session logs, the pet list and the deck's files are checked before use; broken, oversized or made-up ones are ignored or replaced with safe defaults
- A session name with line breaks or odd characters in it can no longer add lines to the settings file or the log
- The deck plugin (1.1.0) refuses to connect to anything but this PC, and ignores malformed data
- Windows' own programs and DLLs are only loaded from the Windows folder

Privacy:

- New option, off by default: Keep session names out of the log; turning it on also clears the log
- New button: Clear saved data (the log, the list of pets, and which sessions are muted or kept)
- New Security page: what Claude Alert can and can't do, and what it can't protect you from

Fixes:

- Fixed: a pet could turn green, and say its session was done, in the middle of a single step that ran longer than 90 seconds, such as a long build or test
- Fixed: Claude Alert could mix up the versions of the Claude app and Claude Code, and take that for a Claude update
- Fixed: renaming a session could show a second pet for a moment

## 2.4.1 (2026-12-26)

- Fixed: a session running in the cloud, for example one started from your phone, stayed green while it was working; Claude adds "Cloud" after its status, which Claude Alert didn't expect

## 2.4.0 (2026-12-24)

- New option, off by default: Say alerts out loud; a Windows voice says which session is done or needs you, after the chime or instead of it; pick any voice installed in Windows
- New volume sliders, one for the sounds and one for the voice; each plays a sample when you let go
- Quiet hours and Mute this session silence the voice too
- The settings window scrolls when it doesn't fit on a small screen

## 2.3.0 (2026-12-24)

- New: your sessions on a Ulanzi stream deck, with an optional plugin; each key shows a session's pet with its name, in the same colors, pulsing and blinking like the taskbar; press a key to open that session
- Nothing changes if you don't use it: without the plugin, Claude Alert doesn't write any of the deck's files

## 2.2.0 (2026-12-21)

- Fixed: a pet could turn green while its session was still running a background task; 2.1.0 mistook many current sessions for earlier ones (their logs name themselves among the sessions they continue) and stopped reading their logs; a log now only counts as an earlier session when another, newer log continues it
- Fixed: a pet could turn green while its session's agents were still working, when an agent was woken again by a message and Claude Code named it by a short ID

## 2.1.0 (2026-12-21)

- Fixed: a pet could stay yellow with "1 running" after its session was done, when an agent had been stopped and then sent a message; an agent now only counts as running while its own log is still being written (within the last 15 minutes)
- Fixed: pets could show up for earlier sessions; when a session is compacted or rewound, Claude Code goes on in a new log and the old one is now ignored, so only current sessions (running, waiting for you, or done) get pets

## 2.0 (2026-12-21)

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

## 1.9 (2026-12-21)

- Start with Windows moved up into the list of switches, so it's easy to find
- Close this pet moved to the bottom of the menu, by Open Claude, far from Exit
- Exit asks before closing, so an accidental click doesn't leave the pets frozen

## 1.8 (2026-12-16)

- Fixed: a session started by another session got two pets (Claude's sidebar adds "Started by Claude from ..." to its name)
- Fixed: right after a session was renamed, a second pet could appear under its old name
- Fixed: when Claude Alert was installed or updated by a Claude session, it ran inside the Claude app's container, where Windows gave it a private, outdated copy of its settings and pet list; old pets came back and settings reset until the next restart; it now restarts itself outside the container
- Fixed: the "done" pop-up and chime were skipped for most finished sessions
- Fixed: "needs you" could pop up and chime again for the same question, when the session briefly went back to work while its agents reported in; a session with an open question now stays red while it does that
- Much less memory: reading a very large session log (hundreds of MB) could briefly take over 2 GB; it now reads logs a few MB at a time (about 50 MB in use instead of 380 MB)
- Skips Claude Code's full-conversation copies in the logs, which were slow to read and could bring back an old question

## 1.7 (2026-11-30)

- A session that ends a reply with a question for you (the box with answer buttons) turns red until you reply; before, it turned green, or stayed yellow while its agents or jobs ran; red pulses while work is still running
- Fixed: agents and jobs reporting back after a question no longer count as your answer

## 1.6 (2026-11-30)

- New option, off by default: Sort pets by color, so they always line up red, yellow, green from left to right and finished sessions move to the right; the pets keep their spots on the taskbar and swap sessions, so nothing jumps around
- Fixed: renaming a session could leave a second pet for it
- Fixed: a session watching something with a Monitor (for example a log) turned green while the watch was still running; it now stays yellow until the watch ends or runs out
- Fixed: a session turned green while an agent was waiting on its own background work, or after an agent was woken up again by a message

## 1.5 (2026-11-30)

- A question that Claude can't continue without stays red until you answer it, even after you've looked at the session (before, it turned green once Claude stopped showing it as unread)
- Renamed sessions keep their pet, under the new name and in the same spot
- The hover text says for how long: "working for 4 min", "done 12 min ago"
- Pets keep their place on the taskbar: a session that comes back reuses the spot it had
- Close this pet: right-click a pet to hide just that one until its session changes state
- New option, off by default: repeat the "done" chime every 10 seconds until you look at the finished session (Sounds menu)

## 1.4 (2026-11-30)

- A session isn't done while agents or background jobs it started are still running; its pet keeps pulsing yellow until they all report back (pulsing red if it's also waiting for you), and green now means absolutely done; the hover text says how many are running
- Pets show up and update right after Windows or Claude starts, even before Claude's window has been opened; before, Claude Alert could sit idle until something (like the Troubleshooting scan) woke Claude's window
- Exit and Uninstall moved to the top of the menu, away from the cursor, so they can't be clicked by accident; the bottom item is now Open Claude

## 1.3 (2026-11-29)

- Pets now change on time while Claude is minimized: Claude stops updating its window for accessibility tools when minimized, so Claude Alert also reads Claude Code's session log files, which record the moment a reply starts or ends
- A finished session turns green within a couple of seconds, about when Claude's own pop-up notification appears
- A session that starts working while Claude is minimized (for example, woken by a helper session) turns yellow, and one waiting on a question turns red
- New menu switch, on by default: Update while Claude is minimized (reads the session logs; only each entry's type and time and the session's name, never what was said)
- Blink when done stops as soon as you look at that session in Claude

## 1.2 (2026-11-29)

- Fixed: pets could freeze for hours (out of sync) after Claude restarted or switched how its window exposes itself to accessibility tools; Claude Alert now reads the window in both modes and never stops trying
- Pets turn green as soon as a session is done; a new GreenAfterSeconds setting can make them wait a few quiet seconds first, for anyone who'd rather not see the brief greens between a session's steps
- Half-finished reads of Claude's window (taken while it redraws) are ignored instead of turning pets green or removing them
- The right-click menu says when Claude's session list can't be seen and how old the colors are
- Much lower CPU use: about 1% of one core instead of 10-20%; it remembers Claude's session rows and only asks them for their status
- Clicking a pet opens its session right away (it could take up to 20 seconds) and works in every window mode
- New, on by default (turn either off in the menu): Pulse while working (yellow pets fade bright to dark and back) and Blink when done (after a session finishes, its green pet turns white for a moment every few seconds until you look at that session in Claude or click the pet, like an unread message)
- Menu fixes: ticks drawn properly at 125% / 150% display scaling, and the Sounds submenu shows "Sounds: on / off" instead of a confusing tick

## 1.1 (2026-11-28)

- New sounds: a soft two-note chime for "done" and a brighter double chime for "needs you", instead of the stock Windows dings
- Pop-ups no longer play Windows' notification sound, so there's never a double sound
- Sounds menu with previews of both chimes and an on/off switch (on by default)
- Clearer install: it says whether it's installing, updating (from which version) or reinstalling, shows a small progress window, and confirms with a pop-up once it's running
- Install never hangs when security software is slow to approve a new program; anything that didn't finish in time is reported instead
- Opening Claude Alert again while it's running (for example from the Start menu) now shows where it is instead of doing nothing
- Clearer uninstall: it says exactly what's removed, says so when Claude Alert isn't installed, and removes the program folder reliably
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
