Pets can sort themselves by color, sessions with Monitors or busy agents stay yellow, and renamed sessions no longer get a second pet.

![Claude Light pets](https://raw.githubusercontent.com/RetchERez/ClaudeLight/v1.6/assets/taskbar.png)

## What's new in 1.6

- New option, off by default: **Sort pets by color** (right-click a pet); pets always line up red, yellow, green from left to right, so finished sessions move to the right; the pets keep their spots on the taskbar and swap sessions, so nothing jumps around
- Fixed: renaming a session could leave a second pet for it
- Fixed: a session watching something with a Monitor (for example a log) turned green while the watch was still running; it now stays yellow until the watch ends or runs out
- Fixed: a session turned green while an agent was waiting on its own background work, or after an agent was woken up again by a message

## Privacy

Claude Light collects no data: no telemetry, analytics, crash reports or accounts, and it makes no network connections at all. Everything it reads stays on your PC and is used only to color the pets. See [Privacy](https://github.com/RetchERez/ClaudeLight#privacy) in the README.

## Install or update

1. Download **ClaudeLight.exe** below
2. Double-click it; if Windows says "Windows protected your PC", click **More info**, then **Run anyway** (the app isn't code-signed)
3. Click **Yes**

Updating keeps your pets and settings. New here? See the [README](https://github.com/RetchERez/ClaudeLight#readme) for what each color means.

Requires Windows 10 or 11 and the Claude desktop app; tested on Windows 10 22H2 with Claude desktop 6.28899.

**Not an official app.** Claude Light is an independent project; it is not made, endorsed or supported by Anthropic. "Claude" is a trademark of Anthropic, PBC, used only to say which app this works with. Please report problems on this repo, not to Anthropic.
