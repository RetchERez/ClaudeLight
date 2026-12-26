A safety and privacy release, with a fix for pets that said "done" too early.

Still on Claude Light? Download ClaudeAlert.exe and run it: it replaces Claude Light and keeps your settings and pets.

![Claude Alert pets](https://raw.githubusercontent.com/RetchERez/ClaudeAlert/v2.7.0/assets/taskbar.png)

## What's new in 2.7.0

**Safer**

- GitHub now builds the files below from the public source, with a signed record of where each one came from; [how to check your download](https://github.com/RetchERez/ClaudeAlert/blob/main/SECURITY.md#check-your-download)
- Every build is checked for networking code and fails if there is any, so it stays offline
- Broken, oversized or tampered settings, logs and deck files are ignored or replaced with safe defaults
- A session name with line breaks in it can no longer add lines to the settings file

**More private**

- New option, off by default: **Keep session names out of the log**
- New button: **Clear saved data**
- A new [Security page](https://github.com/RetchERez/ClaudeAlert/blob/main/SECURITY.md) says what Claude Alert can and can't do, and what it can't protect you from

**Fixed**

- A pet could turn green, and say its session was done, in the middle of a single step that ran longer than 90 seconds, such as a long build or test
- Claude Alert could mix up the versions of the Claude app and Claude Code, and take that for a Claude update
- Renaming a session could show a second pet for a moment

If you use the Ulanzi deck plugin, download it again too (now 1.1.0) and replace the old folder.

## Privacy

Claude Alert collects no data: no telemetry, analytics, crash reports or accounts, and it makes no network connections at all. Everything it reads stays on your PC and is used only to color the pets. See [Privacy](https://github.com/RetchERez/ClaudeAlert#privacy) in the README.

## Install or update

1. Download **ClaudeAlert.exe** below
2. Double-click it; if Windows says "Windows protected your PC", click **More info**, then **Run anyway** (the app isn't code-signed)
3. Click **Yes**

Updating keeps your pets and settings. New here? See the [README](https://github.com/RetchERez/ClaudeAlert#readme) for what each color means.

Requires Windows 10 or 11 and the Claude desktop app; tested on Windows 10 22H2 with Claude desktop 6.28899.

**Not an official app.** Claude Alert is an independent project; it is not made, endorsed or supported by Anthropic. "Claude" is a trademark of Anthropic, PBC, used only to say which app this works with. Please report problems on this repo, not to Anthropic.
