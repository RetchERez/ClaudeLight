Fixes for duplicate pets, missing and repeated alerts, and memory use.

![Claude Light pets](https://raw.githubusercontent.com/RetchERez/ClaudeLight/v1.8/assets/taskbar.png)

## What's new in 1.8

- Fixed: a session started by another session got two pets (Claude's sidebar adds "Started by Claude from ..." to its name)
- Fixed: right after a session was renamed, a second pet could appear under its old name
- Fixed: when Claude Light was installed or updated by a Claude session, it ran inside the Claude app's container, where Windows gave it a private, outdated copy of its settings and pet list; old pets came back and settings reset until the next restart; it now restarts itself outside the container
- Fixed: the "done" pop-up and chime were skipped for most finished sessions
- Fixed: "needs you" could pop up and chime again for the same question, when the session briefly went back to work while its agents reported in; a session with an open question now stays red while it does that
- Much less memory: reading a very large session log (hundreds of MB) could briefly take over 2 GB; it now reads logs a few MB at a time (about 50 MB in use instead of 380 MB)
- Skips Claude Code's full-conversation copies in the logs, which were slow to read and could bring back an old question

## Privacy

Claude Light collects no data: no telemetry, analytics, crash reports or accounts, and it makes no network connections at all. Everything it reads stays on your PC and is used only to color the pets. See [Privacy](https://github.com/RetchERez/ClaudeLight#privacy) in the README.

## Install or update

1. Download **ClaudeLight.exe** below
2. Double-click it; if Windows says "Windows protected your PC", click **More info**, then **Run anyway** (the app isn't code-signed)
3. Click **Yes**

Updating keeps your pets and settings. New here? See the [README](https://github.com/RetchERez/ClaudeLight#readme) for what each color means.

Requires Windows 10 or 11 and the Claude desktop app; tested on Windows 10 22H2 with Claude desktop 6.28899.

**Not an official app.** Claude Light is an independent project; it is not made, endorsed or supported by Anthropic. "Claude" is a trademark of Anthropic, PBC, used only to say which app this works with. Please report problems on this repo, not to Anthropic.
