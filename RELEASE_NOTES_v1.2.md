Steadier pets: no more freezing, and far fewer green flashes while a session is still busy.

![Claude Light pets](https://raw.githubusercontent.com/RetchERez/ClaudeLight/v1.2/assets/taskbar.png)

## What's fixed in 1.2

- Pets could freeze for hours (out of sync) after Claude restarted or switched how its window exposes itself to accessibility tools; Claude Light now reads the window in both modes and never stops trying
- Far fewer green flashes while a session is clearly still working; sessions often pause for a few seconds between steps while their helpers keep going, so a pet now waits 8 seconds of quiet before turning green (yellow and red are still instant)
- Half-finished reads of Claude's window are ignored instead of turning pets green or removing them
- The right-click menu says when Claude's session list can't be seen and how old the colors are
- Much lower CPU use (about 1% of one core), and clicking a pet opens its session right away
- New, on by default: yellow pets pulse while their session works, and a finished session's green pet blinks white until you look at that session in Claude, like an unread message (turn either off in the right-click menu)
- Menu fixes at 125% / 150% display scaling

## Install or update

1. Download **ClaudeLight.exe** below
2. Double-click it; if Windows says "Windows protected your PC", click **More info**, then **Run anyway** (the app isn't code-signed)
3. Click **Yes**

Updating keeps your pets and settings. New here? See the [README](https://github.com/RetchERez/ClaudeLight#readme) for what each color means.

Requires Windows 10 or 11 and the Claude desktop app; tested on Windows 10 22H2 with Claude desktop 6.28899.

**Not an official app.** Claude Light is an independent project; it is not made, endorsed or supported by Anthropic. "Claude" is a trademark of Anthropic, PBC, used only to say which app this works with. Please report problems on this repo, not to Anthropic.
