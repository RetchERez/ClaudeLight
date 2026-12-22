Fixes pets that stayed yellow after their session was done, and pets for earlier sessions.

Still on Claude Light? Download ClaudeAlert.exe and run it: it replaces Claude Light and keeps your settings and pets.

![Claude Alert pets](https://raw.githubusercontent.com/RetchERez/ClaudeAlert/v2.1.0/assets/taskbar.png)

## What's new in 2.1.0

- Fixed: a pet could stay yellow with "1 running" after its session was done, when an agent had been stopped and then sent a message; an agent now only counts as running while its own log is still being written (within the last 15 minutes)
- Fixed: pets could show up for earlier sessions; when a session is compacted or rewound, Claude Code goes on in a new log and the old one is now ignored, so only current sessions (running, waiting for you, or done) get pets

## Privacy

Claude Alert collects no data: no telemetry, analytics, crash reports or accounts, and it makes no network connections at all. Everything it reads stays on your PC and is used only to color the pets. See [Privacy](https://github.com/RetchERez/ClaudeAlert#privacy) in the README.

## Install or update

1. Download **ClaudeAlert.exe** below
2. Double-click it; if Windows says "Windows protected your PC", click **More info**, then **Run anyway** (the app isn't code-signed)
3. Click **Yes**

Updating keeps your pets and settings. New here? See the [README](https://github.com/RetchERez/ClaudeAlert#readme) for what each color means.

Requires Windows 10 or 11 and the Claude desktop app; tested on Windows 10 22H2 with Claude desktop 6.28899.

**Not an official app.** Claude Alert is an independent project; it is not made, endorsed or supported by Anthropic. "Claude" is a trademark of Anthropic, PBC, used only to say which app this works with. Please report problems on this repo, not to Anthropic.
