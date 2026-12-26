# Security

No program can promise to be unhackable. This page says what Claude Alert can do, what it can't, and how to check that your copy is the real one.

## Check your download

Only download Claude Alert from [this repository's releases](https://github.com/RetchERez/ClaudeAlert/releases). From version 2.7.0 on, GitHub builds the files from the source code you see here, and signs a record of it. With the [GitHub CLI](https://cli.github.com):

```powershell
gh attestation verify ClaudeAlert.exe --repo RetchERez/ClaudeAlert
```

It says which commit and which workflow the file was built from, and fails if even one byte was changed.

Without the CLI, compare the file's hash with `SHA256.txt` on the release page:

```powershell
Get-FileHash ClaudeAlert.exe
```

The hash shows the file arrived whole. The signed record is the stronger check, because it also shows where the file came from.

ClaudeAlert.exe has no code-signing certificate, so Windows warns about an unknown publisher. That's expected.

## What it can do

- Read the names of buttons, links and sessions in Claude's window, through Windows' accessibility features
- Read Claude Code's session logs in `%USERPROFILE%\.claude\projects`
- Open a session in Claude when you click its pet, its pop-up or its deck key
- Write its own files in `%LOCALAPPDATA%\ClaudeAlert`, a scan report on your Desktop when you ask for one, and its startup, Start menu and uninstall entries for your Windows user
- Start itself, Notepad, and (to finish uninstalling, or when you turn on "Always show all icons") Windows' own command prompt and Explorer

## What it can't do

- Go online. It has no networking code; every build is checked for it, and the build fails if any turns up. The optional deck plugins connect only to the deck's own app on the same PC
- Change anything for other users or for Windows itself; it never asks for administrator rights
- Record your keys, read your clipboard, or type for you; it has no code for it

## What its files hold

Session names, in the pet list and the log, plus the deck's file if you use the plugin and the names of sessions you mute or keep. What was said in a session is never saved. In **Settings... > Privacy** you can keep names out of the log and clear what's saved.

Settings are plain text and hold no passwords. No setting can start a program. Someone who changes them can make the pets wrong or silent, nothing more.

## What it can't protect you from

- **Someone already in your Windows account.** They can change this app's files, as they can any of yours. Encrypting the settings wouldn't help, because the key would have to be on the same PC
- **A copy from somewhere else.** Check it as described above
- **A Claude update** that changes how sessions are listed; colors can be wrong until Claude Alert is updated. Don't rely on a pet's color for anything where a mistake would do harm

## How it's tested

Every build replays recorded session logs, then feeds the app damaged and hostile settings, logs, names and deck files. Run `build.ps1` to do the same yourself.

## Report a problem

For a security problem, use [private reporting](https://github.com/RetchERez/ClaudeAlert/security/advisories/new); only you and the developer can see it. For anything else, please [open an issue](https://github.com/RetchERez/ClaudeAlert/issues).

Fixes go into the newest version; older ones aren't updated.
