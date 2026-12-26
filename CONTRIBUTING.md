# Contributing

Bug reports, ideas and pull requests are welcome.

- **Bugs:** open an issue with the bug report form; leave out anything private, such as session names
- **Security problems:** report them privately, see [SECURITY.md](SECURITY.md#report-a-problem)
- **Code:** run `build.ps1` before you send a pull request, and `node tools/test-deck.js` if you changed the deck plugin; GitHub runs both again

A few rules keep the app what it is:

- It never goes online: no telemetry, no update checks; the build fails if networking code turns up
- It only reads Claude; the one thing it clicks is the session you asked it to open
- It builds with the C# compiler that comes with Windows (C# 5, .NET Framework 4.8), with no packages to download
- Green means a session is absolutely done, so when it can't be sure, a pet stays yellow
- Test logs hold made-up sessions only, never real ones
