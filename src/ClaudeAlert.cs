// Claude Alert - a tray pet per Claude desktop session (Windows).
//   Yellow = that session is working        (its sidebar row says "Running")
//   Red    = that session needs you         ("Awaiting input", or an Allow / Deny / Skip button)
//   Green  = that session is done / idle    ("Unread response", or no status)
//   Black  = the Claude desktop app is closed
// It reads the Claude window through Windows UI Automation (the accessibility
// API screen readers use). Chromium only builds that tree once an accessibility
// client asks for it, so the app pokes it through MSAA first (see Scanner.Wake).
// Button names and row statuses live in settings.ini so they can be updated
// without rebuilding if the Claude app changes.
//
// Written for the C# 5 compiler that ships with Windows (.NET Framework 4.x); see build.ps1.
// Unofficial: not made by or affiliated with Anthropic.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Accessibility;
using Microsoft.Win32;

[assembly: AssemblyTitle("Claude Alert")]
[assembly: AssemblyProduct("Claude Alert")]
[assembly: AssemblyDescription("Tray status pets for the Claude desktop app. Unofficial; not made or endorsed by Anthropic.")]
[assembly: AssemblyCopyright("MIT License. Claude is a trademark of Anthropic, PBC.")]
[assembly: AssemblyVersion("2.8.0.0")]
[assembly: AssemblyFileVersion("2.8.0.0")]
[assembly: AssemblyInformationalVersion("2.8.0")]
// Windows' own DLLs only ever come from the Windows folder, never from the folder the exe was downloaded to.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace ClaudeAlert
{
    static class Program
    {
        public const string Version = "2.8.0";
        public const string QuitEventName = "Local\\ClaudeAlertQuit";
        public const string HelloEventName = "Local\\ClaudeAlertHello";
        public const string MutexName = "Local\\ClaudeAlertDesktopTray";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetCurrentPackageFullName(ref int length, StringBuilder name);

        static bool InPackage()
        {
            try { int len = 0; return GetCurrentPackageFullName(ref len, null) != 15700; }   // 15700 = no package
            catch { return false; }   // Windows 7: no packages at all
        }

        // Started from inside a packaged app (the Claude app runs Claude Code sessions that way), Windows can
        // quietly redirect what we write under AppData\Local into that app's own folder
        // (AppData\Local\Packages\<app>\LocalCache\Local), even though the process has no package of its own.
        // Settings and pets would then come from a stale private copy. Test it with a small file.
        static bool Redirected()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string dir = Path.Combine(local, "ClaudeAlert");
                string name = "probe-" + Guid.NewGuid().ToString("N") + ".tmp";
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, name), "");
                bool moved = false;
                string packages = Path.Combine(local, "Packages");
                if (Directory.Exists(packages))
                    foreach (string d in Directory.GetDirectories(packages))
                        if (File.Exists(Path.Combine(d, "LocalCache", "Local", "ClaudeAlert", name))) { moved = true; break; }
                File.Delete(Path.Combine(dir, name));
                return moved;
            }
            catch { return false; }
        }

        // Windows Management starts the new process itself, so it doesn't inherit the container.
        static bool RelaunchOutside(string[] args)
        {
            try
            {
                StringBuilder cmd = new StringBuilder("\"" + Application.ExecutablePath + "\"");
                foreach (string a in args) if (System.Text.RegularExpressions.Regex.IsMatch(a, "^[/-][A-Za-z]+$")) cmd.Append(" " + a);
                cmd.Append(" /outside");
                using (System.Management.ManagementClass mc = new System.Management.ManagementClass("Win32_Process"))
                {
                    object rc = mc.InvokeMethod("Create", new object[] { cmd.ToString(), null, null, null });
                    return Convert.ToUInt32(rc) == 0;
                }
            }
            catch { return false; }
        }

        [STAThread]
        static void Main(string[] args)
        {
            // No text, however odd, may keep a search busy for longer than this.
            AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(3));
            string cmd = args.Length > 0 ? args[0].TrimStart('/', '-').ToLowerInvariant() : "";
            bool quiet = Array.Exists(args, delegate (string a) { return a.TrimStart('/', '-').ToLowerInvariant() == "quiet"; });
            // Tell Windows we handle display scaling. Without this, at 125% / 150% Windows asks for a 16 px
            // icon and stretches it, which blurs the pixel pets; with it, we draw at the tray's real size.
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // "ClaudeAlert.exe /quit" asks a running copy to close cleanly (so it removes its tray icons).
            if (cmd == "quit") { Installer.QuitRunning(); return; }
            if (cmd == "uninstall") { Installer.Uninstall(quiet); return; }
            // Run from anywhere else (e.g. Downloads): offer to install. "/portable" skips that.
            if (cmd != "portable" && !Installer.IsInstalledCopy())
            {
                Installer.OfferInstall(quiet || cmd == "install");
                return;
            }

            // Started by the Claude app (a Claude session installing or updating it): Windows runs it inside Claude's
            // app container, where its settings and pet list are a private copy. Start again outside it instead.
            if (!Array.Exists(args, delegate (string a) { return a.TrimStart('/', '-').ToLowerInvariant() == "outside"; }) && (InPackage() || Redirected()) && RelaunchOutside(args)) return;

            // Claude Alert was called Claude Light up to 1.9: take over an old install, with its settings and pets.
            bool renamed = Installer.IsInstalledCopy() && Installer.MoveFromClaudeLight();
            // An install run from inside Claude's app container puts the Start menu shortcut in Claude's private copy
            // of the Start menu; out here, add it where you can see it.
            if (Installer.IsInstalledCopy()) Installer.EnsureShortcut();

            // The installer starts the installed copy with /installed, /updated or /reinstalled so it can say so.
            string welcome = (cmd == "installed" || cmd == "updated" || cmd == "reinstalled") ? cmd : "";
            bool created;
            using (Mutex m = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    // Already running (e.g. opened again from the Start menu): ask that copy to say where it is.
                    EventWaitHandle hello;
                    if (EventWaitHandle.TryOpenExisting(HelloEventName, out hello)) { hello.Set(); hello.Dispose(); }
                    return;
                }
                Application.Run(new AlertContext(renamed ? "renamed" : welcome));
            }
        }
    }

    // Writes a file in one go: to a ".new" file first, then swapped in, so a crash or power cut never leaves
    // settings.ini or pets.txt half written.
    static class SafeFile
    {
        public static void Write(string path, string text)
        {
            string tmp = path + ".new";
            File.WriteAllText(tmp, text, Encoding.UTF8);
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, null); }
            catch { File.Copy(tmp, path, true); File.Delete(tmp); }
        }

        // The file's text, or null if it's bigger than it could ever honestly be.
        public static string ReadSmall(string path, int maxBytes)
        {
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                byte[] buf = new byte[maxBytes + 1];
                int got = 0, n;
                while (got < buf.Length && (n = f.Read(buf, got, buf.Length - got)) > 0) got += n;
                if (got > maxBytes) return null;
                int skip = got >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF ? 3 : 0;
                return Encoding.UTF8.GetString(buf, skip, got - skip);
            }
        }
    }

    // A small text log for troubleshooting: %LOCALAPPDATA%\ClaudeAlert\log.txt (about 200 KB, plus log.old.txt).
    static class Log
    {
        static readonly object gate = new object();
        public static string FilePath { get { return Path.Combine(Settings.Dir, "log.txt"); } }
        public static string OldPath { get { return Path.Combine(Settings.Dir, "log.old.txt"); } }

        // With "Keep session names out of the log" on, a session is "session 1", "session 2"... (until a restart).
        public static volatile bool HideNames = false;
        static readonly Dictionary<string, int> numbers = new Dictionary<string, int>();
        public static string Name(string title)
        {
            if (!HideNames) return "\"" + title + "\"";
            lock (gate)
            {
                int n;
                if (!numbers.TryGetValue(title ?? "", out n)) { if (numbers.Count > 5000) numbers.Clear(); numbers[title ?? ""] = n = numbers.Count + 1; }
                return "session " + n;
            }
        }

        // An error's message can hold a path or a name, so it's left out along with the names.
        public static string Why(Exception ex) { return HideNames ? ex.GetType().Name : ex.GetType().Name + ": " + ex.Message; }

        public static void Clear()
        {
            lock (gate)
            {
                try { File.Delete(FilePath); } catch { }
                try { File.Delete(OldPath); } catch { }
                numbers.Clear();
            }
        }

        public static void Write(string line)
        {
            line = Settings.CleanText(line, 1000);   // always one line
            lock (gate)
            {
                try
                {
                    Directory.CreateDirectory(Settings.Dir);
                    FileInfo fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > 200 * 1024)
                    {
                        // Start a new log; the previous one is kept as log.old.txt (no re-reading of the whole file).
                        try { File.Delete(OldPath); } catch { }
                        File.Move(FilePath, OldPath);
                    }
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }
    }

    // Each Claude Code session writes a log file (%USERPROFILE%\.claude\projects\<folder>\<session>.jsonl) as it goes:
    // a line when a turn starts, for each step, and when the reply ends ("end_turn"). Unlike Claude's window, it
    // keeps updating while Claude is minimized. Only each entry's type, time and the session's name are looked at.
    static class Transcripts
    {
        // State: working | ended | needs. Background = agents and background commands the session started that
        // haven't reported back yet; while there are any, the session isn't really done.
        public class Info { public string State; public DateTime WriteUtc; public int Background; public string Id; public bool Open; }
        class FileState
        {
            public long Len = -1; public DateTime WriteUtc; public string Title, State;
            public bool Asks;   // the turn ended with a question for you
            public bool Open; public DateTime OpenAt;   // HasOpenStep's answer for the log as written at OpenAt
            public long Offset;   // how far the background scan has read
            public Dictionary<string, DateTime> Started = new Dictionary<string, DateTime>();
            public Dictionary<string, DateTime> Finished = new Dictionary<string, DateTime>();   // id -> when it last reported back
            public Dictionary<string, DateTime> Expires = new Dictionary<string, DateTime>();   // monitors stop on their own
            public HashSet<string> DerivedFrom = new HashSet<string>();   // earlier sessions this one continues (compacted, rewound)
            public string Path;
        }
        static readonly Dictionary<string, FileState> files = new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);
        static List<string> recent = new List<string>();
        static DateTime nextListing = DateTime.MinValue;
        static readonly System.Web.Script.Serialization.JavaScriptSerializer json =
            new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        static string Root { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects"); } }

        // Session title -> what its log says now (the newest file wins if two share a title).
        public static Dictionary<string, Info> Read()
        {
            Dictionary<string, Info> result = new Dictionary<string, Info>();
            try
            {
                if (DateTime.Now >= nextListing)
                {
                    nextListing = DateTime.Now.AddSeconds(15);
                    List<string> list = new List<string>();
                    if (Directory.Exists(Root))
                        foreach (string dir in Directory.GetDirectories(Root))
                            foreach (string f in Directory.GetFiles(dir, "*.jsonl"))
                                if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalHours < 12) list.Add(f);
                    recent = list;
                }
                // A session that was compacted or rewound goes on in a new log, which names the old one: the old log
                // is a previous session, never a current one, however it ended. A log can name itself in that list,
                // so only another, newer log counts.
                Dictionary<string, DateTime> continued = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                foreach (string path in recent)
                {
                    FileState prior;
                    if (files.TryGetValue(path, out prior)) NoteContinued(continued, prior);
                }
                foreach (string path in recent)
                {
                    FileInfo fi = new FileInfo(path);
                    if (!fi.Exists) continue;
                    FileState fs;
                    if (!files.TryGetValue(path, out fs)) { fs = new FileState(); fs.Path = path; files[path] = fs; }
                    if (fi.Length != fs.Len || fi.LastWriteTimeUtc != fs.WriteUtc)
                    {
                        if (fi.Length < fs.Len) { fs.Offset = 0; fs.Started.Clear(); fs.Finished.Clear(); }   // rewritten
                        fs.Len = fi.Length; fs.WriteUtc = fi.LastWriteTimeUtc;
                        Parse(path, fs);
                        ScanBackground(path, fs);
                    }
                    NoteContinued(continued, fs);
                    if (fs.Title == null || fs.State == null) continue;
                    if (IsContinued(continued, fs)) continue;
                    Info prev;
                    if (result.TryGetValue(fs.Title, out prev) && prev.WriteUtc >= fs.WriteUtc) continue;
                    Info i = new Info(); i.State = fs.State; i.WriteUtc = fs.WriteUtc; i.Background = Pending(fs);
                    // Still going and asking you something: that needs you (red, pulsing while the work runs).
                    if (i.State == "ended" && fs.Asks && i.Background > 0) i.State = "needs";
                    double age = (DateTime.UtcNow - fs.WriteUtc).TotalSeconds;
                    // Quiet for a while: one long step (a build, a test run) writes nothing until it's finished.
                    // Not longer than 15 minutes, and not if Claude was started again since: that step is gone.
                    if (i.State == "working" && age >= 90 && age < 900 && fs.WriteUtc > Scanner.ClaudeStarted)
                    {
                        if (fs.OpenAt != fs.WriteUtc) { fs.Open = HasOpenStep(ReadTail(path, 1024 * 1024).Split('\n')); fs.OpenAt = fs.WriteUtc; }
                        i.Open = fs.Open;
                    }
                    result[fs.Title] = i;
                    i.Id = System.IO.Path.GetFileNameWithoutExtension(path);
                }
                foreach (string title in new List<string>(result.Keys))
                {
                    FileState rf;
                    foreach (KeyValuePair<string, FileState> kv in files)
                        if (System.IO.Path.GetFileNameWithoutExtension(kv.Key).Equals(result[title].Id, StringComparison.OrdinalIgnoreCase))
                        { rf = kv.Value; if (IsContinued(continued, rf)) result.Remove(title); break; }
                }
            }
            catch (Exception ex) { Log.Write("logs: " + Log.Why(ex)); }
            return result;
        }

        static string IdOf(FileState fs) { return fs.Path == null ? "" : System.IO.Path.GetFileNameWithoutExtension(fs.Path); }

        // id -> when the newest log that continues it was written (a log naming itself doesn't count)
        static void NoteContinued(Dictionary<string, DateTime> continued, FileState fs)
        {
            string own = IdOf(fs);
            foreach (string id in fs.DerivedFrom)
            {
                if (id.Equals(own, StringComparison.OrdinalIgnoreCase)) continue;
                DateTime at;
                if (!continued.TryGetValue(id, out at) || fs.WriteUtc > at) continued[id] = fs.WriteUtc;
            }
        }

        // Continued by another log written after this one: an earlier session.
        static bool IsContinued(Dictionary<string, DateTime> continued, FileState fs)
        {
            DateTime at;
            return continued.TryGetValue(IdOf(fs), out at) && at >= fs.WriteUtc;
        }

        // Reads the end of the file and walks back to the newest line that says whether a turn is running,
        // has ended, or is waiting on a question; the session's name comes from its newest "custom-title" line.
        static void Parse(string path, FileState fs)
        {
            string tail = ReadTail(path, 1024 * 1024);
            string[] lines = tail.Split('\n');
            string state = null, title = null;
            int stateLine = -1;
            for (int i = lines.Length - 1; i >= 0 && (state == null || title == null); i--)
            {
                string line = lines[i];
                if (line.Length < 2 || line[0] != '{' || IsCopy(line)) continue;
                bool maybeTitle = title == null && line.IndexOf("\"custom-title\"", StringComparison.Ordinal) >= 0;
                bool maybeState = state == null && (line.IndexOf("\"type\":\"assistant\"", StringComparison.Ordinal) >= 0
                    || line.IndexOf("\"type\":\"user\"", StringComparison.Ordinal) >= 0
                    || line.IndexOf("stop_hook_summary", StringComparison.Ordinal) >= 0);
                if (!maybeTitle && !maybeState) continue;
                Dictionary<string, object> d;
                try { d = json.DeserializeObject(line) as Dictionary<string, object>; } catch { continue; }
                if (d == null) continue;
                string type = Str(d, "type");
                if (type == "custom-title") { if (title == null) title = Settings.CleanName(Str(d, "customTitle")); continue; }
                object side; if (d.TryGetValue("isSidechain", out side) && side is bool && (bool)side) continue;   // a helper agent's step
                if (state == null) { state = StateOf(type, d); if (state != null) stateLine = i; }
            }
            // A reply that ended with a *blocking* question (Claude can't go on without your answer) still needs you,
            // even after Claude's sidebar stops saying "Awaiting input" because you looked at it.
            // While it replies to its agents and jobs reporting back, a question it asked you is still open.
            int ask = stateLine >= 0 && (state == "ended" || state == "working") ? EndedWithAsk(lines, state == "ended" ? stateLine : lines.Length) : 0;
            if (ask > 0) state = "needs";   // a question waits for your answer: red until you reply
            if (state != null) fs.Asks = ask == 1;
            if (title == null && fs.Title == null) title = FindTitleInWholeFile(path);
            if (title != null && fs.Title != null && title != fs.Title)
                lock (renames) renames[fs.Title] = title;   // renamed: its pet keeps going under the new name
            if (title != null) fs.Title = title;
            if (state != null) fs.State = state;
        }

        static readonly System.Text.RegularExpressions.Regex rxStep = new System.Text.RegularExpressions.Regex("\"type\":\"tool_use\",\"id\":\"([^\"]+)\"");
        static readonly System.Text.RegularExpressions.Regex rxResult = new System.Text.RegularExpressions.Regex("\"tool_use_id\":\"([^\"]+)\"");

        // Since your last message, was a step started that has no result yet?
        static bool HasOpenStep(string[] lines)
        {
            HashSet<string> results = new HashSet<string>();
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i];
                if (line.Length < 2 || line[0] != '{' || IsCopy(line) || line.IndexOf("\"isSidechain\":true", StringComparison.Ordinal) >= 0) continue;
                if (line.IndexOf("\"type\":\"user\"", StringComparison.Ordinal) >= 0)
                {
                    bool any = false;
                    foreach (System.Text.RegularExpressions.Match m in rxResult.Matches(line)) { results.Add(m.Groups[1].Value); any = true; }
                    if (!any && !IsNotice(line)) return false;   // your message: steps before it are over
                }
                else if (line.IndexOf("\"type\":\"assistant\"", StringComparison.Ordinal) >= 0)
                    foreach (System.Text.RegularExpressions.Match m in rxStep.Matches(line))
                        if (!results.Contains(m.Groups[1].Value)) return true;
            }
            return false;
        }

        // Within the turn that just ended (back to your last message), did a wrap-up ask you something?
        // 0 = no question, 1 = a question, 2 = a blocking question ("blocked": true).
        static int EndedWithAsk(string[] lines, int from)
        {
            for (int i = from - 1, seen = 0; i >= 0 && seen < 400; i--, seen++)
            {
                string line = lines[i];
                if (line.Length < 2 || line[0] != '{' || IsCopy(line)) continue;
                bool userPrompt = line.IndexOf("\"type\":\"user\"", StringComparison.Ordinal) >= 0 && line.IndexOf("tool_result", StringComparison.Ordinal) < 0
                    && !IsNotice(line);   // agents and jobs reporting back aren't your answer
                if (userPrompt) return 0;   // reached your message: no question in this turn
                if (line.IndexOf("mcp__ccd_turn__wrap_up", StringComparison.Ordinal) < 0) continue;
                try
                {
                    Dictionary<string, object> d = json.DeserializeObject(line) as Dictionary<string, object>;
                    Dictionary<string, object> msg = d != null && d.ContainsKey("message") ? d["message"] as Dictionary<string, object> : null;
                    object[] content = msg != null && msg.ContainsKey("content") ? msg["content"] as object[] : null;
                    if (content == null) continue;
                    foreach (object c in content)
                    {
                        Dictionary<string, object> part = c as Dictionary<string, object>;
                        if (part == null || Str(part, "name") != "mcp__ccd_turn__wrap_up") continue;
                        Dictionary<string, object> input = part.ContainsKey("input") ? part["input"] as Dictionary<string, object> : null;
                        if (input == null) return 0;
                        object b;
                        if (input.TryGetValue("blocked", out b) && b is bool && (bool)b) return 2;
                        string q = Str(input, "ask");
                        return string.IsNullOrEmpty(q) ? 0 : 1;
                    }
                }
                catch { }
            }
            return 0;
        }

        // "api-request-blob" entries are copies of the whole conversation (megabytes, with every old question
        // in them): never read them as the conversation's state.
        static bool IsCopy(string line)
        {
            return line.StartsWith("{\"type\":\"api-request-blob\"", StringComparison.Ordinal);
        }

        // Messages the app adds on its own (agents and jobs reporting back, messages from other sessions).
        static bool IsNotice(string line)
        {
            return line.IndexOf("\"content\":\"<task-notification>", StringComparison.Ordinal) >= 0
                || line.IndexOf("\"content\":\"<agent-message", StringComparison.Ordinal) >= 0
                || line.IndexOf("\"content\":\"<side-sessions-event", StringComparison.Ordinal) >= 0
                || line.IndexOf("\"content\":\"[SYSTEM NOTIFICATION", StringComparison.Ordinal) >= 0
                || line.IndexOf("\"isMeta\":true", StringComparison.Ordinal) >= 0;
        }

        // Old title -> new title, for sessions renamed since the last time the tray asked.
        static readonly Dictionary<string, string> renames = new Dictionary<string, string>();
        public static Dictionary<string, string> TakeRenames()
        {
            lock (renames) { Dictionary<string, string> r = new Dictionary<string, string>(renames); renames.Clear(); return r; }
        }

        static string StateOf(string type, Dictionary<string, object> d)
        {
            if (type == "system") return Str(d, "subtype") == "stop_hook_summary" ? "ended" : null;
            Dictionary<string, object> msg = d.ContainsKey("message") ? d["message"] as Dictionary<string, object> : null;
            if (msg == null) return null;
            if (type == "assistant")
            {
                string stop = Str(msg, "stop_reason");
                if (stop == "end_turn") return "ended";
                object[] content = msg.ContainsKey("content") ? msg["content"] as object[] : null;
                if (content != null)
                    foreach (object c in content)
                    {
                        Dictionary<string, object> part = c as Dictionary<string, object>;
                        if (part != null && Str(part, "type") == "tool_use" && Str(part, "name") == "AskUserQuestion") return "needs";
                    }
                return "working";
            }
            if (type == "user")
            {
                object content = msg.ContainsKey("content") ? msg["content"] : null;
                string text = content as string;
                if (text == null && content is object[])
                    foreach (object c in (object[])content)
                    {
                        Dictionary<string, object> part = c as Dictionary<string, object>;
                        if (part != null && Str(part, "type") == "text") { text = Str(part, "text"); break; }
                    }
                if (text != null && text.StartsWith("[Request interrupted", StringComparison.Ordinal)) return "ended";
                return "working";
            }
            return null;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) ? v as string : null;
        }

        static string ReadTail(string path, int max)
        {
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long start = Math.Max(0, f.Length - max);
                f.Seek(start, SeekOrigin.Begin);
                byte[] buf = new byte[f.Length - start];
                int got = 0;
                while (got < buf.Length) { int n = f.Read(buf, got, buf.Length - got); if (n <= 0) break; got += n; }
                string s = Encoding.UTF8.GetString(buf, 0, got);
                if (start > 0) { int nl = s.IndexOf('\n'); s = nl >= 0 ? s.Substring(nl + 1) : ""; }   // drop the cut-off first line
                return s;
            }
        }

        static string FindTitleInWholeFile(string path)
        {
            string found = null;
            try
            {
                using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    foreach (string line in NewLines(f, new FileState()))   // a few MB at a time, huge lines skipped
                        if (line.IndexOf("\"custom-title\"", StringComparison.Ordinal) >= 0)
                        {
                            try { Dictionary<string, object> d = json.DeserializeObject(line) as Dictionary<string, object>; if (d != null) found = Settings.CleanName(Str(d, "customTitle")) ?? found; } catch { }
                        }
                }
            }
            catch { }
            return found;
        }

        // Background work: Claude Code writes these exact tool results when an agent or command starts in the
        // background, and a <task-notification> with the same ID when it finishes. Only results that *start* with
        // the launch text count, so the same words quoted inside a conversation can't fake a launch.
        static readonly System.Text.RegularExpressions.Regex rxCommand = new System.Text.RegularExpressions.Regex(
            "\"content\":\"Command (?:running in background with ID: |was moved to the background \\(ID: )([A-Za-z0-9_-]+)");
        static readonly System.Text.RegularExpressions.Regex rxAgent = new System.Text.RegularExpressions.Regex(
            "\"text\":\"Async agent launched successfully\\.(?:[^\"\\\\]|\\\\.)*?agentId: ([A-Za-z0-9_-]+)");
        static readonly System.Text.RegularExpressions.Regex rxMonitor = new System.Text.RegularExpressions.Regex(
            "\"content\":\"Monitor started \\(task ([A-Za-z0-9_-]+)(?:, expires in (\\d+)(s|m|h))?");
        // A notification only means "finished" when it has a <status>: a Monitor sends one without a status for
        // every event it sees, and keeps running.
        static readonly System.Text.RegularExpressions.Regex rxNote = new System.Text.RegularExpressions.Regex(
            "<task-notification>(.*?)(?:</task-notification>|$)");
        static readonly System.Text.RegularExpressions.Regex rxTaskId = new System.Text.RegularExpressions.Regex(
            "<task-id>([A-Za-z0-9_-]+)</task-id>");
        // A message to an agent that already finished wakes it up again.
        static readonly System.Text.RegularExpressions.Regex rxResume = new System.Text.RegularExpressions.Regex(
            "\\\\\"message\\\\\":\\\\\"(?:Resuming agent |Message queued for delivery to )([A-Za-z0-9_-]+)");
        static readonly System.Text.RegularExpressions.Regex rxResumedId = new System.Text.RegularExpressions.Regex(
            "\\\\\"resumedAgentId\\\\\":\\\\\"([A-Za-z0-9_-]+)");
        static readonly System.Text.RegularExpressions.Regex rxStopped = new System.Text.RegularExpressions.Regex(
            "Successfully stopped task: ([A-Za-z0-9_-]+)");
        static readonly System.Text.RegularExpressions.Regex rxSessionId = new System.Text.RegularExpressions.Regex(
            "\"id\":\"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\"");
        static readonly System.Text.RegularExpressions.Regex rxTime = new System.Text.RegularExpressions.Regex(
            "\"timestamp\":\"([^\"]+)\"");

        static readonly byte[] copyPrefix = Encoding.ASCII.GetBytes("{\"type\":\"api-request-blob\"");

        static bool StartsWithCopy(byte[] b, int off, int len)
        {
            if (len < copyPrefix.Length) return false;
            for (int i = 0; i < copyPrefix.Length; i++) if (b[off + i] != copyPrefix[i]) return false;
            return true;
        }

        // The complete lines from where the file was read up to last time, a few MB at a time. Session logs can
        // reach hundreds of MB; reading them whole took that much memory. Copies of the whole conversation
        // ("api-request-blob" lines) and huge lines are skipped without being decoded.
        static IEnumerable<string> NewLines(FileStream f, FileState fs)
        {
            byte[] chunk = new byte[4 << 20];
            MemoryStream carry = new MemoryStream();
            bool skipping = false;
            long pos = fs.Offset;
            int n;
            while ((n = f.Read(chunk, 0, chunk.Length)) > 0)
            {
                int start = 0;
                for (int i = 0; i < n; i++)
                {
                    if (chunk[i] != (byte)'\n') continue;
                    string line = null;
                    if (!skipping)
                    {
                        if (carry.Length == 0)
                        {
                            if (!StartsWithCopy(chunk, start, i - start)) line = Encoding.UTF8.GetString(chunk, start, i - start);
                        }
                        else
                        {
                            carry.Write(chunk, start, i - start);
                            if (!StartsWithCopy(carry.GetBuffer(), 0, (int)carry.Length)) line = Encoding.UTF8.GetString(carry.GetBuffer(), 0, (int)carry.Length);
                        }
                    }
                    carry.SetLength(0); skipping = false;
                    start = i + 1;
                    fs.Offset = pos + start;   // only complete lines count as read
                    if (line != null) yield return line;
                }
                if (!skipping && start < n)
                {
                    carry.Write(chunk, start, n - start);
                    if (StartsWithCopy(carry.GetBuffer(), 0, (int)carry.Length) || carry.Length > (16 << 20)) { skipping = true; carry.SetLength(0); }
                }
                pos += n;
            }
        }

        // Reads only what was added since last time (the whole file the first time).
        static void ScanBackground(string path, FileState fs)
        {
            try
            {
                using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Offset > f.Length) fs.Offset = 0;
                    f.Seek(fs.Offset, SeekOrigin.Begin);
                    foreach (string line in NewLines(f, fs))
                    {
                        if (line.IndexOf("\"type\":\"derived-from\"", StringComparison.Ordinal) >= 0)
                            foreach (System.Text.RegularExpressions.Match m in rxSessionId.Matches(line)) fs.DerivedFrom.Add(m.Groups[1].Value);
                        bool launch = line.IndexOf("in background with ID: ", StringComparison.Ordinal) >= 0
                            || line.IndexOf("moved to the background (ID: ", StringComparison.Ordinal) >= 0
                            || line.IndexOf("Async agent launched successfully", StringComparison.Ordinal) >= 0
                            || line.IndexOf("Monitor started (task ", StringComparison.Ordinal) >= 0
                            || line.IndexOf("Resuming agent ", StringComparison.Ordinal) >= 0
                            || line.IndexOf("Message queued for delivery to ", StringComparison.Ordinal) >= 0
                            || line.IndexOf("resumedAgentId", StringComparison.Ordinal) >= 0;
                        bool done = line.IndexOf("<task-id>", StringComparison.Ordinal) >= 0 || line.IndexOf("stopped task: ", StringComparison.Ordinal) >= 0;
                        if (!launch && !done) continue;
                        // Only dated entries count: some entries (like "api-request-blob") are undated copies of the
                        // whole conversation, and every old launch in them would look new.
                        System.Text.RegularExpressions.Match t = rxTime.Match(line);
                        DateTime when;
                        if (!t.Success || !DateTime.TryParse(t.Groups[1].Value, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out when)) continue;
                        if (launch)
                        {
                            foreach (System.Text.RegularExpressions.Match m in rxCommand.Matches(line)) fs.Started[m.Groups[1].Value] = when;
                            foreach (System.Text.RegularExpressions.Match m in rxAgent.Matches(line)) fs.Started[m.Groups[1].Value] = when;
                            // Waking an agent names it by its full ID, or only by the first few characters ("Resuming agent
                            // a84d0da") with the full one in "resumedAgentId".
                            foreach (System.Text.RegularExpressions.Match m in rxResumedId.Matches(line)) fs.Started[m.Groups[1].Value] = when;
                            foreach (System.Text.RegularExpressions.Match m in rxResume.Matches(line))
                            {
                                string id = m.Groups[1].Value;
                                if (!fs.Started.ContainsKey(id))
                                    foreach (string k in new List<string>(fs.Started.Keys))
                                        if (id.Length >= 6 && k.StartsWith(id, StringComparison.Ordinal)) { id = k; break; }
                                if (fs.Started.ContainsKey(id)) fs.Started[id] = when;   // only agents it started
                            }
                            foreach (System.Text.RegularExpressions.Match m in rxMonitor.Matches(line))
                            {
                                fs.Started[m.Groups[1].Value] = when;
                                if (m.Groups[2].Success)
                                {
                                    double n = Math.Min(1e6, double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
                                    string u = m.Groups[3].Value;
                                    fs.Expires[m.Groups[1].Value] = when.AddSeconds(u == "h" ? n * 3600 : u == "m" ? n * 60 : n);
                                }
                            }
                        }
                        if (done)
                        {
                            foreach (System.Text.RegularExpressions.Match note in rxNote.Matches(line))
                                // An agent that stopped while its own background work runs isn't finished either.
                                if (note.Groups[1].Value.IndexOf("<status>", StringComparison.Ordinal) >= 0
                                    && note.Groups[1].Value.IndexOf("waiting on its own background work", StringComparison.Ordinal) < 0)
                                    foreach (System.Text.RegularExpressions.Match m in rxTaskId.Matches(note.Groups[1].Value))
                                        fs.Finished[m.Groups[1].Value] = when;
                            foreach (System.Text.RegularExpressions.Match m in rxStopped.Matches(line)) fs.Finished[m.Groups[1].Value] = when;
                        }
                    }
                }
            }
            catch { }
        }

        // Started but not finished, ignoring anything started over 6 hours ago (lost when a session was closed).
        // Each agent writes its own log (<session>\subagents\agent-<id>.jsonl) while it works. One that hasn't
        // written for 15 minutes isn't running, whatever the session's log last said (a stopped agent that was
        // sent a message afterwards never reports back). Background commands and watches have no such log.
        static bool AgentIdle(FileState fs, string id)
        {
            if (fs.Path == null) return false;
            try
            {
                string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(fs.Path), System.IO.Path.GetFileNameWithoutExtension(fs.Path), "subagents");
                FileInfo a = new FileInfo(System.IO.Path.Combine(dir, "agent-" + id + ".jsonl"));
                return a.Exists && (DateTime.UtcNow - a.LastWriteTimeUtc).TotalMinutes > 15;
            }
            catch { return false; }
        }

        static int Pending(FileState fs)
        {
            int n = 0;
            foreach (KeyValuePair<string, DateTime> kv in fs.Started)
            {
                DateTime until;
                if (fs.Expires.TryGetValue(kv.Key, out until) && DateTime.UtcNow > until) continue;   // the watch ran out
                DateTime done;
                bool finished = fs.Finished.TryGetValue(kv.Key, out done) && done >= kv.Value;   // reported back after its last start
                if (!finished && (DateTime.UtcNow - kv.Value).TotalHours < 6 && !AgentIdle(fs, kv.Key)) n++;
            }
            return n;
        }

        // Applies the logs to the sessions read from Claude's sidebar (title -> state). With no sidebar to go on
        // (Claude closed to the tray, minimized before its list was ever read, or on its Chat tab), rowNames is
        // null and the logs alone decide, for sessions in "known" (the ones that already have pets) or running.
        public static void Merge(Dictionary<string, SessionInfo> sessions, List<string> rowNames, ICollection<string> known)
        {
            Dictionary<string, Info> logs = Read();
            foreach (KeyValuePair<string, Info> kv in logs)
            {
                string title = kv.Key; Info info = kv.Value;
                string row = null;
                if (rowNames != null)
                {
                    foreach (string n in rowNames) if (n == title || n.StartsWith(title + " ", StringComparison.Ordinal)) { row = n; break; }
                    if (row == null) continue;   // not in Claude's session list
                }
                else row = title;
                SessionInfo si;
                sessions.TryGetValue(title, out si);
                // Color = where the conversation stands; Background (agents / jobs still running) makes it pulse.
                if (si != null && si.State == "needs") { si.Background = info.Background; continue; }   // Claude's red wins
                bool runningTurn = info.State == "working" && (info.Open || (DateTime.UtcNow - info.WriteUtc).TotalSeconds < 90);
                string want;
                if (info.State == "needs") want = "needs";
                else if (runningTurn || info.Background > 0) want = "working";   // replying, or its agents / jobs still run
                else if (info.State == "ended") want = "idle";   // absolutely done: green now
                else continue;   // an old "working" with no fresh writes: let Claude's sidebar decide
                if (want == "idle")
                {
                    if (si != null) { if (si.State == "working") si.State = "idle"; si.Background = info.Background; continue; }
                    // Not among the sidebar's busy sessions: only needs an entry if jobs still run, or (logs only)
                    // to refresh a pet that already exists.
                    if (info.Background == 0 && (rowNames != null || known == null || !known.Contains(title))) continue;
                }
                if (si == null) { si = new SessionInfo(); si.Title = title; si.Row = row; sessions[title] = si; }
                si.State = want;
                si.Background = info.Background;
            }
        }
    }

    // Two short, soft chimes made in code (no sound files): a rising two-note "done" and a brighter
    // double "needs you". Sine tones with a quick fade-in and a gentle fade-out, at moderate volume.
    static class Chimes
    {
        static byte[] done, needs;
        static int volume = 50;   // 0-100; 50 is how loud they've always been

        public static void SetVolume(int v) { if (v != volume) { volume = v; done = null; needs = null; } }

        public static void PlayDone() { Play(ref done, new double[] { 783.99, 1046.50 }, 0.13, 0.42); }    // G5 -> C6
        public static void PlayNeeds() { Play(ref needs, new double[] { 1174.66, 1174.66 }, 0.16, 0.30); } // D6, D6

        static void Play(ref byte[] cache, double[] notes, double gap, double ring)
        {
            if (volume <= 0) return;
            try
            {
                if (cache == null) cache = MakeWav(notes, gap, ring);
                byte[] wav = cache;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { using (MemoryStream ms = new MemoryStream(wav)) using (System.Media.SoundPlayer sp = new System.Media.SoundPlayer(ms)) sp.PlaySync(); }
                    catch { }
                });
            }
            catch { }
        }

        // 16-bit mono PCM WAV. Each note starts "gap" seconds after the previous one and rings for "ring" seconds.
        static byte[] MakeWav(double[] notes, double gap, double ring)
        {
            const int rate = 44100;
            double loud = 0.44 * volume / 100;
            int total = (int)(rate * (gap * (notes.Length - 1) + ring + 0.05));
            double[] mix = new double[total];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(rate * gap * n), len = (int)(rate * ring);
                for (int i = 0; i < len && start + i < total; i++)
                {
                    double t = (double)i / rate;
                    double attack = Math.Min(1.0, t / 0.006);                 // 6 ms fade-in, no click
                    double decay = Math.Exp(-t * 7.0) * (1.0 - (double)i / len); // soft ring that reaches zero
                    double tone = Math.Sin(2 * Math.PI * notes[n] * t) + 0.18 * Math.Sin(4 * Math.PI * notes[n] * t);
                    mix[start + i] += tone * attack * decay;
                }
            }
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + total * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(total * 2);
                for (int i = 0; i < total; i++)
                {
                    double v = Math.Max(-1.0, Math.Min(1.0, mix[i] * loud));
                    w.Write((short)(v * 32767));
                }
                w.Flush();
                return ms.ToArray();
            }
        }
    }

    // Says alerts out loud ("My Project is done") with the voices built into Windows; nothing goes online.
    // One at a time, in order, on a background thread.
    static class Speech
    {
        class Line { public string Text, Voice; public int Volume, DelayMs; public DateTime At; }
        static readonly Queue<Line> lines = new Queue<Line>();
        static bool talking = false;

        // { name as Windows knows it, name to show }
        public static List<string[]> Voices()
        {
            List<string[]> l = new List<string[]>();
            try
            {
                using (System.Speech.Synthesis.SpeechSynthesizer s = new System.Speech.Synthesis.SpeechSynthesizer())
                    foreach (System.Speech.Synthesis.InstalledVoice v in s.GetInstalledVoices())
                        if (v.Enabled)
                            l.Add(new string[] { v.VoiceInfo.Name, v.VoiceInfo.Name.Replace("Microsoft ", "").Replace(" Desktop", "") +
                                " (" + v.VoiceInfo.Gender.ToString().ToLowerInvariant() + ", " + v.VoiceInfo.Culture.Name + ")" });
            }
            catch (Exception ex) { Log.Write("voice: " + Log.Why(ex)); }
            return l;
        }

        // delayMs leaves room for a chime first. replace: drop what's still waiting (for previews).
        public static void Say(string text, string voice, int volume, int delayMs, bool replace)
        {
            if (volume <= 0) return;
            Line n = new Line(); n.Text = text; n.Voice = voice; n.Volume = volume; n.DelayMs = delayMs; n.At = DateTime.UtcNow;
            lock (lines)
            {
                if (replace) lines.Clear();
                lines.Enqueue(n);
                if (talking) return;
                talking = true;
            }
            Thread t = new Thread(Talk); t.IsBackground = true; t.Start();
        }

        static void Talk()
        {
            while (true)
            {
                Line n;
                lock (lines)
                {
                    if (lines.Count == 0) { talking = false; return; }
                    n = lines.Dequeue();
                }
                if ((DateTime.UtcNow - n.At).TotalSeconds > 30) continue;   // old news by now
                try
                {
                    byte[] wav = Render(n.Text, n.Voice, n.Volume);
                    int wait = n.DelayMs - (int)(DateTime.UtcNow - n.At).TotalMilliseconds;
                    if (wait > 0) Thread.Sleep(wait);
                    using (MemoryStream ms = new MemoryStream(wav)) using (System.Media.SoundPlayer sp = new System.Media.SoundPlayer(ms)) sp.PlaySync();
                }
                catch (Exception ex) { Log.Write("voice: " + Log.Why(ex)); }
            }
        }

        // The spoken text as a WAV. A voice that's no longer installed falls back to Windows' default one.
        public static byte[] Render(string text, string voice, int volume)
        {
            using (MemoryStream ms = new MemoryStream())
            using (System.Speech.Synthesis.SpeechSynthesizer s = new System.Speech.Synthesis.SpeechSynthesizer())
            {
                if (voice.Length > 0) try { s.SelectVoice(voice); } catch (ArgumentException) { }
                s.Volume = volume;
                s.SetOutputToWaveStream(ms);
                s.Speak(text);
                s.SetOutputToNull();   // finishes the WAV header
                return ms.ToArray();
            }
        }
    }

    // Pop-ups that never make Windows' own notification sound (NotifyIcon.ShowBalloonTip can't ask for that).
    static class Balloon
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NOTIFYICONDATA
        {
            public int cbSize; public IntPtr hWnd; public int uID; public int uFlags; public int uCallbackMessage; public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public int dwState; public int dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public int uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public int dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA data);
        const int NIM_MODIFY = 1, NIF_INFO = 0x10, NIIF_INFO = 1, NIIF_WARNING = 2, NIIF_NOSOUND = 0x10;

        public static void Show(NotifyIcon icon, string title, string text, bool warning)
        {
            try
            {
                BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic;
                object window = typeof(NotifyIcon).GetField("window", bf).GetValue(icon);
                int id = (int)typeof(NotifyIcon).GetField("id", bf).GetValue(icon);
                NOTIFYICONDATA d = new NOTIFYICONDATA();
                d.cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA));
                d.hWnd = ((NativeWindow)window).Handle;
                d.uID = id;
                d.uFlags = NIF_INFO;
                d.szInfoTitle = title.Length > 63 ? title.Substring(0, 63) : title;
                d.szInfo = text.Length > 255 ? text.Substring(0, 255) : text;
                d.uTimeoutOrVersion = 6000;
                d.dwInfoFlags = (warning ? NIIF_WARNING : NIIF_INFO) | NIIF_NOSOUND;
                if (d.hWnd != IntPtr.Zero && Shell_NotifyIcon(NIM_MODIFY, ref d)) return;
            }
            catch { }
            icon.ShowBalloonTip(6000, title, text, warning ? ToolTipIcon.Warning : ToolTipIcon.Info);   // fallback
        }
    }

    // Per-user install: no admin rights. The exe copies itself to %LOCALAPPDATA%\Programs\ClaudeAlert,
    // starts with Windows, gets a Start menu shortcut and an entry in Settings > Apps with Uninstall.
    static class Installer
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ClaudeAlert";
        public const string RunName = "ClaudeAlert";

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ClaudeAlert"); } }
        public static string ExePath { get { return Path.Combine(Dir, "ClaudeAlert.exe"); } }
        static string ShortcutPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Claude Alert.lnk"); } }

        // ---- Claude Light (the name up to 1.9) ----
        const string OldUninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ClaudeLight";
        const string OldRunName = "ClaudeLight";
        static string LocalData { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        static string OldDir { get { return Path.Combine(LocalData, "Programs", "ClaudeLight"); } }
        static string OldExePath { get { return Path.Combine(OldDir, "ClaudeLight.exe"); } }
        static string OldDataDir { get { return Path.Combine(LocalData, "ClaudeLight"); } }
        static string OldShortcutPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Claude Light.lnk"); } }

        // Closes Claude Light, moves its settings, pet list and log over, and removes it: its program, startup
        // entry, Start menu shortcut and Settings > Apps entry. True if there was anything to move.
        public static bool MoveFromClaudeLight()
        {
            bool registered = false;
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(OldUninstallKey)) registered = k != null; } catch { }
            if (!registered && !File.Exists(OldExePath) && !Directory.Exists(OldDataDir)) return false;
            try
            {
                EventWaitHandle q;
                if (EventWaitHandle.TryOpenExisting("Local\\ClaudeLightQuit", out q)) { q.Set(); q.Dispose(); }
                DateTime until = DateTime.Now.AddSeconds(5);
                while (DateTime.Now < until && Process.GetProcessesByName("ClaudeLight").Length > 0) Thread.Sleep(200);
                foreach (Process p in Process.GetProcessesByName("ClaudeLight")) { try { p.Kill(); p.WaitForExit(3000); } catch { } p.Dispose(); }

                if (Directory.Exists(OldDataDir))
                {
                    Directory.CreateDirectory(Settings.Dir);
                    foreach (string src in Directory.GetFiles(OldDataDir))
                    {
                        string name = Path.GetFileName(src);
                        if (name.EndsWith(".new") || name.StartsWith("probe-")) continue;
                        string dst = Path.Combine(Settings.Dir, name);
                        if (!File.Exists(dst)) File.Copy(src, dst);
                    }
                    try { Directory.Delete(OldDataDir, true); } catch { }
                }
                InTime(8000, delegate () { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true)) { if (k != null) k.DeleteValue(OldRunName, false); } });
                InTime(8000, delegate () { Registry.CurrentUser.DeleteSubKeyTree(OldUninstallKey, false); });
                try { if (File.Exists(OldShortcutPath)) File.Delete(OldShortcutPath); } catch { }
                for (int i = 0; i < 10 && Directory.Exists(OldDir); i++)
                {
                    try { Directory.Delete(OldDir, true); } catch { Thread.Sleep(300); }
                }
                Log.Write("install: moved over from Claude Light" + (Directory.Exists(OldDir) ? " (its program folder couldn't be removed yet)" : ""));
            }
            catch (Exception ex) { Log.Write("install: moving from Claude Light: " + Log.Why(ex)); }
            return true;
        }

        public static bool IsInstalledCopy()
        {
            try { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(ExePath), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        // Fresh install, update, reinstall of the same version, or replacing a newer version: each gets its own wording.
        public static void OfferInstall(bool quiet)
        {
            string installed = null;
            try { if (File.Exists(ExePath)) installed = FileVersionInfo.GetVersionInfo(ExePath).ProductVersion; } catch { }
            string old = null;
            try { if (File.Exists(OldExePath)) old = FileVersionInfo.GetVersionInfo(OldExePath).ProductVersion; } catch { }
            string kind, msg;
            if (installed == null && old != null)
            {
                kind = "updated";
                msg = "Update Claude Light " + old + " to Claude Alert " + Program.Version + "?\n\n" +
                      "Claude Light has a new name: Claude Alert. It replaces Claude Light, and your settings and pets are kept.";
            }
            else if (installed == null)
            {
                kind = "installed";
                msg = "Install Claude Alert " + Program.Version + "?\n\n" +
                      "It puts a little pet by your clock for each Claude session:\n" +
                      "yellow = working, red = needs you, green = done, black = Claude closed.\n\n" +
                      "It installs for your Windows user only (no admin needed) and starts with Windows.\n" +
                      "You can remove it any time from Settings > Apps, or from its right-click menu.\n\n" +
                      "Claude Alert is an independent project; it is not made, endorsed or supported by Anthropic.";
            }
            else if (installed == Program.Version)
            {
                kind = "reinstalled";
                msg = "Claude Alert " + Program.Version + " is already installed.\n\nReinstall it? Your settings and pets are kept.";
            }
            else if (CompareVersions(installed, Program.Version) > 0)
            {
                kind = "updated";
                msg = "A newer Claude Alert (" + installed + ") is already installed.\n\n" +
                      "Replace it with version " + Program.Version + "? Your settings and pets are kept.";
            }
            else
            {
                kind = "updated";
                msg = "Update Claude Alert from " + installed + " to " + Program.Version + "?\n\n" +
                      "Your settings and pets are kept, and it restarts on its own.";
            }
            if (!quiet && MessageBox.Show(msg, "Claude Alert", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Form progress = quiet ? null : ShowProgress(kind == "installed" ? "Installing Claude Alert..." : "Updating Claude Alert...");
            try
            {
                QuitRunning();
                Directory.CreateDirectory(Dir);
                CopyWithRetry(Application.ExecutablePath, ExePath);
            }
            catch (Exception ex)
            {
                if (progress != null) progress.Close();
                if (!quiet) MessageBox.Show("Claude Alert couldn't be installed:\n\n" + ex.Message, "Claude Alert", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            List<string> late = Register();
            try { Process.Start(ExePath, "/" + kind); } catch { }
            if (progress != null) progress.Close();
            if (late.Count > 0 && !quiet)
                MessageBox.Show("Claude Alert is installed and running, but these steps didn't finish in time:\n\n- " +
                    string.Join("\n- ", late.ToArray()) + "\n\n" +
                    "Security software sometimes holds up new programs while it checks them. Windows may still finish them " +
                    "on its own; if not, reinstall later, or turn on Start with Windows from Claude Alert's right-click menu.",
                    "Claude Alert", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // Runs a step on its own thread and gives up waiting after a while, so the installer never hangs
        // (security software can hold a new program's registry writes while it checks it).
        public static bool InTime(int ms, ThreadStart step)
        {
            Exception error = null;
            Thread t = new Thread(delegate () { try { step(); } catch (Exception ex) { error = ex; } });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);   // the Start menu shortcut uses a COM object
            t.Start();
            DateTime until = DateTime.Now.AddMilliseconds(ms);
            bool done;
            while (!(done = t.Join(100)) && DateTime.Now < until) Application.DoEvents();   // keeps the progress window painted
            if (!done) Log.Write("install: a step took longer than " + (ms / 1000) + " s");
            else if (error != null) Log.Write("install: " + Log.Why(error));
            return done && error == null;
        }

        static int CompareVersions(string a, string b)
        {
            Version va, vb;
            if (Version.TryParse(a.Contains(".") ? a : a + ".0", out va) && Version.TryParse(b.Contains(".") ? b : b + ".0", out vb)) return va.CompareTo(vb);
            return string.CompareOrdinal(a, b);
        }

        // A small "Installing..." window, so a slow install (security software checking the new exe) doesn't look stuck.
        static Form ShowProgress(string text)
        {
            try
            {
                Form f = new Form();
                f.Text = "Claude Alert";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.ControlBox = false;
                f.StartPosition = FormStartPosition.CenterScreen;
                f.ShowInTaskbar = true;
                f.TopMost = true;   // stays in front for the few seconds it's up
                f.Font = SystemFonts.MessageBoxFont;
                try { f.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
                // Size the window from the text itself, so it fits at any display scaling.
                string body = text + "\n\nThis can take a few seconds while Windows checks it.";
                int pad;
                using (Graphics g = f.CreateGraphics()) pad = (int)(18 * g.DpiX / 96f);
                Size textSize = TextRenderer.MeasureText(body, f.Font, new Size(pad * 22, 0), TextFormatFlags.WordBreak);
                Label l = new Label();
                l.Text = body;
                l.AutoSize = false;
                l.Location = new Point(pad, pad);
                l.Size = new Size(textSize.Width + pad, textSize.Height + pad / 2);
                f.Controls.Add(l);
                f.ClientSize = new Size(l.Width + pad * 2, l.Height + pad * 2);
                f.Show();
                Application.DoEvents();
                return f;
            }
            catch { return null; }
        }

        static void CopyWithRetry(string from, string to)
        {
            for (int i = 0; ; i++)
            {
                try { File.Copy(from, to, true); return; }
                catch (IOException) { if (i >= 20) throw; Thread.Sleep(250); }
            }
        }

        // Returns the steps that didn't finish in time. Startup goes last: it's the step security software watches.
        static List<string> Register()
        {
            List<string> late = new List<string>();
            if (!InTime(8000, WriteUninstallEntry)) late.Add("the entry in Settings > Apps");
            if (!InTime(8000, MakeShortcut)) late.Add("the Start menu shortcut");
            if (!InTime(15000, delegate ()
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    k.SetValue(RunName, "\"" + ExePath + "\"");
            })) late.Add("starting with Windows");
            return late;
        }

        static void WriteUninstallEntry()
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "Claude Alert");
                k.SetValue("DisplayVersion", Program.Version);
                k.SetValue("Publisher", "Claude Alert (unofficial)");
                k.SetValue("DisplayIcon", ExePath);
                k.SetValue("InstallLocation", Dir);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("UninstallString", "\"" + ExePath + "\" /uninstall");
                k.SetValue("QuietUninstallString", "\"" + ExePath + "\" /uninstall /quiet");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(ExePath).Length / 1024), RegistryValueKind.DWord);
            }
        }

        public static void EnsureShortcut()
        {
            if (!File.Exists(ShortcutPath)) InTime(8000, MakeShortcut);
        }

        static void MakeShortcut()
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { ShortcutPath });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { ExePath });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Dir });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "Tray pets that show what each Claude session is doing" });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { ExePath + ",0" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Marshal.FinalReleaseComObject(sc);
                Marshal.FinalReleaseComObject(shell);
            }
            catch { }
        }

        // Asks a running copy to close cleanly and waits for it; stops it if it doesn't answer (older versions).
        public static void QuitRunning()
        {
            EventWaitHandle q;
            if (EventWaitHandle.TryOpenExisting(Program.QuitEventName, out q)) { q.Set(); q.Dispose(); }
            int me = Process.GetCurrentProcess().Id;
            DateTime until = DateTime.Now.AddSeconds(5);
            while (DateTime.Now < until)
            {
                bool any = false;
                foreach (Process p in Process.GetProcessesByName("ClaudeAlert")) { if (p.Id != me) any = true; p.Dispose(); }
                if (!any) return;
                Thread.Sleep(200);
                Application.DoEvents();
            }
            foreach (Process p in Process.GetProcessesByName("ClaudeAlert"))
            {
                try { if (p.Id != me) { p.Kill(); p.WaitForExit(3000); } } catch { }
                p.Dispose();
            }
        }

        public static void Uninstall(bool quiet)
        {
            bool registered = false;
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(UninstallKey)) registered = k != null; } catch { }
            if (!File.Exists(ExePath) && !registered)
            {
                if (!quiet) MessageBox.Show("Claude Alert isn't installed on this PC.", "Claude Alert", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!quiet && MessageBox.Show("Uninstall Claude Alert?\n\n" +
                    "This removes the app, its pets, its startup entry, its Start menu shortcut and its settings.\n" +
                    "Your Claude sessions aren't affected.", "Claude Alert",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            QuitRunning();
            InTime(8000, delegate () { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true)) { if (k != null) k.DeleteValue(RunName, false); } });
            InTime(8000, delegate () { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); });
            try { if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath); } catch { }
            try { if (Directory.Exists(Settings.Dir)) Directory.Delete(Settings.Dir, true); } catch { }
            if (!quiet) MessageBox.Show("Claude Alert has been uninstalled.", "Claude Alert", MessageBoxButtons.OK, MessageBoxIcon.Information);
            // The running exe can't delete itself: a hidden cmd removes the folder a moment after this exits
            // (started after the message above, so the exe isn't still open when it runs).
            try
            {
                if (Directory.Exists(Dir))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                        "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + Dir + "\"");
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    psi.WorkingDirectory = Path.GetTempPath();
                    Process.Start(psi);
                }
            }
            catch { }
        }

        // Windows 10 hides new tray icons behind the ^ arrow. This turns on "Always show all icons"
        // and restarts Explorer so it takes effect. (Windows 11 has no such switch.)
        public static bool IsWindows10()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int build;
                    return k != null && int.TryParse(k.GetValue("CurrentBuildNumber") as string, out build) && build < 22000;
                }
            }
            catch { return false; }
        }

        public static bool AllIconsShown()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer"))
                {
                    object v = k == null ? null : k.GetValue("EnableAutoTray");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        public static void ShowAllIcons()
        {
            if (MessageBox.Show("Windows hides new tray icons behind the ^ arrow, so new pets can end up there.\n\n" +
                    "Turn on Windows' \"Always show all icons in the notification area\"?\n" +
                    "This shows every app's tray icon, and restarts Explorer so it takes effect: the taskbar " +
                    "blinks for a moment and open folder windows close.", "Claude Alert",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer"))
                    k.SetValue("EnableAutoTray", 0, RegistryValueKind.DWord);
                foreach (Process p in Process.GetProcessesByName("explorer")) { try { p.Kill(); p.WaitForExit(5000); } catch { } p.Dispose(); }
                Thread.Sleep(1500);
                if (Process.GetProcessesByName("explorer").Length == 0) Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
            }
            catch (Exception ex)
            {
                MessageBox.Show("Couldn't change the setting:\n\n" + ex.Message, "Claude Alert", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    static class Native
    {
        [DllImport("user32.dll")]
        public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("oleacc.dll")] public static extern int AccessibleObjectFromWindow(IntPtr hWnd, uint id, ref Guid iid,
            [MarshalAs(UnmanagedType.IUnknown)] out object acc);
        [DllImport("oleacc.dll")] public static extern int AccessibleChildren([MarshalAs(UnmanagedType.Interface)] object acc, int start, int count,
            [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.Struct, SizeParamIndex = 2)] object[] kids, out int got);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct NOTIFYICONIDENTIFIER { public uint cbSize; public IntPtr hWnd; public uint uID; public Guid guidItem; }
        [DllImport("shell32.dll")] public static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER id, out RECT r);
    }

    class Settings
    {
        public bool Popups = true;
        public bool Sounds = true;    // the soft chimes; pop-ups themselves are always silent
        public bool OnlyWhenUnfocused = true;
        public int MinSecondsForDonePopup = 3;
        public int ScanIntervalMs = 2000;
        // Green as soon as a session is done (0). A session sometimes ends its turn for a few seconds while its
        // helpers keep working; anyone who'd rather not see those brief greens can make pets wait this many quiet
        // seconds first. Turning yellow or red is always immediate.
        public int GreenAfterSeconds = 0;
        public int FullWalkSeconds = 60;    // how often the whole window is walked again (the scans between read only the session list)
        public string[] ProcessNames = new string[] { "claude" };
        // Seen in Claude 6.28899 (2026-11-28): the composer's "Stop" / "Stop response" button while a reply is
        // being written, and " Running" at the end of a sidebar session row's name for every busy session.
        public string[] WorkingButtons = new string[] { "Stop response", "Stop" };
        public string[] WorkingRows = new string[] { "Running" };
        // A question card shows Skip / Submit / Other. Allow / Deny are for tool approval prompts.
        public string[] NeedsButtons = new string[] { "Allow once", "Allow always", "Always allow", "Allow for this chat", "Allow", "Deny", "Skip" };
        // "Awaiting input" seen while a question card was open; a finished session says "Unread response" (= green).
        public string[] NeedsRows = new string[] { "Awaiting*", "Needs input", "Needs approval", "Waiting for you" };
        public string[] DoneRows = new string[] { "Unread response" };
        // What Claude adds after the status: a session running in the cloud (started from a phone, say) is
        // "<title> Running Cloud".
        public string[] RowBadges = new string[] { "Cloud" };
        public bool SessionPets = true;   // one extra pet per busy / waiting / finished session
        public bool MainPet = false;      // the overall pet; shown anyway while there are no session pets
        public bool PulseWorking = true;  // yellow pets fade bright to dark and back while their session works
        public bool BlinkDone = true;     // green "done, unread" pets turn white for a moment every few seconds
        public bool ReadSessionLogs = true; // also read Claude Code's session log files, which keep updating while Claude is minimized
        public bool SortPets = false;        // keep pets in color order: red, yellow, green (left to right)
        public bool RepeatDoneSound = false; // repeat the "done" chime every 10 s until you look at the finished session
        public bool Speak = false;           // say alerts out loud
        public string Voice = "";            // a Windows voice by name; empty = Windows' default
        public int VoiceVolume = 80, ChimeVolume = 50;   // 0-100
        public string Colors = "standard";   // standard (yellow / red / green) or contrast (yellow / magenta / blue)
        public bool QuietHours = false;      // no chimes between QuietFrom and QuietTo
        public string QuietFrom = "23:00", QuietTo = "08:00";
        public string[] Muted = new string[0];   // sessions with no pop-ups or chimes
        public string[] Kept = new string[0];    // sessions whose pets "Remove finished pets" leaves alone
        public bool HideNames = false;           // keep session names out of log.txt
        public string ClaudeVersion = "";        // the Claude app version last seen, to notice updates

        // "23:00" -> minutes after midnight, or -1.
        public static int ParseTime(string v)
        {
            string[] p = (v ?? "").Split(':');
            int h, m;
            if (p.Length == 2 && int.TryParse(p[0], out h) && int.TryParse(p[1], out m) && h >= 0 && h < 24 && m >= 0 && m < 60) return h * 60 + m;
            return -1;
        }

        public bool InQuietHours()
        {
            if (!QuietHours) return false;
            int a = ParseTime(QuietFrom), b = ParseTime(QuietTo);
            if (a < 0 || b < 0 || a == b) return false;
            int now = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
            return a < b ? now >= a && now < b : now >= a || now < b;   // over midnight
        }

        public bool SpeakNow() { return Speak && !InQuietHours(); }
        public bool ChimeNow() { return Sounds && !InQuietHours(); }

        public static bool InList(string[] list, string title)
        {
            foreach (string x in list) if (x == title) return true;
            return false;
        }

        public static string[] WithItem(string[] list, string title, bool on)
        {
            List<string> l = new List<string>();
            foreach (string x in list) if (x != title) l.Add(x);
            if (on) l.Add(title);
            return l.ToArray();
        }

        public static string[] Renamed(string[] list, string from, string to)
        {
            string[] r = (string[])list.Clone();
            for (int i = 0; i < r.Length; i++) if (r[i] == from) r[i] = to;
            return r;
        }

        const int CurrentVersion = 7;   // 5 = scans every 2 s (was 1 s); 7 = green right away (early 1.2 builds waited 20 / 8 s)
        int version = 0;

        static string testDir = null;   // set only by the tests, so they never touch your real settings
        public static string Dir { get { return testDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeAlert"); } }
        public static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        static string[] SplitList(string v)
        {
            List<string> l = new List<string>();
            foreach (string p in v.Split('|')) { string t = p.Trim(); if (t.Length > 0 && l.Count < 500) l.Add(t); }
            return l.ToArray();
        }

        // Words to look for in Claude's window. "*" or a single letter would match everything: those are dropped,
        // and if nothing usable is left, the built-in list stays.
        static string[] Words(string v, string[] builtIn)
        {
            List<string> l = new List<string>();
            foreach (string w in SplitList(v)) if (w.TrimEnd('*').Trim().Length >= 2 && w.Length <= 200 && l.Count < 100) l.Add(w);
            return l.Count > 0 || v.Length == 0 ? l.ToArray() : builtIn;
        }

        // Session names in a list: "|" separates them, so one inside a name is written as %7C.
        static string[] Names(string v)
        {
            string[] l = SplitList(v);
            for (int i = 0; i < l.Length; i++) l[i] = CleanName(l[i].Replace("%7C", "|").Replace("%25", "%"));
            return l;
        }
        static string JoinNames(string[] names)
        {
            string[] l = new string[names.Length];
            for (int i = 0; i < l.Length; i++) l[i] = CleanName(names[i]).Replace("%", "%25").Replace("|", "%7C");
            return string.Join("|", l);
        }

        // One line of plain text: line breaks and other control characters become spaces (a session's name could
        // otherwise add lines of its own to settings.ini), and the marks that make text read backwards are dropped.
        public static string CleanText(string s, int max)
        {
            if (s == null) return null;
            StringBuilder sb = null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool turn = (c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069');
                bool bad = turn || char.IsControl(c) || c == '\u2028' || c == '\u2029';
                if (bad && sb == null) sb = new StringBuilder(s, 0, i, s.Length);
                if (sb != null && !turn) sb.Append(bad ? ' ' : c);
            }
            if (sb != null) s = sb.ToString();
            return s.Length > max ? s.Substring(0, max) : s;
        }
        public static string CleanName(string s) { return s == null ? null : CleanText(s, 500).Trim(); }

        static int Between(int n, int min, int max) { return Math.Max(min, Math.Min(max, n)); }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) { s.version = CurrentVersion; s.Save(); return s; }
                string text = SafeFile.ReadSmall(FilePath, 1 << 20);
                if (text == null)
                {
                    // Over 1 MB: not something this app wrote. Set it aside and start with the defaults.
                    string aside = Path.Combine(Dir, "settings.bad.ini");
                    try { File.Delete(aside); } catch { }
                    File.Move(FilePath, aside);
                    s.version = CurrentVersion; s.Save(); return s;
                }
                Dictionary<string, string[]> lists = new Dictionary<string, string[]>();
                HashSet<string> seen = new HashSet<string>();
                foreach (string raw in text.Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    seen.Add(k);
                    string v = line.Substring(eq + 1).Trim();
                    bool on = v == "1" || v.ToLowerInvariant() == "true" || v.ToLowerInvariant() == "yes";
                    int n;
                    switch (k)
                    {
                        case "popups": s.Popups = on; break;
                        case "sounds": s.Sounds = on; break;
                        case "sessionpets": break;   // always one pet per session now (old option ignored)
                        case "mainpet": s.MainPet = on; break;
                        case "pulseworking": s.PulseWorking = on; break;
                        case "blinkdone": s.BlinkDone = on; break;
                        case "readsessionlogs": s.ReadSessionLogs = on; break;
                        case "repeatdonesound": s.RepeatDoneSound = on; break;
                        case "speak": s.Speak = on; break;
                        case "voice": s.Voice = CleanText(v, 200); break;
                        case "voicevolume": if (int.TryParse(v, out n)) s.VoiceVolume = Math.Max(0, Math.Min(100, n)); break;
                        case "chimevolume": if (int.TryParse(v, out n)) s.ChimeVolume = Math.Max(0, Math.Min(100, n)); break;
                        case "sortpets": s.SortPets = on; break;
                        case "colors": s.Colors = v.ToLowerInvariant() == "contrast" ? "contrast" : "standard"; break;
                        case "marks": break;   // only in unreleased 2.0 test builds
                        case "quiethours": s.QuietHours = on; break;
                        case "quietfrom": if (ParseTime(v) >= 0) s.QuietFrom = v; break;
                        case "quietto": if (ParseTime(v) >= 0) s.QuietTo = v; break;
                        case "muted": s.Muted = Names(v); break;
                        case "kept": s.Kept = Names(v); break;
                        case "hidenames": s.HideNames = on; break;
                        case "claudeversion": s.ClaudeVersion = CleanText(v, 100); break;
                        case "donerows": lists["dr"] = Words(v, s.DoneRows); break;
                        case "onlywhenunfocused": s.OnlyWhenUnfocused = on; break;
                        case "minsecondsfordonepopup": if (int.TryParse(v, out n)) s.MinSecondsForDonePopup = Between(n, 0, 86400); break;
                        case "scanintervalms": if (int.TryParse(v, out n) && n >= 250) s.ScanIntervalMs = Between(n, 250, 60000); break;
                        case "greenafterseconds": if (int.TryParse(v, out n) && n >= 0) s.GreenAfterSeconds = Between(n, 0, 3600); break;
                        case "fullwalkseconds": if (int.TryParse(v, out n) && n >= 15) s.FullWalkSeconds = Between(n, 15, 3600); break;
                        case "processnames": s.ProcessNames = Words(v, s.ProcessNames); if (s.ProcessNames.Length == 0) s.ProcessNames = new string[] { "claude" }; break;
                        case "settingsversion": int.TryParse(v, out s.version); break;
                        case "workingbuttons": lists["wb"] = Words(v, s.WorkingButtons); break;
                        case "workingrows": lists["wr"] = Words(v, s.WorkingRows); break;
                        case "needsbuttons": lists["nb"] = Words(v, s.NeedsButtons); break;
                        case "rowbadges": s.RowBadges = Words(v, s.RowBadges); break;
                        case "needsrows": lists["nr"] = Words(v, s.NeedsRows); break;
                    }
                }
                // Older files hold the first, unchecked button guesses: keep the new defaults for those.
                if (s.version >= CurrentVersion)
                {
                    string[] l;
                    if (lists.TryGetValue("wb", out l)) s.WorkingButtons = l;
                    if (lists.TryGetValue("wr", out l)) s.WorkingRows = l;
                    if (lists.TryGetValue("nb", out l)) s.NeedsButtons = l;
                    if (lists.TryGetValue("nr", out l)) s.NeedsRows = l;
                    if (lists.TryGetValue("dr", out l)) s.DoneRows = l;
                    // Write back any options this file doesn't list yet, so every option can be seen and edited.
                    foreach (string key in new string[] { "pulseworking", "blinkdone", "readsessionlogs", "repeatdonesound", "speak", "voice", "voicevolume", "chimevolume", "sortpets", "colors", "quiethours", "greenafterseconds", "fullwalkseconds", "mainpet", "rowbadges", "hidenames" })
                        if (!seen.Contains(key)) { s.Save(); break; }
                }
                else
                {
                    // Keep the lists from 1.1 / early 1.2 (they match today's defaults); move old defaults to new ones.
                    if (s.version >= 4)
                    {
                        string[] l;
                        if (lists.TryGetValue("wb", out l)) s.WorkingButtons = l;
                        if (lists.TryGetValue("wr", out l)) s.WorkingRows = l;
                        if (lists.TryGetValue("nb", out l)) s.NeedsButtons = l;
                        if (lists.TryGetValue("nr", out l)) s.NeedsRows = l;
                        if (lists.TryGetValue("dr", out l)) s.DoneRows = l;
                    }
                    if (s.version < 5 && s.ScanIntervalMs == 1000) s.ScanIntervalMs = 2000;
                    if (s.version < 7 && (s.GreenAfterSeconds == 20 || s.GreenAfterSeconds == 8)) s.GreenAfterSeconds = 0;
                    s.version = CurrentVersion; s.Save();
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# Claude Alert settings. Saved automatically; you can also edit by hand.");
                sb.AppendLine("# Lists use | between items. Button names are matched exactly (ignoring case);");
                sb.AppendLine("# end a name with * to match anything starting with it, e.g. Allow*");
                sb.AppendLine("# Rows = the status word at the end of a session's name in Claude's sidebar.");
                sb.AppendLine("SettingsVersion=" + CurrentVersion);
                sb.AppendLine("Popups=" + (Popups ? "1" : "0"));
                sb.AppendLine("Sounds=" + (Sounds ? "1" : "0"));
                sb.AppendLine("SessionPets=" + (SessionPets ? "1" : "0"));
                sb.AppendLine("MainPet=" + (MainPet ? "1" : "0"));
                sb.AppendLine("PulseWorking=" + (PulseWorking ? "1" : "0"));
                sb.AppendLine("BlinkDone=" + (BlinkDone ? "1" : "0"));
                sb.AppendLine("ReadSessionLogs=" + (ReadSessionLogs ? "1" : "0"));
                sb.AppendLine("RepeatDoneSound=" + (RepeatDoneSound ? "1" : "0"));
                sb.AppendLine("Speak=" + (Speak ? "1" : "0"));
                sb.AppendLine("Voice=" + Voice);
                sb.AppendLine("VoiceVolume=" + VoiceVolume);
                sb.AppendLine("ChimeVolume=" + ChimeVolume);
                sb.AppendLine("SortPets=" + (SortPets ? "1" : "0"));
                sb.AppendLine("Colors=" + Colors);
                sb.AppendLine("QuietHours=" + (QuietHours ? "1" : "0"));
                sb.AppendLine("QuietFrom=" + QuietFrom);
                sb.AppendLine("QuietTo=" + QuietTo);
                sb.AppendLine("Muted=" + JoinNames(Muted));
                sb.AppendLine("Kept=" + JoinNames(Kept));
                sb.AppendLine("HideNames=" + (HideNames ? "1" : "0"));
                sb.AppendLine("ClaudeVersion=" + ClaudeVersion);
                sb.AppendLine("OnlyWhenUnfocused=" + (OnlyWhenUnfocused ? "1" : "0"));
                sb.AppendLine("MinSecondsForDonePopup=" + MinSecondsForDonePopup);
                sb.AppendLine("ScanIntervalMs=" + ScanIntervalMs);
                sb.AppendLine("GreenAfterSeconds=" + GreenAfterSeconds);
                sb.AppendLine("FullWalkSeconds=" + FullWalkSeconds);
                sb.AppendLine("ProcessNames=" + string.Join("|", ProcessNames));
                sb.AppendLine("WorkingButtons=" + string.Join("|", WorkingButtons));
                sb.AppendLine("WorkingRows=" + string.Join("|", WorkingRows));
                sb.AppendLine("NeedsButtons=" + string.Join("|", NeedsButtons));
                sb.AppendLine("NeedsRows=" + string.Join("|", NeedsRows));
                sb.AppendLine("DoneRows=" + string.Join("|", DoneRows));
                sb.AppendLine("RowBadges=" + string.Join("|", RowBadges));
                SafeFile.Write(FilePath, sb.ToString());
            }
            catch { }
        }

        public static bool Matches(string name, string[] patterns)
        {
            foreach (string p in patterns)
            {
                if (p.EndsWith("*"))
                {
                    if (name.StartsWith(p.Substring(0, p.Length - 1), StringComparison.OrdinalIgnoreCase)) return true;
                }
                else if (string.Equals(name, p, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // Cuts what follows the status in a row's name: badges like "Cloud", and "Merged · 2 pull requests".
        static readonly System.Text.RegularExpressions.Regex pullRequests =
            new System.Text.RegularExpressions.Regex(@" (Open|Draft|Merged|Closed) \S \d+ pull requests?$");
        public static string WithoutBadges(string name, string[] badges)
        {
            for (bool cut = true; cut; )
            {
                cut = false;
                foreach (string b in badges)
                    if (name.EndsWith(" " + b, StringComparison.OrdinalIgnoreCase)) { name = name.Substring(0, name.Length - b.Length - 1); cut = true; }
                string rest = pullRequests.Replace(name, "");
                if (rest != name) { name = rest; cut = true; }
            }
            return name;
        }

        // Sidebar rows are named "<session title> <status>", e.g. "[In Progress] Claude Alert Running".
        // A pattern ending in * also matches when more text follows the status.
        public static bool RowMatches(string name, string[] statuses)
        {
            foreach (string p in statuses)
            {
                if (p.EndsWith("*"))
                {
                    if (name.IndexOf(" " + p.Substring(0, p.Length - 1), StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
                else if (name.EndsWith(" " + p, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // A session started by another session shows that under its name in the sidebar ("<title> Started by
        // Claude from <other session>"); the session itself is just <title>, as in its log.
        public static string CleanTitle(string title)
        {
            int i = title.IndexOf(" Started by Claude from ", StringComparison.Ordinal);
            return i > 0 ? title.Substring(0, i).Trim() : title;
        }

        public static string RowTitle(string name, string[] statuses)
        {
            foreach (string p in statuses)
            {
                string t = p.TrimEnd('*');
                int i = name.LastIndexOf(" " + t, StringComparison.OrdinalIgnoreCase);
                if (i > 0) return name.Substring(0, i).Trim();
            }
            return name;
        }
    }

    class ScanResult
    {
        public string State = "off";   // off | ready | working | needs | waking (no answer yet)
        public string Detail = "";
        public bool Foreground;
        public IntPtr Hwnd = IntPtr.Zero;
        public bool SawRows;   // false = no answer about sessions (e.g. still waking), so leave session pets alone
        public List<SessionInfo> Sessions = new List<SessionInfo>();
        public List<string> RowNames = new List<string>();   // every sidebar row, with or without a status
        public string OpenTitle;   // the session Claude is showing right now (from its "<title>, rename session" button)
        public bool LogsOnly;      // Claude's session list couldn't be read; the sessions come from the logs alone
        public Dictionary<string, string> Renames;   // old title -> new title (from the session logs)
    }

    class SessionInfo
    {
        public string Row = "";     // the sidebar row's full name, used to find it again when clicked
        public string Title = "";   // session title without the status
        public string State = "";   // working | needs | done | idle (idle only from the logs)
        public int Background;      // agents / background commands still running (from the session log)
    }

    static class Scanner
    {
        public class WindowInfo { public bool Running; public IntPtr Hwnd = IntPtr.Zero; public int Pid; }

        // When the Claude app that owns the window was started (UTC).
        public static DateTime ClaudeStarted = DateTime.MinValue;
        static int startedPid = 0;
        static void NoteStart(int pid)
        {
            if (pid == 0 || pid == startedPid) return;
            startedPid = pid;
            try { using (Process p = Process.GetProcessById(pid)) ClaudeStarted = p.StartTime.ToUniversalTime(); }
            catch { ClaudeStarted = DateTime.MinValue; }
        }

        public static WindowInfo FindClaude(string[] processNames)
        {
            WindowInfo info = new WindowInfo();
            HashSet<uint> pids = new HashSet<uint>();
            foreach (string pn in processNames)
            {
                foreach (Process p in Process.GetProcessesByName(pn)) { pids.Add((uint)p.Id); p.Dispose(); }
            }
            if (pids.Count == 0) return info;

            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            Native.EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains(pid)) return true;
                StringBuilder cls = new StringBuilder(256);
                Native.GetClassName(h, cls, 256);
                if (!cls.ToString().StartsWith("Chrome_WidgetWin")) return true;   // Electron window = desktop app (not the Claude Code CLI)
                info.Running = true;
                if (!Native.IsWindowVisible(h)) return true;
                StringBuilder title = new StringBuilder(256);
                Native.GetWindowText(h, title, 256);
                if (title.Length == 0) return true;
                Native.RECT r;
                Native.GetWindowRect(h, out r);
                long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                if (Native.IsIconic(h)) area = 1;
                if (best == IntPtr.Zero || area > bestArea) { best = h; bestArea = area; info.Pid = (int)pid; }
                return true;
            }, IntPtr.Zero);
            info.Hwnd = best;
            NoteStart(info.Pid);
            return info;
        }

        // One button or link seen in Claude's window, from either reader.
        class Item { public bool Row, Off, InList; public string Name; public List<int> Path; }

        // How Claude's window is read (learned the hard way, Claude desktop 6.28899):
        //  - UI Automation goes blind whenever Chromium switches to its "legacy window" mode, which it does on its
        //    own, and even when it works it can take minutes on a long conversation. So it isn't used for scanning.
        //  - MSAA works in both modes. A full walk of the window takes 0.4-3 s, so it only runs now and then and
        //    remembers where the session list (and the message box) sit; the scans in between read just those parts.
        static int usualRows = 0, shortScans = 0;
        public static string LastSource = "";
        static List<int> listPath, composerPath;           // child-index paths from the window to those two parts
        static DateTime nextFullWalk = DateTime.MinValue, lastFullWalk = DateTime.MinValue;
        static IAccessible cachedList;
        static List<IAccessible> cachedRows;               // the session-row links themselves
        static DateTime nextListWalk = DateTime.MinValue;
        static IAccessible cachedHeader;                   // the open session's "<title>, rename session" button

        // The title of the session Claude is showing, or null if it can't be read.
        static string ReadOpenTitle()
        {
            IAccessible h = cachedHeader;
            if (h == null) return null;
            try
            {
                string n = h.get_accName(0);
                const string suffix = ", rename session";
                if (n != null && n.EndsWith(suffix, StringComparison.Ordinal)) return Settings.CleanName(n.Substring(0, n.Length - suffix.Length));
            }
            catch { }
            cachedHeader = null;
            return null;
        }

        public static ScanResult Scan(Settings s)
        {
            ScanResult res = new ScanResult();
            if (s.ReadSessionLogs) res.Renames = Transcripts.TakeRenames();
            WindowInfo w = FindClaude(s.ProcessNames);
            if (!w.Running) { res.State = "off"; return res; }
            res.State = "ready";
            // Running in the tray with no window open: the session logs are all there is to go on.
            if (w.Hwnd == IntPtr.Zero) return s.ReadSessionLogs ? FromLogsOnly(res) : res;

            res.Foreground = Native.GetForegroundWindow() == w.Hwnd;
            bool minimized = Native.IsIconic(w.Hwnd);

            string source;
            List<Item> found = ReadSmart(w.Hwnd, s, out source);
            int rows = CountSessionRows(found);
            if (found.Count < 8)
            {
                // Only the title bar: right after Claude starts, its window shows accessibility tools almost nothing
                // until a UI Automation client asks for it. Ask (now and then), and meanwhile go by the logs.
                PokeUia(w.Hwnd);
                if (s.ReadSessionLogs) { res.Hwnd = w.Hwnd; return FromLogsOnly(res); }
                res.State = "waking"; return res;
            }
            if (source != LastSource) { Log.Write("scan: " + source); LastSource = source; }
            res.OpenTitle = ReadOpenTitle();

            // A read taken while Claude rebuilds its tree can be missing most rows. Don't act on it (that would
            // turn busy pets green or drop them): keep the colors, and only accept a lower count once it repeats.
            if (rows > 0 && usualRows >= 6 && rows < usualRows * 6 / 10 && ++shortScans < 4) { res.State = "waking"; return res; }
            shortScans = 0;
            if (rows > 0) usualRows = rows;

            res.Hwnd = w.Hwnd;
            bool needsBtn = false, workingBtn = false;
            string needsWhat = "";
            Dictionary<string, SessionInfo> sessions = new Dictionary<string, SessionInfo>();
            foreach (Item e in found)
            {
                string name = Settings.CleanText(e.Name ?? "", 2000).Trim();
                bool offscreen = e.Off, isRow = e.Row;
                if (name.Length == 0) continue;
                if (isRow)
                {
                    // Rows count even when scrolled out of view in the sidebar.
                    res.RowNames.Add(name);
                    string st = null; string[] pats = null;
                    string plain = Settings.WithoutBadges(name, s.RowBadges);
                    if (Settings.RowMatches(plain, s.NeedsRows)) { st = "needs"; pats = s.NeedsRows; }
                    else if (Settings.RowMatches(plain, s.WorkingRows)) { st = "working"; pats = s.WorkingRows; }
                    else if (Settings.RowMatches(plain, s.DoneRows)) { st = "done"; pats = s.DoneRows; }
                    if (st == null) continue;
                    SessionInfo si = new SessionInfo();
                    si.Row = name; si.Title = Settings.CleanName(Settings.CleanTitle(Settings.RowTitle(plain, pats))); si.State = st;
                    if (!sessions.ContainsKey(si.Title)) sessions[si.Title] = si;   // a session can be listed twice (pinned + group)
                    continue;
                }
                // The Code tab's session list is showing (its group headers have these buttons). Without it,
                // e.g. in the Chat tab, the lack of rows says nothing about the sessions.
                if (name.StartsWith("New session in ", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Group and sort", StringComparison.OrdinalIgnoreCase))
                    res.SawRows = true;
                if (offscreen && !minimized) continue;
                if (Settings.Matches(name, s.NeedsButtons)) { needsBtn = true; if (needsWhat.Length == 0) needsWhat = name; }
                else if (Settings.Matches(name, s.WorkingButtons)) workingBtn = true;
            }
            if (sessions.Count > 0) res.SawRows = true;

            // Claude stops updating its window for accessibility tools while it's minimized, so the sidebar can
            // keep saying "Running" long after a reply ended. Each session's log file on disk is written the moment
            // a turn starts or ends, so where the two disagree, the log decides (Claude's red still wins).
            if (s.ReadSessionLogs)
            {
                if (res.SawRows) Transcripts.Merge(sessions, res.RowNames, null);
                else { Transcripts.Merge(sessions, null, KnownTitles); res.LogsOnly = sessions.Count > 0; }   // e.g. the Chat tab
            }
            res.Sessions.AddRange(sessions.Values);
            Summarize(res, needsBtn, !res.SawRows && workingBtn, needsWhat);   // with the session list in view, sessions decide
            return res;
        }

        // Session titles that already have pets; set by the tray before each scan (used when only the logs can be read).
        public static volatile string[] KnownTitles = new string[0];

        static ScanResult FromLogsOnly(ScanResult res)
        {
            Dictionary<string, SessionInfo> sessions = new Dictionary<string, SessionInfo>();
            Transcripts.Merge(sessions, null, KnownTitles);
            res.Sessions.AddRange(sessions.Values);
            res.LogsOnly = true;
            Summarize(res, false, false, "");
            return res;
        }

        static void Summarize(ScanResult res, bool needs, bool working, string needsWhat)
        {
            int busy = 0;
            string firstBusy = "";
            foreach (SessionInfo si in res.Sessions)
            {
                if (si.State == "needs") { needs = true; if (needsWhat.Length == 0) needsWhat = si.Title; }
                else if (si.State == "working") { working = true; busy++; if (firstBusy.Length == 0) firstBusy = si.Title; }
            }
            if (needs) { res.State = "needs"; res.Detail = needsWhat; }
            else if (working) { res.State = "working"; res.Detail = busy > 1 ? busy + " sessions" : firstBusy; }
        }

        // A UI Automation request makes Chromium build its accessibility tree (MSAA alone doesn't, right after start).
        static DateTime nextPoke = DateTime.MinValue;
        static void PokeUia(IntPtr hwnd)
        {
            if (DateTime.Now < nextPoke) return;
            nextPoke = DateTime.Now.AddSeconds(10);
            try
            {
                AutomationElement.FromHandle(hwnd).FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink));
                Log.Write("scan: asked Claude's window to show its contents");
            }
            catch { }
        }

        // Opens a session in Claude by invoking its sidebar row (the same as clicking it).
        // Retries for up to 3 seconds: right after the window is restored or brought to the front, Claude's
        // session list can take a moment to be readable. A collapsed sidebar is opened first.
        public static void OpenSession(IntPtr hwnd, string row, string title)
        {
            // Fast paths first: the remembered rows, then one MSAA search. UI Automation (below) can take a long
            // time on a long conversation, so it's only the last resort.
            if (OpenViaCachedRows(row, title)) { Log.Write("open: opened " + Log.Name(title)); return; }
            string r0 = row, t0 = title;
            if (MsaaDefaultAction(hwnd, delegate (string n) { return n == r0 || n == t0 || n.StartsWith(t0 + " "); }, null))
            { Log.Write("open: opened " + Log.Name(title) + " (MSAA search)"); return; }
            DateTime until = DateTime.Now.AddSeconds(3);
            bool triedSidebar = false;
            int links = 0;
            while (true)
            {
                try
                {
                    AutomationElement root = AutomationElement.FromHandle(hwnd);
                    AutomationElementCollection all = root.FindAll(TreeScope.Descendants, new OrCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink),
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)));
                    AutomationElement best = null, showSidebar = null;
                    links = 0;
                    foreach (AutomationElement l in all)
                    {
                        string n = l.Current.Name ?? "";
                        if (l.Current.ControlType == ControlType.Button)
                        {
                            if (n == "Show sidebar") showSidebar = l;
                            continue;
                        }
                        links++;
                        if (n == row) { best = l; break; }
                        if (best == null && (n == title || n.StartsWith(title + " "))) best = l;   // its status may have changed since
                    }
                    object pat;
                    if (best != null && best.TryGetCurrentPattern(InvokePattern.Pattern, out pat))
                    {
                        ((InvokePattern)pat).Invoke();
                        Log.Write("open: opened " + Log.Name(title));
                        return;
                    }
                    if (showSidebar != null && !triedSidebar && showSidebar.TryGetCurrentPattern(InvokePattern.Pattern, out pat))
                    {
                        triedSidebar = true;
                        ((InvokePattern)pat).Invoke();
                        Log.Write("open: opened Claude's sidebar first");
                    }
                    else if (links == 0)
                    {
                        // UI Automation can't see Claude's window right now: do the same through MSAA.
                        string r = row, t = title;
                        if (MsaaDefaultAction(hwnd, delegate (string n) { return n == r || n == t || n.StartsWith(t + " "); }, null))
                        {
                            Log.Write("open: opened " + Log.Name(title) + " (MSAA)");
                            return;
                        }
                        if (!triedSidebar && MsaaDefaultAction(hwnd, null, "Show sidebar"))
                        {
                            triedSidebar = true;
                            Log.Write("open: opened Claude's sidebar first (MSAA)");
                        }
                    }
                }
                catch (Exception ex) { Log.Write("open: " + Log.Why(ex)); }
                if (DateTime.Now > until) break;
                Thread.Sleep(300);
            }
            Log.Write("open: couldn't find " + Log.Name(title) + " in Claude's session list (" + links + " rows)");
        }

        static int CountRows(List<Item> items) { int n = 0; foreach (Item i in items) if (i.Row) n++; return n; }

        // Sidebar session rows only: links inside the session list. (Links inside a conversation don't count,
        // so a full walk and a session-list read compare fairly.) Without a known list, every link counts.
        static int CountSessionRows(List<Item> items)
        {
            int n = 0, any = 0;
            foreach (Item i in items) { if (!i.Row) continue; any++; if (i.InList) n++; }
            return listPath != null ? n : any;
        }

        static List<Item> ReadUia(IntPtr hwnd)
        {
            List<Item> items = new List<Item>();
            try
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                CacheRequest cr = new CacheRequest();
                cr.Add(AutomationElement.NameProperty);
                cr.Add(AutomationElement.IsOffscreenProperty);
                cr.Add(AutomationElement.ControlTypeProperty);
                cr.AutomationElementMode = AutomationElementMode.None;
                AutomationElementCollection all;
                using (cr.Activate())
                {
                    all = root.FindAll(TreeScope.Descendants, new OrCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink)));
                }
                foreach (AutomationElement e in all)
                {
                    try
                    {
                        Item i = new Item();
                        i.Name = e.Cached.Name; i.Off = e.Cached.IsOffscreen; i.Row = e.Cached.ControlType == ControlType.Hyperlink;
                        items.Add(i);
                    }
                    catch { }
                }
            }
            catch { }
            return items;
        }

        // ---- MSAA ----
        const int ROLE_LINK = 0x1E, ROLE_PUSHBUTTON = 0x2B, ROLE_TEXT = 0x29, ROLE_GRAPHIC = 0x28, ROLE_EDITTEXT = 0x2A;
        const int STATE_INVISIBLE = 0x8000, STATE_OFFSCREEN = 0x10000;
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object acc);
        [DllImport("oleacc.dll")] static extern int AccessibleChildren([MarshalAs(UnmanagedType.Interface)] IAccessible acc, int start, int count,
            [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.Struct, SizeParamIndex = 2)] object[] kids, out int got);

        static IAccessible MsaaRoot(IntPtr hwnd)
        {
            Guid iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
            object o;
            if (AccessibleObjectFromWindow(hwnd, 0xFFFFFFFC, ref iid, out o) != 0) return null;   // OBJID_CLIENT
            return o as IAccessible;
        }

        // Visits every link and button; "visit" returns false to stop early.
        delegate bool MsaaVisit(IAccessible a, int role, string name, int state);
        static void MsaaWalk(IAccessible acc, int depth, ref int budget, MsaaVisit visit, ref bool stop)
        {
            if (stop || depth > 60 || budget <= 0) return;
            int count;
            try { count = acc.accChildCount; } catch { return; }
            if (count <= 0) return;
            object[] kids = new object[count];
            int got;
            try { if (AccessibleChildren(acc, 0, count, kids, out got) != 0) return; } catch { return; }
            for (int i = 0; i < got && budget > 0 && !stop; i++)
            {
                IAccessible a = kids[i] as IAccessible;
                if (a == null) continue;
                budget--;
                int role = 0;
                try { object r = a.get_accRole(0); if (r is int) role = (int)r; } catch { }
                if (role == ROLE_LINK || role == ROLE_PUSHBUTTON)
                {
                    string name = null; int state = 0;
                    try { name = a.get_accName(0); } catch { }
                    try { object st = a.get_accState(0); if (st is int) state = (int)st; } catch { }
                    if (!string.IsNullOrEmpty(name) && !visit(a, role, name, state)) { stop = true; return; }
                    if (role == ROLE_LINK) continue;   // a link's children are just its text
                }
                if (role == ROLE_TEXT || role == ROLE_GRAPHIC || role == ROLE_EDITTEXT) continue;
                MsaaWalk(a, depth + 1, ref budget, visit, ref stop);
            }
        }

        // Reads the remembered parts of the window, or walks all of it (and re-learns those parts) when it's time,
        // when nothing is remembered yet, or when the remembered list no longer holds session rows.
        static List<Item> ReadSmart(IntPtr hwnd, Settings s, out string source)
        {
            IAccessible root = null;
            try { root = MsaaRoot(hwnd); } catch { }
            if (root == null) { source = "no window access"; return new List<Item>(); }
            if (listPath != null && DateTime.Now < nextFullWalk)
            {
                // Cheapest: ask the remembered session rows for their current names (that's where "Running" shows).
                if (cachedRows != null && DateTime.Now < nextListWalk)
                {
                    List<Item> quick = ReadCachedRows();
                    if (quick != null) { source = "reading Claude's session list"; return quick; }
                }
                // Every 10 s (or when a remembered row stopped answering) read the list's layout again, to pick up
                // new, moved or removed sessions. Reuse the list object; find it from the top only if that fails.
                List<IAccessible> links = new List<IAccessible>();
                IAccessible list = cachedList ?? Navigate(root, listPath);
                List<Item> items = list != null ? WalkItems(list, 1500, links) : new List<Item>();
                if (CountSessionRows(items) == 0 && cachedList != null)
                {
                    cachedList = null;
                    links.Clear();
                    list = Navigate(root, listPath);
                    items = list != null ? WalkItems(list, 1500, links) : new List<Item>();
                }
                if (list != null && CountSessionRows(items) > 0)
                {
                    cachedList = list;
                    cachedRows = links;
                    nextListWalk = DateTime.Now.AddSeconds(10);
                    IAccessible comp = composerPath != null ? Navigate(root, composerPath) : null;
                    if (comp != null)
                    {
                        List<Item> c = WalkItems(comp, 400, null);
                        foreach (Item x in c) x.InList = false;
                        items.AddRange(c);
                    }
                    source = "reading Claude's session list";
                    return items;
                }
            }
            // No session list known (e.g. the Chat tab is showing): a full walk is slow, so at most every 3 s.
            if (listPath == null && (DateTime.Now - lastFullWalk).TotalSeconds < 3) { source = "waiting for the next full read"; return new List<Item>(); }
            lastFullWalk = DateTime.Now;
            nextFullWalk = DateTime.Now.AddSeconds(Math.Max(15, s.FullWalkSeconds));
            cachedList = null;
            cachedRows = null;
            List<Item> all = LearnAndRead(root);
            source = listPath != null ? "reading Claude's session list" : "reading Claude's whole window (no session list found)";
            return all;
        }

        static IAccessible Navigate(IAccessible root, List<int> path)
        {
            IAccessible cur = root;
            try
            {
                foreach (int idx in path)
                {
                    int count = cur.accChildCount;
                    if (idx >= count) return null;
                    object[] kids = new object[count];
                    int got;
                    if (AccessibleChildren(cur, 0, count, kids, out got) != 0 || idx >= got) return null;
                    cur = kids[idx] as IAccessible;
                    if (cur == null) return null;
                }
                return cur;
            }
            catch { return null; }
        }

        static List<Item> WalkItems(IAccessible start, int budget, List<IAccessible> links)
        {
            List<Item> items = new List<Item>();
            bool stop = false;
            MsaaWalk(start, 0, ref budget, delegate (IAccessible a, int role, string name, int state)
            {
                Item i = new Item();
                i.Name = name; i.Row = role == ROLE_LINK; i.Off = (state & (STATE_OFFSCREEN | STATE_INVISIBLE)) != 0;
                i.InList = true;   // only used for reads of the session list itself
                items.Add(i);
                if (links != null && role == ROLE_LINK) links.Add(a);
                return true;
            }, ref stop);
            return items;
        }

        // One name read per remembered row. Returns null if any row stopped answering (the list was rebuilt).
        static List<Item> ReadCachedRows()
        {
            List<Item> items = new List<Item>();
            foreach (IAccessible a in cachedRows)
            {
                string n;
                try { n = a.get_accName(0); } catch { return null; }
                if (string.IsNullOrEmpty(n)) return null;
                Item i = new Item(); i.Name = n; i.Row = true; i.InList = true;
                items.Add(i);
            }
            if (items.Count == 0) return null;
            Item marker = new Item(); marker.Name = "New session in (session list)"; marker.InList = true;   // the list is showing
            items.Add(marker);
            return items;
        }

        // Opens a session through the remembered rows: one name read per row, then a click on the match.
        public static bool OpenViaCachedRows(string row, string title)
        {
            List<IAccessible> rows = cachedRows;
            if (rows == null) return false;
            foreach (IAccessible a in rows)
            {
                try
                {
                    string n = Settings.CleanText(a.get_accName(0) ?? "", 2000).Trim();
                    if (n == row || n == title || (n != null && n.StartsWith(title + " ", StringComparison.Ordinal)))
                    {
                        a.accDoDefaultAction(0);
                        return true;
                    }
                }
                catch { return false; }
            }
            return false;
        }

        // Full walk that also remembers where things are: the session list is the closest shared parent of the
        // sidebar's "New session in ..." buttons (one per group); the message-box area is the grandparent of its
        // mic button ("Press and hold to record"), which sits next to Stop.
        static List<Item> LearnAndRead(IAccessible root)
        {
            List<Item> items = new List<Item>();
            List<List<int>> groupButtons = new List<List<int>>();
            List<int> mic = null;
            List<int> path = new List<int>();
            int budget = 6000;
            cachedHeader = null;
            LearnWalk(root, path, 0, ref budget, items, groupButtons, ref mic);
            listPath = null;
            if (groupButtons.Count >= 2)
            {
                listPath = CommonPrefix(groupButtons);
                foreach (Item i in items) i.InList = i.Path != null && StartsWith(i.Path, listPath);
            }
            composerPath = mic != null && mic.Count > 2 ? mic.GetRange(0, mic.Count - 2) : null;
            return items;
        }

        static bool StartsWith(List<int> path, List<int> prefix)
        {
            if (path.Count < prefix.Count) return false;
            for (int i = 0; i < prefix.Count; i++) if (path[i] != prefix[i]) return false;
            return true;
        }

        static void LearnWalk(IAccessible acc, List<int> path, int depth, ref int budget, List<Item> items, List<List<int>> rowButtons, ref List<int> mic)
        {
            if (depth > 60 || budget <= 0) return;
            int count;
            try { count = acc.accChildCount; } catch { return; }
            if (count <= 0) return;
            object[] kids = new object[count];
            int got;
            try { if (AccessibleChildren(acc, 0, count, kids, out got) != 0) return; } catch { return; }
            for (int i = 0; i < got && budget > 0; i++)
            {
                IAccessible a = kids[i] as IAccessible;
                if (a == null) continue;
                budget--;
                path.Add(i);
                int role = 0;
                try { object r = a.get_accRole(0); if (r is int) role = (int)r; } catch { }
                bool descend = !(role == ROLE_TEXT || role == ROLE_GRAPHIC || role == ROLE_EDITTEXT);
                if (role == ROLE_LINK || role == ROLE_PUSHBUTTON)
                {
                    string name = null; int state = 0;
                    try { name = a.get_accName(0); } catch { }
                    try { object st = a.get_accState(0); if (st is int) state = (int)st; } catch { }
                    if (!string.IsNullOrEmpty(name))
                    {
                        Item it = new Item();
                        it.Name = name; it.Row = role == ROLE_LINK; it.Off = (state & (STATE_OFFSCREEN | STATE_INVISIBLE)) != 0;
                        it.Path = new List<int>(path);
                        items.Add(it);
                        if (role == ROLE_PUSHBUTTON && name.StartsWith("New session in ", StringComparison.Ordinal)) rowButtons.Add(new List<int>(path));
                        if (role == ROLE_PUSHBUTTON && mic == null && name.IndexOf("record", StringComparison.OrdinalIgnoreCase) >= 0) mic = new List<int>(path);
                        if (role == ROLE_PUSHBUTTON && name.EndsWith(", rename session", StringComparison.Ordinal)) cachedHeader = a;
                    }
                    if (role == ROLE_LINK) descend = false;
                }
                if (descend) LearnWalk(a, path, depth + 1, ref budget, items, rowButtons, ref mic);
                path.RemoveAt(path.Count - 1);
            }
        }

        static List<int> CommonPrefix(List<List<int>> paths)
        {
            List<int> p = new List<int>(paths[0]);
            foreach (List<int> q in paths)
            {
                int n = 0;
                while (n < p.Count && n < q.Count && p[n] == q[n]) n++;
                p.RemoveRange(n, p.Count - n);
            }
            return p;
        }

        static List<Item> ReadMsaa(IntPtr hwnd)
        {
            List<Item> items = new List<Item>();
            try
            {
                IAccessible root = MsaaRoot(hwnd);
                if (root == null) return items;
                int budget = 6000; bool stop = false;
                MsaaWalk(root, 0, ref budget, delegate (IAccessible a, int role, string name, int state)
                {
                    Item i = new Item();
                    i.Name = name; i.Row = role == ROLE_LINK; i.Off = (state & (STATE_OFFSCREEN | STATE_INVISIBLE)) != 0;
                    items.Add(i);
                    return true;
                }, ref stop);
            }
            catch (Exception ex) { Log.Write("scan: MSAA read failed: " + Log.Why(ex)); }
            return items;
        }

        // Clicks a link or button through MSAA (used when UI Automation can't see Claude's window).
        static bool MsaaDefaultAction(IntPtr hwnd, Predicate<string> linkMatch, string buttonName)
        {
            try
            {
                IAccessible root = MsaaRoot(hwnd);
                if (root == null) return false;
                IAccessible hit = null;
                int budget = 6000; bool stop = false;
                MsaaWalk(root, 0, ref budget, delegate (IAccessible a, int role, string name, int state)
                {
                    if ((role == ROLE_LINK && linkMatch != null && linkMatch(name)) || (role == ROLE_PUSHBUTTON && buttonName != null && name == buttonName))
                    { hit = a; return false; }
                    return true;
                }, ref stop);
                if (hit == null) return false;
                hit.accDoDefaultAction(0);
                return true;
            }
            catch { return false; }
        }

        // Diagnostic: watch the Claude window for a while and write every button name it sees.
        public static string DiagnosticScan(Settings s, int seconds)
        {
            SortedDictionary<string, int> seen = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            SortedDictionary<string, int> interesting = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            SortedDictionary<string, int> rows = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string[] keywords = new string[] { "stop", "allow", "deny", "approve", "cancel", "permission", "respond", "generat", "thinking", "running", "waiting", "needs", "skip", "submit" };
            string windowTitle = "(none)";
            bool running = false;
            int passes = 0;
            string error = "";
            DateTime end = DateTime.Now.AddSeconds(seconds);
            while (DateTime.Now < end)
            {
                try
                {
                    WindowInfo w = FindClaude(s.ProcessNames);
                    running = running || w.Running;
                    if (w.Hwnd != IntPtr.Zero)
                    {
                        StringBuilder t = new StringBuilder(256);
                        Native.GetWindowText(w.Hwnd, t, 256);
                        windowTitle = t.ToString();
                        AutomationElement root = AutomationElement.FromHandle(w.Hwnd);
                        CacheRequest cr = new CacheRequest();
                        cr.Add(AutomationElement.NameProperty);
                        cr.Add(AutomationElement.ControlTypeProperty);
                        cr.Add(AutomationElement.IsOffscreenProperty);
                        cr.AutomationElementMode = AutomationElementMode.None;
                        AutomationElementCollection all;
                        using (cr.Activate()) { all = root.FindAll(TreeScope.Descendants, Condition.TrueCondition); }
                        // Same three facts per element, from UI Automation or, when it sees nothing, from MSAA.
                        List<string[]> elements = new List<string[]>();
                        foreach (AutomationElement e in all)
                        {
                            try
                            {
                                elements.Add(new string[] { (e.Cached.Name ?? "").Trim(),
                                    e.Cached.ControlType.ProgrammaticName.Replace("ControlType.", ""), e.Cached.IsOffscreen ? "1" : "0" });
                            }
                            catch { }
                        }
                        if (all.Count < 20)
                            foreach (Item i in ReadMsaa(w.Hwnd))
                                elements.Add(new string[] { (i.Name ?? "").Trim(), i.Row ? "Hyperlink" : "Button", i.Off ? "1" : "0" });
                        foreach (string[] el in elements)
                        {
                            string name = el[0], type = el[1]; bool off = el[2] == "1";
                            if (name.Length == 0) continue;
                            if (name.Length > 80) name = name.Substring(0, 77) + "...";
                            string key = "[" + type + "] " + name + (off ? "  (offscreen)" : "");
                            if (type == "Button")
                            {
                                int c; seen.TryGetValue(key, out c); seen[key] = c + 1;
                            }
                            if (type == "Hyperlink")
                            {
                                int c; rows.TryGetValue(name, out c); rows[name] = c + 1;
                            }
                            string lower = name.ToLowerInvariant();
                            foreach (string kw in keywords)
                            {
                                if (lower.Contains(kw)) { int c; interesting.TryGetValue(key, out c); interesting[key] = c + 1; break; }
                            }
                        }
                        passes++;
                    }
                }
                catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
                Thread.Sleep(1000);
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Claude Alert scan - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Claude desktop running: " + (running ? "yes" : "NO"));
            sb.AppendLine("Window title: " + windowTitle);
            sb.AppendLine("Passes: " + passes + " over " + seconds + "s");
            if (error.Length > 0) sb.AppendLine("Last error: " + error);
            sb.AppendLine();
            sb.AppendLine("=== Anything mentioning stop / allow / deny / approve / etc. (count = passes seen) ===");
            foreach (KeyValuePair<string, int> kv in interesting) sb.AppendLine(kv.Value.ToString().PadLeft(3) + "  " + kv.Key);
            sb.AppendLine();
            sb.AppendLine("=== Sidebar rows (session title + status) ===");
            foreach (KeyValuePair<string, int> kv in rows) sb.AppendLine(kv.Value.ToString().PadLeft(3) + "  " + kv.Key);
            sb.AppendLine();
            sb.AppendLine("=== All buttons ===");
            foreach (KeyValuePair<string, int> kv in seen) sb.AppendLine(kv.Value.ToString().PadLeft(3) + "  " + kv.Key);
            return sb.ToString();
        }
    }

    class AlertContext : ApplicationContext
    {
        NotifyIcon tray;
        Control invoker;
        System.Windows.Forms.Timer timer;
        Settings settings;
        DateTime settingsStamp = DateTime.MinValue;
        Dictionary<string, Icon> icons = new Dictionary<string, Icon>();
        string state = "off";
        DateTime workStart = DateTime.MinValue;
        DateTime overallQuietSince = DateTime.MinValue;
        DateTime lastRowsSeen = DateTime.Now;   // last time Claude's session list could be read
        bool scanning = false;
        bool diagnosing = false;
        string lastError = "";

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "ClaudeAlert";

        public AlertContext(string welcome)
        {
            bool firstRun = !File.Exists(Settings.FilePath);
            settings = Settings.Load();
            Log.HideNames = settings.HideNames;
            settingsStamp = SettingsStamp();

            invoker = new Control();
            IntPtr force = invoker.Handle;   // create the handle so BeginInvoke works

            BuildIcons();

            tray = new NotifyIcon();
            tray.Icon = icons["off"];
            tray.Text = "Claude Alert - Claude is off";
            tray.ContextMenuStrip = new ContextMenuStrip();
            // Size the menu's tick/icon column for the display scaling (it defaults to 16 px, which squeezes the
            // ticks into small boxes at 125% / 150%).
            int menuIcon = Math.Max(16, SystemInformation.SmallIconSize.Width);
            tray.ContextMenuStrip.ImageScalingSize = new Size(menuIcon, menuIcon);
            tray.ContextMenuStrip.Items.Add("Claude Alert");
            tray.ContextMenuStrip.Opening += delegate (object o, System.ComponentModel.CancelEventArgs e) { BuildMenu(); e.Cancel = false; };
            tray.MouseUp += delegate (object o, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    System.Reflection.MethodInfo mi = typeof(NotifyIcon).GetMethod("ShowContextMenu",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (mi != null) mi.Invoke(tray, null);
                }
            };
            tray.Visible = true;
            LoadPets();
            ListenForQuit();
            ListenForHello();

            // The installer normally adds the startup entry; a first run without one (e.g. /portable) adds it here.
            if (firstRun && !StartsWithWindows && Installer.IsInstalledCopy()) StartsWithWindows = true;
            if (welcome == "renamed")
                ShowWelcome("Claude Light is now Claude Alert " + Program.Version, "Same app, new name. Your pets and settings came along.");
            else if (welcome == "updated")
                ShowWelcome("Claude Alert updated to " + Program.Version, "Your pets and settings were kept.");
            else if (welcome == "reinstalled")
                ShowWelcome("Claude Alert " + Program.Version + " reinstalled", "Your pets and settings were kept.");
            else if (firstRun || welcome == "installed")
                ShowWelcome("Claude Alert is running",
                    "Each Claude session you use gets its own pet here. Yellow = working, red = needs you, green = done. Hover for the name, click to open it, right-click for options.");

            timer = new System.Windows.Forms.Timer();
            timer.Interval = settings.ScanIntervalMs;
            timer.Tick += delegate { Tick(); };
            timer.Start();

            anim = new System.Windows.Forms.Timer();
            anim.Interval = 100;
            anim.Tick += delegate { Animate(); };
            anim.Start();
        }

        // ---- Optional animations ---------------------------------------------------------------
        // Pulse while working: yellow fades bright -> dark -> bright every 3 s.
        // Blink when done: a green "done, unread" pet turns white for 0.3 s every 2.5 s, until you open the session.
        // Pulsing means something is still running: the reply itself, or agents / background jobs the session
        // started. The color says where the conversation stands: yellow replying, red waiting for you, green done.
        const int PulseFrames = 30;
        Icon[] pulse = new Icon[PulseFrames], pulseRed = new Icon[PulseFrames];
        string iconKey = "";

        string IconKey() { return settings.Colors; }

        // The pets in the chosen colors. Called at start and whenever those settings change.
        void BuildIcons()
        {
            iconKey = IconKey();
            bool hc = settings.Colors == "contrast";
            Color black = Color.Black, white = Color.White;
            Color work = PetColor("working", hc), need = PetColor("needs", hc), done = PetColor("done", hc);
            List<Icon> old = new List<Icon>(icons.Values);
            foreach (Icon i in pulse) if (i != null) old.Add(i);
            foreach (Icon i in pulseRed) if (i != null) old.Add(i);
            if (whitePet != null) old.Add(whitePet);

            Dictionary<string, Icon> ic = new Dictionary<string, Icon>();
            ic["off"] = MakePet(black, white, white);
            ic["ready"] = MakePet(done, black, black);
            ic["working"] = MakePet(work, black, black);
            ic["needs"] = MakePet(need, black, black);
            // Animation frames: each color at 30 brightness steps (one slow fade down and back up), and a white pet.
            Icon[] pw = new Icon[PulseFrames], pn = new Icon[PulseFrames];
            for (int f = 0; f < PulseFrames; f++)
            {
                double k = 0.7 + 0.3 * Math.Cos(2 * Math.PI * f / PulseFrames);   // 1.0 -> 0.4 -> 1.0 (stays visible)
                pw[f] = MakePet(Dim(work, k), black, black);
                pn[f] = MakePet(Dim(need, k), black, black);
            }
            icons = ic; pulse = pw; pulseRed = pn;
            whitePet = MakePet(white, black, black);

            if (tray != null)
            {
                foreach (SessionPet p in pets)
                    if (p.Active && p.State != "") p.Icon.Icon = p.State == "off" ? icons["off"] : IconFor(p);
                tray.Icon = icons.ContainsKey(state) ? icons[state] : icons["off"];
            }
            foreach (Icon i in old) i.Dispose();
        }

        static Color Dim(Color c, double k) { return Color.FromArgb((int)(c.R * k), (int)(c.G * k), (int)(c.B * k)); }
        Icon whitePet;
        System.Windows.Forms.Timer anim;
        int animTick = 0;
        bool animShown = false;

        Icon IconFor(SessionPet p)
        {
            string st = p.State;
            bool running = st == "working" || p.Background > 0;
            if (running && settings.PulseWorking)
            {
                Icon[] frames = st == "needs" ? pulseRed : pulse;   // green never pulses: green means absolutely done
                return frames[animTick % PulseFrames];
            }
            if ((st == "done" || st == "idle") && p.Unseen && settings.BlinkDone && animTick % 25 < 3) return whitePet;
            Icon ic;
            return icons.TryGetValue(st == "done" || st == "idle" ? "ready" : st, out ic) ? ic : icons["off"];
        }

        int clockTick = 0;
        void Animate()
        {
            clockTick++;
            DeckTick();
            // Every 30 s: refresh the "for 4 min" / "12 min ago" part of each hover text.
            if (clockTick % 300 == 0) foreach (SessionPet p in pets) if (p.Active && p.Icon.Visible) SetPetTip(p);
            // Every 10 s, if turned on: repeat the "done" chime while a finished session hasn't been looked at.
            if (clockTick % 100 == 0 && settings.ChimeNow() && settings.RepeatDoneSound)
                foreach (SessionPet p in pets)
                    if (p.Active && !Settings.InList(settings.Muted, p.Title) && p.Unseen && p.Background == 0 && (p.State == "done" || p.State == "idle")) { Chimes.SetVolume(settings.ChimeVolume); Chimes.PlayDone(); break; }
            if (clockTick % 10 == 0 && settings.SortPets) SortPetsByColor();
            bool on = settings.PulseWorking || settings.BlinkDone;
            if (!on && !animShown) return;   // nothing animating and nothing to put back
            animShown = on;
            animTick++;
            foreach (SessionPet p in pets)
            {
                if (!p.Active || !p.Icon.Visible || p.State == "" || p.State == "off") continue;
                Icon want = IconFor(p);
                if (!ReferenceEquals(p.Icon.Icon, want)) p.Icon.Icon = want;
            }
            if (tray.Visible && (state == "working" || state == "ready" || state == "needs"))
            {
                Icon want = state == "working" && settings.PulseWorking ? pulse[animTick % PulseFrames] : icons[state];
                if (!ReferenceEquals(tray.Icon, want)) tray.Icon = want;
            }
        }

        // The pet, as a pixel grid: X = body, E = eye, . = empty. Only its color changes with Claude's state.
        static readonly string[] Pet = new string[] {
            "..XXXXXXXXXX..",
            "..XXXXXXXXXX..",
            "..XXEXXXXEXX..",
            "XXXXEXXXXEXXXX",
            "XXXXXXXXXXXXXX",
            "..XXXXXXXXXX..",
            "..XXXXXXXXXX..",
            "..X.X....X.X..",
            "..X.X....X.X..",
        };

        static Icon MakePet(Color body, Color outline, Color eye)
        {
            Bitmap bmp = PetBitmap(body, outline, eye, Math.Max(16, SystemInformation.SmallIconSize.Width));
            IntPtr h = bmp.GetHicon();
            Icon icon = (Icon)Icon.FromHandle(h).Clone();
            Native.DestroyIcon(h);
            bmp.Dispose();
            return icon;
        }

        // Also used by build.ps1 to make the exe's icon.
        public static Bitmap PetBitmap(Color body, Color outline, Color eye, int size)
        {
            List<string> rows = new List<string>(Pet);
            int gw = rows[0].Length + 2, gh = rows.Count + 2;   // +1 cell of outline on each side
            // Each grid cell covers size/gw pixels, which isn't a whole number at every size (24 px = 1.5).
            // Cell edges are rounded to whole pixels, so every pixel is solid: crisp at any size.
            float s = (float)size / gw;
            float ox = 0f, oy = (size - gh * s) / 2f;

            char[,] cell = new char[gw, gh];
            for (int y = 0; y < rows.Count; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    cell[x + 1, y + 1] = rows[y][x];

            Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (SolidBrush bb = new SolidBrush(body))
            using (SolidBrush ob = new SolidBrush(outline))
            using (SolidBrush eb = new SolidBrush(eye))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.None;
                for (int y = 0; y < gh; y++)
                    for (int x = 0; x < gw; x++)
                    {
                        char c = cell[x, y];
                        SolidBrush b = null;
                        if (c == 'X') b = bb;
                        else if (c == 'E') b = eb;
                        else
                        {
                            // Outline: any empty cell touching the body (including diagonals).
                            for (int dy = -1; dy <= 1 && b == null; dy++)
                                for (int dx = -1; dx <= 1 && b == null; dx++)
                                {
                                    int nx = x + dx, ny = y + dy;
                                    if (nx >= 0 && ny >= 0 && nx < gw && ny < gh && (cell[nx, ny] == 'X' || cell[nx, ny] == 'E')) b = ob;
                                }
                        }
                        if (b != null)
                        {
                            int x0 = (int)Math.Round(ox + x * s), x1 = (int)Math.Round(ox + (x + 1) * s);
                            int y0 = (int)Math.Round(oy + y * s), y1 = (int)Math.Round(oy + (y + 1) * s);
                            g.FillRectangle(b, x0, y0, x1 - x0, y1 - y0);
                        }
                    }
            }
            return bmp;
        }

        // ---- Decks (optional) ------------------------------------------------------------------
        // With the Claude Alert plugin for a deck installed (see the decks folder), the pets also show on the deck's keys. The two
        // only share files in Claude Alert's own folder: deck.json (the pets, written when something changes) and
        // deck-open.txt (the session whose key was pressed). Without the plugin, neither is written or read.
        bool deckOn = false;
        string deckLast = "";
        static string DeckFile { get { return Path.Combine(Settings.Dir, "deck.json"); } }
        static string DeckOpenFile { get { return Path.Combine(Settings.Dir, "deck-open.txt"); } }
        static readonly string[] DeckPlugins = {
            @"Ulanzi\UlanziDeck\Plugins\com.ulanzi.claudealert.ulanziPlugin",
            @"Elgato\StreamDeck\Plugins\com.retch.claudealert.sdPlugin",
            @"HotSpot\StreamDock\plugins\com.retch.claudealert.sdPlugin",   // Mirabox, Ajazz, Fifine
            @"opendeck\plugins\com.retch.claudealert.sdPlugin" };
        static bool HasDeckPlugin(string appData)
        {
            foreach (string p in DeckPlugins) if (Directory.Exists(Path.Combine(appData, p))) return true;
            return false;
        }

        void DeckTick()
        {
            if (clockTick % 100 == 1) deckOn = HasDeckPlugin(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            if (!deckOn) return;
            if (clockTick % 5 == 0) WriteDeck(false);
            try
            {
                if (!File.Exists(DeckOpenFile)) return;
                bool fresh = (DateTime.UtcNow - File.GetLastWriteTimeUtc(DeckOpenFile)).TotalSeconds < 10;
                string title = (SafeFile.ReadSmall(DeckOpenFile, 4096) ?? "").Trim();
                File.Delete(DeckOpenFile);
                if (!fresh) return;
                foreach (SessionPet p in pets)
                    if (p.Active && p.Title == title)
                    {
                        Log.Write("deck: key pressed");
                        // Windows only lets the program that got the last input bring a window forward. The key press
                        // went to the deck, so send an empty mouse event (it moves and clicks nothing) first.
                        Native.mouse_event(0x0001, 0, 0, 0, UIntPtr.Zero);
                        OpenPet(p);
                        break;
                    }
            }
            catch (IOException) { }                   // still being written: next tick
            catch (UnauthorizedAccessException) { }
        }

        void WriteDeck(bool closing)
        {
            string json = DeckJson(closing);
            if (json == deckLast) return;
            try { SafeFile.Write(DeckFile, json); deckLast = json; }
            catch { }   // being read right now: next tick
        }

        string DeckJson(bool closing)
        {
            bool hc = settings.Colors == "contrast";
            StringBuilder sb = new StringBuilder("{\"running\":" + (closing ? "false" : "true"));
            sb.Append(",\"pid\":" + System.Diagnostics.Process.GetCurrentProcess().Id);
            sb.Append(",\"claude\":\"" + state + "\",\"contrast\":" + (hc ? "true" : "false") + ",\"pets\":[");
            // In the order they stand on the taskbar, as far as Windows will say.
            List<SessionPet> shown = new List<SessionPet>();
            Dictionary<SessionPet, int> left = new Dictionary<SessionPet, int>();
            bool placed = true;
            foreach (SessionPet p in pets)
                if (!closing && p.Active && p.Icon.Visible && p.State != "" && p.State != "off")
                {
                    shown.Add(p); left[p] = IconLeft(p.Icon);
                    if (left[p] == int.MinValue) placed = false;
                }
            if (placed) shown.Sort(delegate (SessionPet a, SessionPet b) { return left[a].CompareTo(left[b]); });
            for (int i = 0; i < shown.Count; i++)
            {
                SessionPet p = shown[i];
                bool green = p.State == "done" || p.State == "idle";
                bool busy = p.State == "working" || p.Background > 0;
                // What IconFor draws: red or yellow while something runs, pulsing if that's on.
                string color = p.State == "needs" ? "needs" : busy ? "working" : "done";
                sb.Append((i > 0 ? "," : "") + "{\"title\":" + JsonText(p.Title) + ",\"name\":" + JsonText(ShortTitle(p.Title)));
                bool pulsing = busy && settings.PulseWorking, blinking = green && !busy && p.Unseen && settings.BlinkDone;
                sb.Append(",\"color\":\"" + color + "\",\"pulse\":" + (pulsing ? "true" : "false") + ",\"blink\":" + (blinking ? "true" : "false"));
                sb.Append(",\"frames\":" + DeckFrames(ShortTitle(p.Title), color, pulsing, blinking, hc) + "}");
            }
            return sb.Append("]}").ToString();
        }

        // The pictures for one key, as a JSON list of base64 PNGs. Pulsing: 7 brightness steps, bright to dark (the
        // plugin plays them there and back). Otherwise one picture, plus the white one if it blinks.
        Dictionary<string, string> deckFrames = new Dictionary<string, string>();
        string DeckFrames(string name, string color, bool pulsing, bool blinking, bool hc)
        {
            string key = color + (pulsing ? "P" : "") + (blinking ? "B" : "") + (hc ? "C" : "") + "|" + name, got;
            if (deckFrames.TryGetValue(key, out got)) return got;
            if (deckFrames.Count > 100) deckFrames.Clear();
            Color c = PetColor(color, hc);
            List<string> pics = new List<string>();
            if (pulsing) for (int i = 0; i < 7; i++) pics.Add(KeyPng(name, Dim(c, 0.7 + 0.3 * Math.Cos(Math.PI * i / 6))));
            else pics.Add(KeyPng(name, c));
            if (blinking) pics.Add(KeyPng(name, Color.White));
            return deckFrames[key] = "[\"" + string.Join("\",\"", pics.ToArray()) + "\"]";
        }

        static Color PetColor(string color, bool hc)
        {
            if (color == "working") return Color.FromArgb(255, 210, 0);
            if (color == "needs") return hc ? Color.FromArgb(214, 64, 204) : Color.FromArgb(232, 52, 52);
            return hc ? Color.FromArgb(52, 120, 246) : Color.FromArgb(70, 196, 96);
        }

        static string KeyPng(string name, Color body)
        {
            using (Bitmap b = KeyBitmap(name, body, Color.Black))
            using (MemoryStream m = new MemoryStream())
            {
                b.Save(m, System.Drawing.Imaging.ImageFormat.Png);
                return Convert.ToBase64String(m.ToArray());
            }
        }

        // One deck key, 196 x 196: the pet with the project's name under it. "Name (GBA) - V1.0 Release" shows as "Name".
        public static Bitmap KeyBitmap(string name, Color body, Color eye)
        {
            name = ProjectName(name);
            Bitmap bmp = new Bitmap(196, 196, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(31, 30, 29));
                using (Bitmap pet = PetBitmap(body, eye == Color.White ? Color.White : Color.Black, eye, 144))
                    g.DrawImage(pet, new Rectangle(26, name.Length > 0 ? -12 : 26, 144, 144));   // the pet sits in the middle of its square
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using (StringFormat sf = new StringFormat())
                using (SolidBrush br = new SolidBrush(Color.FromArgb(240, 238, 230)))
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    RectangleF box = new RectangleF(4, 114, 188, 78);
                    for (float size = 32; ; size -= 2)
                        using (Font font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            // The biggest size where the name fits in two lines without splitting a word.
                            bool fits = g.MeasureString(name, font, new SizeF(box.Width, 1000), sf).Height <= box.Height;
                            foreach (string w in name.Split(' ')) if (g.MeasureString(w, font).Width > box.Width) fits = false;
                            if (!fits && size > 22) continue;
                            g.DrawString(name, font, br, box, sf);
                            break;
                        }
                }
            }
            return bmp;
        }

        public static string JsonText(string s)
        {
            StringBuilder sb = new StringBuilder("\"");
            foreach (char c in s)
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 32) sb.Append("\\u" + ((int)c).ToString("x4"));
                else sb.Append(c);
            return sb.Append("\"").ToString();
        }

        // Windows strips "&" from tray tooltips twice ("&" vanishes, "&&" shows an underline);
        // "&&&" is what comes out as one "&" (checked on the real Windows 10 tray). Keeps within the 63-char limit.
        public static string TrayText(string s)
        {
            if (s.Length > 63) s = s.Substring(0, 60) + "...";
            string e = s.Replace("&", "&&&");
            while (e.Length > 63 && s.Length > 4) { s = s.Substring(0, s.Length - 4) + "..."; e = s.Replace("&", "&&&"); }
            return e;
        }

        DateTime SettingsStamp()
        {
            try { return File.Exists(Settings.FilePath) ? File.GetLastWriteTimeUtc(Settings.FilePath) : DateTime.MinValue; }
            catch { return DateTime.MinValue; }
        }

        void Tick()
        {
            DateTime stamp = SettingsStamp();
            if (stamp != settingsStamp)
            {
                settingsStamp = stamp;
                settings = Settings.Load();
                Log.HideNames = settings.HideNames;
                timer.Interval = settings.ScanIntervalMs;
                if (IconKey() != iconKey) BuildIcons();
            }
            if (++versionTick % 30 == 1) CheckClaudeVersion();   // about once a minute
            if (scanning) return;
            scanning = true;
            Settings s = settings;
            List<string> known = new List<string>();
            foreach (SessionPet p in pets) if (p.Active) known.Add(p.Title);
            Scanner.KnownTitles = known.ToArray();
            ThreadPool.QueueUserWorkItem(delegate
            {
                ScanResult r = null;
                string err = "";
                try { r = Scanner.Scan(s); }
                catch (Exception ex) { err = ex.GetType().Name + ": " + ex.Message; }
                try
                {
                    invoker.BeginInvoke((MethodInvoker)delegate
                    {
                        scanning = false;
                        lastError = err;
                        if (r != null) Apply(r);
                    });
                }
                catch { scanning = false; }
            });
        }

        void Apply(ScanResult r)
        {
            string next = r.State;
            if (next == "waking") return;   // keep the current color while Claude's tree is being built
            if (next == "off") SetPetsOff();
            else if (r.SawRows || r.LogsOnly) { UpdatePets(r); if (r.SawRows) lastRowsSeen = DateTime.Now; }
            // With the session list in view (or the logs to go by), the session pets give the alerts (naming the session).
            bool petsAlert = settings.SessionPets && (r.SawRows || r.LogsOnly);

            // The overall pet settles the same way as the session pets before turning green.
            if (next == "ready" && (state == "working" || state == "needs"))
            {
                if (overallQuietSince == DateTime.MinValue) overallQuietSince = DateTime.Now;
                if ((DateTime.Now - overallQuietSince).TotalSeconds < settings.GreenAfterSeconds) return;
            }
            overallQuietSince = DateTime.MinValue;

            if (next == state) { SetTip(next, r.Detail); return; }
            string prev = state;
            state = next;
            bool alertOk = (!settings.OnlyWhenUnfocused || !r.Foreground) && !petsAlert;

            if (next == "working" && (prev == "ready" || prev == "off")) workStart = DateTime.Now;
            if (next == "needs" && alertOk)
                Alert("Claude needs you", "Claude is waiting for your approval" + (r.Detail.Length > 0 ? " (" + r.Detail + ")" : "") + ".", true);
            if (next == "ready" && prev == "working" && alertOk && workStart != DateTime.MinValue)
            {
                double secs = (DateTime.Now - workStart).TotalSeconds;
                if (secs >= settings.MinSecondsForDonePopup)
                    Alert("Claude is done", "Claude finished replying" + (secs >= 60 ? " after " + (int)(secs / 60) + "m " + (int)(secs % 60) + "s" : "") + ".", false);
            }
            if (next != "working" && next != "needs") workStart = DateTime.MinValue;

            tray.Icon = icons[next];
            SetTip(next, r.Detail);
        }

        // ---- One pet per session -------------------------------------------------------------
        // Each Code session whose sidebar row says Running / Awaiting input / Unread response gets
        // its own pet. Pets are reused in creation order and only hidden, never removed, so each
        // slot keeps the same tray id and Windows remembers where you placed it.
        class SessionPet
        {
            public NotifyIcon Icon;
            public bool Active;
            public string Title = "", Row = "", State = "";
            public int Misses;
            public DateTime WorkStart = DateTime.MinValue;
            public DateTime QuietSince = DateTime.MinValue;   // when it first looked done, while still yellow or red
            public bool Unseen;   // finished and not looked at yet: blinks (if on) until you click it or open the session
            public int Background;   // agents / background commands still running for this session
            public DateTime Since = DateTime.Now;            // when its color last changed (for "for 4 min" / "12 min ago")
            public DateTime NeedsLeft = DateTime.MinValue;   // when it last stopped being red
        }
        List<SessionPet> pets = new List<SessionPet>();
        SessionPet menuPet;                                                       // the pet whose menu is opening
        Dictionary<string, string> closedPets = new Dictionary<string, string>();  // title -> its state when you closed it
        Dictionary<string, DateTime> renamedAway = new Dictionary<string, DateTime>();  // old title -> when the session was renamed
        IntPtr claudeHwnd = IntPtr.Zero;

        // Going from working / needs-you to done / idle waits for GreenAfterSeconds of quiet: sessions often pause
        // between turns while their helpers keep going. Everything else changes at once.
        static bool Calming(SessionPet p, string next)
        {
            return (p.State == "working" || p.State == "needs") && (next == "done" || next == "idle");
        }
        bool Settled(SessionPet p)
        {
            if (p.QuietSince == DateTime.MinValue) p.QuietSince = DateTime.Now;
            if ((DateTime.Now - p.QuietSince).TotalSeconds < settings.GreenAfterSeconds) return false;
            p.QuietSince = DateTime.MinValue;
            return true;
        }

        void UpdatePets(ScanResult r)
        {
            claudeHwnd = r.Hwnd;
            if (!settings.SessionPets) { HideAllPets(); return; }
            bool alertOk = !settings.OnlyWhenUnfocused || !r.Foreground;
            Dictionary<string, SessionInfo> now = new Dictionary<string, SessionInfo>();
            foreach (SessionInfo si in r.Sessions) now[si.Title] = si;
            bool changed = false;
            // A renamed session keeps its pet (and its place on the taskbar) under the new name.
            if (r.Renames != null)
                foreach (KeyValuePair<string, string> rn in r.Renames)
                    foreach (SessionPet p in pets)
                        if (p.Title == rn.Key)
                        {
                            Log.Write("pet: " + Log.Name(rn.Key) + " renamed to " + Log.Name(rn.Value));
                            p.Title = rn.Value; p.Misses = 0; changed = true;
                            renamedAway[rn.Key] = DateTime.Now; renamedAway.Remove(rn.Value);
                            if (Settings.InList(settings.Muted, rn.Key) || Settings.InList(settings.Kept, rn.Key))
                            {
                                settings.Muted = Settings.Renamed(settings.Muted, rn.Key, rn.Value);
                                settings.Kept = Settings.Renamed(settings.Kept, rn.Key, rn.Value);
                                SaveSettings();
                            }
                            if (p.Active) SetPetTip(p);
                        }
            // Never two pets for one session: Claude's sidebar can show a new name before the log reports the
            // rename, so a pet under the new name may already exist. Keep the first, drop the rest.
            HashSet<string> seenTitles = new HashSet<string>();
            foreach (SessionPet p in pets)
            {
                if (!p.Active) continue;
                if (seenTitles.Add(p.Title)) continue;
                Log.Write("pet: duplicate " + Log.Name(p.Title) + " removed");
                p.Active = false; p.State = ""; p.Unseen = false; p.Icon.Visible = false; changed = true;
            }
            foreach (SessionPet p in pets)
                if (p.Active && p.State == "off") { p.State = ""; p.Misses = 1; p.Icon.Visible = true; }   // Claude is back
            UpdateMainVisible();

            foreach (SessionPet p in pets)
            {
                if (!p.Active) continue;
                SessionInfo si;
                if (now.TryGetValue(p.Title, out si))
                {
                    now.Remove(p.Title);
                    p.Misses = 0;
                    if (!r.LogsOnly) p.Row = si.Row;
                    if (si.State == p.State) p.QuietSince = DateTime.MinValue;
                    else if (Calming(p, si.State)) { if (Settled(p)) SetPetState(p, si.State, alertOk); }
                    else { p.QuietSince = DateTime.MinValue; SetPetState(p, si.State, alertOk); }
                    if (p.Background != si.Background) { p.Background = si.Background; SetPetTip(p); }
                }
                else if (r.LogsOnly)
                {
                    // Only the logs to go by: no news about this session, so leave its pet as it is.
                }
                else
                {
                    ++p.Misses;
                    if (RowExists(r, p.Title))
                    {
                        // The row has no status any more: it finished while you were looking at it, or you read it.
                        // Keep the pet, green, until the session runs again. (The row is there, so this isn't a
                        // half-finished read; act on it at once.)
                        p.Misses = 0;
                        if (p.Background != 0) { p.Background = 0; SetPetTip(p); }   // no news of running jobs either
                        if (p.State != "idle" && (!Calming(p, "idle") || Settled(p)))
                        {
                            if (p.State == "working") PetAlertDone(p, alertOk);
                            SetPetState(p, "idle", false);
                        }
                    }
                    else if (p.Misses >= 3)
                    {
                        // The session left the sidebar (archived, deleted or renamed).
                        p.Active = false;
                        p.Icon.Visible = false;
                        changed = true;
                    }
                }
            }
            // A renamed session shows its new name in the sidebar about one scan before its log says so. While a
            // pet's row has just gone, wait with new pets: this may be that one under its new name. (Three scans
            // at most: then the old pet is removed.)
            bool rowGone = false;
            if (!r.LogsOnly) foreach (SessionPet p in pets) if (p.Active && p.Misses > 0) rowGone = true;
            foreach (SessionInfo si in now.Values)
            {
                if (rowGone) break;
                // A pet you closed stays closed until its session changes state (e.g. starts working again).
                string closedAt;
                if (closedPets.TryGetValue(si.Title, out closedAt))
                {
                    if (closedAt == si.State) continue;
                    closedPets.Remove(si.Title);
                }
                // Just renamed: Claude's sidebar can show the old name for a while; that's the same session, not a new one.
                DateTime renamedAt;
                if (renamedAway.TryGetValue(si.Title, out renamedAt) && (DateTime.Now - renamedAt).TotalMinutes < 10) continue;
                // Same session back again: reuse the slot it had, so its pet sits in the same spot on the taskbar.
                SessionPet p = null;
                foreach (SessionPet q in pets) if (!q.Active && q.Title == si.Title) { p = q; break; }
                if (p == null) foreach (SessionPet q in pets) if (!q.Active) { p = q; break; }
                if (p == null) { if (pets.Count >= MaxPets) break; p = NewPet(); }
                p.Active = true; p.Misses = 0;
                p.Title = si.Title; p.Row = si.Row; p.State = "";
                SetPetState(p, si.State, alertOk && si.State == "needs");
                p.Icon.Visible = true;
                changed = true;
            }
            // Like "unread": a finished session's pet blinks until you look at it, meaning Claude is the active
            // window and that session is the one on screen. (Clicking the pet also counts.)
            if (r.Foreground && r.OpenTitle != null)
                foreach (SessionPet p in pets)
                    if (p.Active && p.Unseen && p.Title == r.OpenTitle && (p.State == "done" || p.State == "idle")) MarkSeen(p);
            if (changed) SavePets();
        }

        // The pet list is kept in pets.txt (one session title per line) so the pets come back after a restart.
        static string PetsFile { get { return Path.Combine(Settings.Dir, "pets.txt"); } }

        // The overall pet only shows when asked for, or when there are no session pets (so the menu stays reachable).
        void UpdateMainVisible()
        {
            bool anyPet = false;
            foreach (SessionPet p in pets) if (p.Active && p.Icon.Visible) anyPet = true;
            bool show = settings.MainPet || !settings.SessionPets || !anyPet || DateTime.Now < keepMainUntil;
            if (tray.Visible != show) tray.Visible = show;
        }

        // Balloons need a visible icon to come from.
        NotifyIcon BalloonIcon()
        {
            if (tray.Visible) return tray;
            foreach (SessionPet p in pets) if (p.Active && p.Icon.Visible) return p.Icon;
            return tray;
        }

        const int MaxPets = 100;   // no broken file or log can fill the taskbar with thousands

        void SavePets()
        {
            UpdateMainVisible();
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                StringBuilder sb = new StringBuilder();
                foreach (SessionPet p in pets) if (p.Active) sb.AppendLine(p.Title);
                SafeFile.Write(PetsFile, sb.ToString());
            }
            catch { }
        }

        void LoadPets()
        {
            try
            {
                if (!settings.SessionPets || !File.Exists(PetsFile)) return;
                foreach (string raw in (SafeFile.ReadSmall(PetsFile, 256 * 1024) ?? "").Split('\n'))
                {
                    if (pets.Count >= MaxPets) break;
                    string t = Settings.CleanName(raw);
                    if (t.Length == 0) continue;
                    bool dup = false;
                    foreach (SessionPet q in pets) if (q.Title == t) dup = true;
                    if (dup) continue;
                    SessionPet p = NewPet();
                    p.Active = true; p.Title = t; p.Row = t; p.State = "";
                    SetPetState(p, "off", false);   // hidden until Claude is seen running
                    p.Icon.Visible = false;
                }
            }
            catch { }
            UpdateMainVisible();
        }

        // Claude closed: the session pets step aside (remembered, not removed) and one black pet shows instead.
        void SetPetsOff()
        {
            foreach (SessionPet p in pets)
                if (p.Active && p.State != "off") { SetPetState(p, "off", false); p.Icon.Visible = false; }
            UpdateMainVisible();
        }

        static bool RowExists(ScanResult r, string title)
        {
            foreach (string n in r.RowNames)
                if (n == title || n.StartsWith(title + " ")) return true;
            return false;
        }

        void ClearStandbyPets()
        {
            foreach (SessionPet p in pets)
                if (p.Active && (p.State == "idle" || p.State == "done") && !Settings.InList(settings.Kept, p.Title)) { p.Active = false; p.State = ""; p.Icon.Visible = false; }
            SavePets();
        }

        SessionPet NewPet()
        {
            SessionPet p = new SessionPet();
            p.Icon = new NotifyIcon();
            p.Icon.ContextMenuStrip = tray.ContextMenuStrip;
            // Sorting swaps icons between pets, so each handler looks up the pet its icon belongs to right now.
            p.Icon.MouseDown += delegate (object o, MouseEventArgs e) { if (e.Button == MouseButtons.Right) menuPet = PetOf(o); };
            p.Icon.MouseClick += delegate (object o, MouseEventArgs e) { SessionPet q = PetOf(o); if (e.Button == MouseButtons.Left && q != null) OpenPet(q); };
            p.Icon.BalloonTipClicked += delegate (object o, EventArgs e) { SessionPet q = PetOf(o); if (q != null) OpenPet(q); };
            pets.Add(p);
            return p;
        }

        SessionPet PetOf(object icon)
        {
            foreach (SessionPet q in pets) if (ReferenceEquals(q.Icon, icon)) return q;
            return null;
        }

        static int ColorRank(string st) { return st == "needs" ? 0 : st == "working" ? 1 : 2; }

        // Where Windows shows this icon on screen (left edge), or int.MinValue if it can't say.
        static readonly FieldInfo niWindow = typeof(NotifyIcon).GetField("window", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo niId = typeof(NotifyIcon).GetField("id", BindingFlags.NonPublic | BindingFlags.Instance);
        static int IconLeft(NotifyIcon ni)
        {
            try
            {
                NativeWindow w = niWindow.GetValue(ni) as NativeWindow;
                if (w == null || w.Handle == IntPtr.Zero) return int.MinValue;
                Native.NOTIFYICONIDENTIFIER id = new Native.NOTIFYICONIDENTIFIER();
                id.cbSize = (uint)Marshal.SizeOf(typeof(Native.NOTIFYICONIDENTIFIER));
                id.hWnd = w.Handle;
                id.uID = (uint)(int)niId.GetValue(ni);
                Native.RECT r;
                if (Native.Shell_NotifyIconGetRect(ref id, out r) != 0 || r.Right <= r.Left) return int.MinValue;
                return r.Left;
            }
            catch { return int.MinValue; }
        }

        // Sort by color: red, then yellow, then green, left to right. Windows remembers where each tray icon
        // sits and won't move it, so the icons stay put and the pets trade icons instead (same color keeps its order).
        void SortPetsByColor()
        {
            List<SessionPet> shown = new List<SessionPet>();
            foreach (SessionPet p in pets) if (p.Active && p.Icon.Visible && p.State != "" && p.State != "off") shown.Add(p);
            if (shown.Count < 2) return;
            Dictionary<NotifyIcon, int> left = new Dictionary<NotifyIcon, int>();
            foreach (SessionPet p in shown)
            {
                int x = IconLeft(p.Icon);
                if (x == int.MinValue) return;   // can't see where an icon is (e.g. behind the ^ arrow): leave them
                left[p.Icon] = x;
            }
            List<NotifyIcon> slots = new List<NotifyIcon>();
            foreach (SessionPet p in shown) slots.Add(p.Icon);
            slots.Sort(delegate (NotifyIcon a, NotifyIcon b) { return left[a].CompareTo(left[b]); });
            List<SessionPet> want = new List<SessionPet>(shown);
            want.Sort(delegate (SessionPet a, SessionPet b)
            {
                int c = ColorRank(a.State).CompareTo(ColorRank(b.State));
                return c != 0 ? c : left[a.Icon].CompareTo(left[b.Icon]);
            });
            bool same = true;
            for (int i = 0; i < want.Count; i++) if (!ReferenceEquals(want[i].Icon, slots[i])) same = false;
            if (same) return;
            for (int i = 0; i < want.Count; i++)
            {
                SessionPet p = want[i];
                p.Icon = slots[i];
                p.Icon.Icon = IconFor(p);
                SetPetTip(p);
            }
        }

        void SetPetState(SessionPet p, string st, bool alertOk)
        {
            string prev = p.State;
            p.State = st;
            if (st != prev) { Log.Write("pet: " + Log.Name(p.Title) + " " + (prev.Length > 0 ? prev : "new") + " -> " + st); p.Since = DateTime.Now; }
            if (st == "working" && prev != "working") p.WorkStart = DateTime.Now;
            if (prev == "needs" && st != "needs") p.NeedsLeft = DateTime.Now;
            // Back to red within a minute (it was answering its agents, say): the same question, so no second alert.
            if (st == "needs" && prev != "needs" && alertOk && (DateTime.Now - p.NeedsLeft).TotalSeconds > 60)
                PetAlert(p, ShortTitle(p.Title) + " needs you", "It's waiting for your answer or approval. Click to open it.", true);
            if ((st == "done" || st == "idle") && prev == "working") PetAlertDone(p, alertOk);   // the logs say "idle" when a reply ends
            // Finished (even while you were looking at it in Claude, which never marks it unread): new until you
            // click its pet, open it in Claude, or it starts again. Claude's own "unread" counts too.
            if ((st == "done" || st == "idle") && (prev == "working" || prev == "needs")) p.Unseen = true;
            else if (st == "done" && prev == "") p.Unseen = true;
            else if (st == "working" || st == "needs" || (st == "idle" && prev == "done")) p.Unseen = false;
            p.Icon.Icon = icons[st == "done" || st == "idle" ? "ready" : st];
            SetPetTip(p);
        }

        string StateLabel(SessionPet p)
        {
            string st = p.State;
            string label = st == "working" ? "working" : st == "needs" ? "needs you" : st == "off" ? "Claude is closed" : p.Unseen ? "done, new" : "done";
            if (p.Background > 0 && st != "off") label += ", " + p.Background + " running";
            if (st != "off")
            {
                TimeSpan t = DateTime.Now - p.Since;
                string span = t.TotalMinutes < 1 ? "" : t.TotalHours < 1 ? (int)t.TotalMinutes + " min" : (int)t.TotalHours + " h " + t.Minutes + " min";
                if (span.Length > 0) label += st == "done" || st == "idle" ? " " + span + " ago" : " for " + span;
            }
            if (Settings.InList(settings.Muted, p.Title)) label += ", muted";
            return label;
        }

        void SetPetTip(SessionPet p)
        {
            string label = StateLabel(p);
            string tip = ShortTitle(p.Title) + ": " + label;
            if (tip.Length > 63) tip = ShortTitle(p.Title).Substring(0, Math.Max(0, 60 - label.Length - 2)) + "...: " + label;
            p.Icon.Text = TrayText(tip);
        }

        void MarkSeen(SessionPet p)
        {
            if (!p.Unseen) return;
            p.Unseen = false;
            SetPetTip(p);
        }

        void PetAlertDone(SessionPet p, bool alertOk)
        {
            if (!alertOk || p.WorkStart == DateTime.MinValue) return;
            double secs = (DateTime.Now - p.WorkStart).TotalSeconds;
            p.WorkStart = DateTime.MinValue;
            if (secs < settings.MinSecondsForDonePopup) return;
            PetAlert(p, ShortTitle(p.Title) + " is done",
                "Claude finished" + (secs >= 60 ? " after " + (int)(secs / 60) + "m " + (int)(secs % 60) + "s" : "") + ". Click to open it.", false);
        }

        void PetAlert(SessionPet p, string title, string text, bool urgent)
        {
            if (title.Length > 63) title = title.Substring(0, 60) + "...";
            if (Settings.InList(settings.Muted, p.Title)) { Log.Write("alert: " + Log.Name(p.Title) + " is muted"); return; }
            Sound(ProjectName(p.Title) + (urgent ? " needs you" : " is done"), urgent);
            if (settings.Popups)
            {
                // Windows shows a balloon from the icon that raised it; a hidden pet can't, so use the main one.
                NotifyIcon from = p.Icon.Visible ? p.Icon : BalloonIcon();
                Balloon.Show(from, title, text, urgent);
            }
        }

        // The chime, then the voice, whichever are on.
        void Sound(string say, bool urgent)
        {
            bool chime = settings.ChimeNow() && settings.ChimeVolume > 0;
            if (chime) { Chimes.SetVolume(settings.ChimeVolume); if (urgent) Chimes.PlayNeeds(); else Chimes.PlayDone(); }
            if (settings.SpeakNow()) Speech.Say(say, settings.Voice, settings.VoiceVolume, chime ? 700 : 0, false);
        }

        // "[Complete] Name (GBA) - V1.0 Release" -> "Name", for the voice and the deck keys.
        public static string ProjectName(string title)
        {
            string name = ShortTitle(title);
            int dash = name.IndexOf(" - ");
            if (dash > 2) name = name.Substring(0, dash);
            int par = name.LastIndexOf(" (");
            if (par > 2 && name.EndsWith(")")) name = name.Substring(0, par);
            return name;
        }

        // Session titles start with a label like "[In Progress] ": drop it to keep tooltips short.
        static string ShortTitle(string t)
        {
            if (t.StartsWith("["))
            {
                int i = t.IndexOf("] ");
                if (i > 0 && i < 20) return t.Substring(i + 2);
            }
            return t;
        }

        void OpenPet(SessionPet p)
        {
            IntPtr h = Scanner.FindClaude(settings.ProcessNames).Hwnd;
            if (h == IntPtr.Zero) h = claudeHwnd;
            Log.Write("click: " + Log.Name(p.Title) + " (" + p.State + ")");
            MarkSeen(p);
            if (h == IntPtr.Zero) { Log.Write("open: no Claude window found"); return; }
            if (Native.IsIconic(h)) Native.ShowWindow(h, 9);   // SW_RESTORE
            Native.SetForegroundWindow(h);
            string row = p.Row, title = p.Title;
            ThreadPool.QueueUserWorkItem(delegate { Scanner.OpenSession(h, row, title); });
        }

        void HideAllPets()
        {
            foreach (SessionPet p in pets) { p.Active = false; p.State = ""; p.Icon.Visible = false; }
            UpdateMainVisible();
        }

        // Tray tooltips are limited to 63 characters.
        void SetTip(string st, string detail)
        {
            string label = st == "off" ? "Claude is closed" : st == "ready" ? "Claude is ready" : st == "working" ? "Claude is working" : "Claude needs you";
            string tip = label + (detail != null && detail.Length > 0 ? ": " + detail : "");
            tip = TrayText(tip);
            if (tray.Text != tip) tray.Text = tip;
        }

        void Alert(string title, string text, bool urgent)
        {
            Sound(title, urgent);
            if (settings.Popups) Balloon.Show(BalloonIcon(), title, text, urgent);
        }

        bool StartsWithWindows
        {
            get
            {
                try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) { return k != null && k.GetValue(RunName) != null; } }
                catch { return false; }
            }
            set
            {
                // On a background thread: security software can hold this write for a while, and the pets
                // and menu must keep working meanwhile.
                bool on = value;
                string exe = Application.ExecutablePath;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                        {
                            if (on) k.SetValue(RunName, "\"" + exe + "\"");
                            else k.DeleteValue(RunName, false);
                        }
                        Log.Write("startup: " + (on ? "on" : "off"));
                    }
                    catch (Exception ex) { Log.Write("startup: couldn't change it: " + Log.Why(ex)); }
                });
            }
        }

        ToolStripMenuItem Check(string text, bool on, EventHandler click)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text);
            i.Checked = on;
            i.Click += click;
            return i;
        }

        void BuildMenu()
        {
            ContextMenuStrip m = tray.ContextMenuStrip;
            foreach (ToolStripItem it in m.Items) if (it.Image != null) { Image im = it.Image; it.Image = null; im.Dispose(); }
            m.Items.Clear();
            ToolStripMenuItem title = new ToolStripMenuItem("Claude Alert " + Program.Version + " (unofficial)");
            title.Font = new Font(title.Font, FontStyle.Bold);
            title.Enabled = false;
            m.Items.Add(title);
            int busy = 0, waiting = 0, done = 0, removable = 0;
            foreach (SessionPet p in pets)
            {
                if (!p.Active) continue;
                if (p.State == "working") busy++;
                else if (p.State == "needs") waiting++;
                else if (p.State == "done" || p.State == "idle") { done++; if (!Settings.InList(settings.Kept, p.Title)) removable++; }
            }
            string label;
            if (state == "off") label = "Claude is closed";
            else if (busy + waiting + done > 0)
                label = busy + " working, " + waiting + " waiting for you, " + done + " done";
            else label = state == "ready" ? "Claude is ready" : state == "working" ? "Claude is working..." : state == "needs" ? "Claude needs you" : "Starting...";
            ToolStripMenuItem head = new ToolStripMenuItem(label);
            head.Image = icons[icons.ContainsKey(state) ? state : "off"].ToBitmap();
            head.Enabled = false;
            m.Items.Add(head);
            double unseen = (DateTime.Now - lastRowsSeen).TotalSeconds;
            if (ClaudeUpdateTrouble())
            {
                ToolStripMenuItem upd = new ToolStripMenuItem("Claude was updated, and its session list can't be read since");
                upd.Enabled = false;
                m.Items.Add(upd);
                ToolStripMenuItem scanNow = new ToolStripMenuItem(diagnosing ? "Scanning... (keep Claude replying)" : "Run the troubleshooting scan (15 seconds)...");
                scanNow.Enabled = !diagnosing;
                scanNow.Click += delegate { RunDiagnostic(); };
                m.Items.Add(scanNow);
            }
            else if (state != "off" && unseen > 60)
            {
                // Honest about stale colors, e.g. while Claude shows its Chat tab or is minimized.
                ToolStripMenuItem stale = new ToolStripMenuItem("Can't see Claude's session list right now; colors are from " +
                    (unseen < 3600 ? (int)(unseen / 60) + " min ago" : "over an hour ago"));
                stale.Enabled = false;
                m.Items.Add(stale);
            }
            if (lastError.Length > 0)
            {
                ToolStripMenuItem err = new ToolStripMenuItem("Last scan error: " + (lastError.Length > 60 ? lastError.Substring(0, 60) + "..." : lastError));
                err.Enabled = false;
                m.Items.Add(err);
            }
            if (settings.InQuietHours())
            {
                ToolStripMenuItem quiet = new ToolStripMenuItem("Quiet hours: no sounds until " + settings.QuietTo);
                quiet.Enabled = false;
                m.Items.Add(quiet);
            }
            // Exit and Uninstall sit at the top, far from the cursor (the tray menu opens upward from it).
            SessionPet target = menuPet;
            menuPet = null;
            ToolStripMenuItem exit = new ToolStripMenuItem("Exit Claude Alert...");
            exit.Click += delegate
            {
                // Asked first: an accidental click would leave every pet frozen without saying so.
                if (MessageBox.Show("Exit Claude Alert?\n\nThe pets stop updating until you start it again from the Start menu.",
                    "Claude Alert", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK) Quit();
            };
            m.Items.Add(exit);
            if (Installer.IsInstalledCopy())
            {
                ToolStripMenuItem un = new ToolStripMenuItem("Uninstall Claude Alert...");
                un.Click += delegate { try { Process.Start(Installer.ExePath, "/uninstall"); } catch { } };
                m.Items.Add(un);
            }

            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem set = new ToolStripMenuItem("Settings...");
            set.Click += delegate { ShowSettings(); };
            m.Items.Add(set);
            ToolStripMenuItem clear = new ToolStripMenuItem("Remove finished (green) pets");
            clear.Enabled = removable > 0;
            clear.Click += delegate { ClearStandbyPets(); };
            m.Items.Add(clear);

            // Every session, in its color: click one to open it. Closed pets can be shown again from here.
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem sessHead = new ToolStripMenuItem("Sessions");
            sessHead.Enabled = false;
            m.Items.Add(sessHead);
            List<SessionPet> list = new List<SessionPet>();
            foreach (SessionPet p in pets) if (p.Active && p.State != "" && p.State != "off") list.Add(p);
            Dictionary<SessionPet, int> left = new Dictionary<SessionPet, int>();
            foreach (SessionPet p in list) left[p] = IconLeft(p.Icon);
            list.Sort(delegate (SessionPet a, SessionPet b)
            {
                int c = settings.SortPets ? ColorRank(a.State).CompareTo(ColorRank(b.State)) : 0;
                return c != 0 ? c : left[a].CompareTo(left[b]);
            });
            foreach (SessionPet p in list)
            {
                SessionPet q = p;
                ToolStripMenuItem it = new ToolStripMenuItem(Clip(ShortTitle(p.Title), 45) + "   " + StateLabel(p));
                it.Image = icons[p.State == "done" || p.State == "idle" ? "ready" : p.State].ToBitmap();
                it.Click += delegate { OpenPet(q); };
                m.Items.Add(it);
            }
            foreach (string closed in new List<string>(closedPets.Keys))
            {
                string c = closed;
                ToolStripMenuItem it = new ToolStripMenuItem(Clip(ShortTitle(c), 45) + "   closed; click to show it again");
                it.Image = icons["off"].ToBitmap();
                it.Click += delegate { closedPets.Remove(c); Log.Write("pet: " + Log.Name(c) + " shown again"); Tick(); };
                m.Items.Add(it);
            }
            if (list.Count == 0 && closedPets.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem("No sessions running or waiting");
                none.Enabled = false;
                m.Items.Add(none);
            }

            m.Items.Add(new ToolStripSeparator());
            // Opened from a session's pet: options for just that session. Down here by the cursor, far from Exit.
            if (target != null && target.Active)
            {
                string name = Clip(ShortTitle(target.Title), 40);
                ToolStripMenuItem closeOne = new ToolStripMenuItem("Close this pet (" + name + ")");
                closeOne.Click += delegate
                {
                    closedPets[target.Title] = target.State;   // back when the session's state changes
                    Log.Write("pet: " + Log.Name(target.Title) + " closed");
                    target.Active = false; target.State = ""; target.Unseen = false; target.Icon.Visible = false;
                    SavePets();
                };
                m.Items.Add(closeOne);
                bool muted = Settings.InList(settings.Muted, target.Title);
                m.Items.Add(Check("Mute this session (no pop-ups or sounds)", muted, delegate
                {
                    settings.Muted = Settings.WithItem(settings.Muted, target.Title, !muted); SaveSettings();
                    Log.Write("pet: " + Log.Name(target.Title) + " " + (muted ? "unmuted" : "muted"));
                    SetPetTip(target);
                }));
                bool kept = Settings.InList(settings.Kept, target.Title);
                m.Items.Add(Check("Keep this pet (not removed with finished pets)", kept, delegate
                {
                    settings.Kept = Settings.WithItem(settings.Kept, target.Title, !kept); SaveSettings();
                }));
            }
            ToolStripMenuItem openClaude = new ToolStripMenuItem("Open Claude");
            openClaude.Font = new Font(openClaude.Font, FontStyle.Bold);
            openClaude.Click += delegate
            {
                IntPtr h = Scanner.FindClaude(settings.ProcessNames).Hwnd;
                if (h == IntPtr.Zero) return;
                if (Native.IsIconic(h)) Native.ShowWindow(h, 9);
                Native.SetForegroundWindow(h);
            };
            m.Items.Add(openClaude);
        }

        static string Clip(string s, int n) { return s.Length > n ? s.Substring(0, n - 3) + "..." : s; }

        // ---- Claude updates ------------------------------------------------------------------------
        // Claude Alert reads Claude's window, which can change when Claude updates. When the version changes and
        // the session list can't be read since, say so (once), and offer the troubleshooting scan.
        int versionTick = 0;
        DateTime claudeUpdatedAt = DateTime.MinValue;
        bool updateWarned = false;

        static string ClaudeVersionNow(string[] names)
        {
            // Only the program that owns Claude's window: Claude Code's own claude.exe has a version of its own.
            int pid = Scanner.FindClaude(names).Pid;
            if (pid == 0) return null;
            try
            {
                IntPtr h = Native.OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
                if (h == IntPtr.Zero) return null;
                StringBuilder sb = new StringBuilder(1024); int size = sb.Capacity;
                bool ok = Native.QueryFullProcessImageName(h, 0, sb, ref size);
                Native.CloseHandle(h);
                if (!ok) return null;
                string path = sb.ToString();
                // Store apps live in a folder named after their version (Claude_1.2.3.0_x64__...).
                System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(path, @"_(\d+(?:\.\d+){1,3})_");
                if (m.Success) return m.Groups[1].Value;
                string v = FileVersionInfo.GetVersionInfo(path).FileVersion;
                if (!string.IsNullOrEmpty(v)) return v;
            }
            catch { }
            return null;
        }

        void CheckClaudeVersion()
        {
            string v = ClaudeVersionNow(settings.ProcessNames);
            if (v == null) return;
            if (settings.ClaudeVersion != v)
            {
                if (settings.ClaudeVersion.Length > 0)
                {
                    Log.Write("claude: updated from " + settings.ClaudeVersion + " to " + v);
                    claudeUpdatedAt = DateTime.Now; updateWarned = false;
                }
                else Log.Write("claude: version " + v);
                settings.ClaudeVersion = v; SaveSettings();
            }
            if (!updateWarned && ClaudeUpdateTrouble())
            {
                updateWarned = true;
                Log.Write("claude: session list not readable since the update");
                Balloon.Show(BalloonIcon(), "Claude was updated",
                    "Claude Alert can't read Claude's session list since the update, so the pets may be out of date. Right-click a pet to run the troubleshooting scan.", false);
            }
        }

        // Updated, and the session list hasn't been read once since, though Claude's window is open (not minimized).
        bool ClaudeUpdateTrouble()
        {
            if (claudeUpdatedAt == DateTime.MinValue || state == "off" || lastRowsSeen >= claudeUpdatedAt) return false;
            if ((DateTime.Now - claudeUpdatedAt).TotalMinutes < 3) return false;
            IntPtr h = Scanner.FindClaude(settings.ProcessNames).Hwnd;
            return h != IntPtr.Zero && !Native.IsIconic(h);
        }

        // ---- Settings window -----------------------------------------------------------------------
        SettingsWindow settingsWindow;

        void ShowSettings()
        {
            if (settingsWindow == null || settingsWindow.IsDisposed)
            {
                settingsWindow = new SettingsWindow(this);
                settingsWindow.Show();
            }
            if (settingsWindow.WindowState == FormWindowState.Minimized) settingsWindow.WindowState = FormWindowState.Normal;
            settingsWindow.Activate();
        }

        // Every switch, grouped. Changes apply and save at once; settings.ini stays the place they're kept.
        class SettingsWindow : Form
        {
            readonly AlertContext app;
            readonly FlowLayoutPanel col;
            PictureBox preview;

            public SettingsWindow(AlertContext app)
            {
                this.app = app;
                Text = "Claude Alert " + Program.Version + " settings";
                Font = SystemFonts.MessageBoxFont;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = true;
                StartPosition = FormStartPosition.CenterScreen;
                AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
                Padding = new Padding(Px(12));
                try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

                col = new FlowLayoutPanel();
                col.FlowDirection = FlowDirection.TopDown; col.WrapContents = false;
                col.AutoSize = true; col.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                Controls.Add(col);

                Settings s = app.settings;
                Header("General", true);
                Box("Start with Windows", app.StartsWithWindows, delegate (bool on) { app.StartsWithWindows = on; }, false);
                if (Installer.IsWindows10() && !Installer.AllIconsShown())
                    Buttons(new string[] { "Keep all pets on the taskbar..." }, new EventHandler[] { delegate { Installer.ShowAllIcons(); } });

                Header("Alerts", false);
                Box("Pop-up alerts", s.Popups, delegate (bool on) { app.settings.Popups = on; }, true);
                Box("Sounds", s.Sounds, delegate (bool on) { app.settings.Sounds = on; if (on) HearChime(false); }, true);
                Slider("Sound volume:", s.ChimeVolume, delegate (int v) { app.settings.ChimeVolume = v; }, delegate { HearChime(false); });
                Box("Only alert when Claude isn't the active window", s.OnlyWhenUnfocused, delegate (bool on) { app.settings.OnlyWhenUnfocused = on; }, true);
                Box("Repeat the \"done\" sound every 10 seconds until you look", s.RepeatDoneSound, delegate (bool on) { app.settings.RepeatDoneSound = on; }, true);
                Box("Say alerts out loud", s.Speak, delegate (bool on) { app.settings.Speak = on; if (on) HearVoice("Alerts will be spoken"); }, true);
                List<string[]> voices = Speech.Voices();
                FlowLayoutPanel vr = Row();
                Label vl = new Label(); vl.Text = "Voice:"; vl.AutoSize = true; vl.Margin = new Padding(Px(18), Px(6), Px(4), 0);
                ComboBox vb = new ComboBox(); vb.DropDownStyle = ComboBoxStyle.DropDownList;
                vb.Items.Add("Windows default");
                vb.SelectedIndex = 0;
                int wide = TextRenderer.MeasureText("Windows default", Font).Width;
                foreach (string[] v in voices)
                {
                    vb.Items.Add(v[1]);
                    wide = Math.Max(wide, TextRenderer.MeasureText(v[1], Font).Width);
                    if (v[0] == s.Voice) vb.SelectedIndex = vb.Items.Count - 1;
                }
                vb.Width = wide + Px(30);
                vb.SelectedIndexChanged += delegate
                {
                    app.settings.Voice = vb.SelectedIndex > 0 ? voices[vb.SelectedIndex - 1][0] : ""; app.SaveSettings();
                    HearVoice("Claude Alert is done");
                };
                vr.Controls.Add(vl); vr.Controls.Add(vb);
                Slider("Voice volume:", s.VoiceVolume, delegate (int v) { app.settings.VoiceVolume = v; }, delegate { HearVoice("Claude Alert is done"); });
                FlowLayoutPanel quiet = Row();
                CheckBox qb = new CheckBox(); qb.Text = "Quiet hours (no sounds or voice) from"; qb.AutoSize = true; qb.Checked = s.QuietHours;
                qb.Margin = new Padding(0, Px(4), 0, 0);
                DateTimePicker from = TimeBox(s.QuietFrom), to = TimeBox(s.QuietTo);
                qb.CheckedChanged += delegate { app.settings.QuietHours = qb.Checked; app.SaveSettings(); };
                from.ValueChanged += delegate { app.settings.QuietFrom = from.Value.ToString("HH:mm"); app.SaveSettings(); };
                to.ValueChanged += delegate { app.settings.QuietTo = to.Value.ToString("HH:mm"); app.SaveSettings(); };
                Label toLabel = new Label(); toLabel.Text = "to"; toLabel.AutoSize = true; toLabel.Margin = new Padding(Px(4), Px(6), Px(4), 0);
                quiet.Controls.Add(qb); quiet.Controls.Add(from); quiet.Controls.Add(toLabel); quiet.Controls.Add(to);
                Buttons(new string[] { "Hear \"done\"", "Hear \"needs you\"" }, new EventHandler[] {
                    delegate { HearChime(false); if (app.settings.Speak) HearVoice("Claude Alert is done", 700); },
                    delegate { HearChime(true); if (app.settings.Speak) HearVoice("Claude Alert needs you", 700); } });
                if (s.Muted.Length > 0)
                {
                    Button unmute = null;
                    unmute = Buttons(new string[] { "Unmute all sessions (" + s.Muted.Length + " muted)" }, new EventHandler[] { delegate
                    {
                        app.settings.Muted = new string[0]; app.SaveSettings();
                        foreach (SessionPet p in app.pets) if (p.Active) app.SetPetTip(p);
                        unmute.Enabled = false; unmute.Text = "No sessions muted";
                    } })[0];
                }

                Header("Look", false);
                FlowLayoutPanel colors = Row();
                Label cl = new Label(); cl.Text = "Colors:"; cl.AutoSize = true; cl.Margin = new Padding(0, Px(6), Px(4), 0);
                ComboBox cb = new ComboBox(); cb.DropDownStyle = ComboBoxStyle.DropDownList;
                cb.Items.Add("Standard: yellow, red, green");
                cb.Items.Add("High contrast: yellow, magenta, blue");
                cb.SelectedIndex = s.Colors == "contrast" ? 1 : 0;
                cb.Width = TextRenderer.MeasureText("High contrast: yellow, magenta, blue", Font).Width + Px(30);
                cb.SelectedIndexChanged += delegate { app.settings.Colors = cb.SelectedIndex == 1 ? "contrast" : "standard"; app.SaveSettings(); DrawPreview(); };
                colors.Controls.Add(cl); colors.Controls.Add(cb);
                preview = new PictureBox(); preview.SizeMode = PictureBoxSizeMode.AutoSize; preview.Margin = new Padding(Px(18), Px(2), 0, Px(4));
                col.Controls.Add(preview);
                DrawPreview();
                Box("Pulse while working", s.PulseWorking, delegate (bool on) { app.settings.PulseWorking = on; }, true);
                Box("Blink when done, until you look", s.BlinkDone, delegate (bool on) { app.settings.BlinkDone = on; }, true);
                Box("Sort pets by color (red, yellow, green)", s.SortPets, delegate (bool on) { app.settings.SortPets = on; }, true);
                Box("Show the overall pet too", s.MainPet, delegate (bool on) { app.settings.MainPet = on; app.UpdateMainVisible(); }, true);

                Header("Reading Claude", false);
                Box("Update while Claude is minimized (reads session logs)", s.ReadSessionLogs, delegate (bool on) { app.settings.ReadSessionLogs = on; }, true);
                Header("Privacy", false);
                Box("Keep session names out of the log", s.HideNames, delegate (bool on)
                {
                    app.settings.HideNames = on; Log.HideNames = on;
                    if (on) Log.Clear();   // the names already in it go too
                }, true);
                Buttons(new string[] { "Clear saved data..." }, new EventHandler[] { delegate
                {
                    if (MessageBox.Show(this, "Delete the log, the list of pets, and which sessions are muted or kept?\n\n" +
                        "Your other settings stay. Pets come back for sessions that are busy or waiting for you.", "Claude Alert",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK) app.ClearSavedData();
                } });

                Header("Help", false);
                List<string> names = new List<string>(new string[] { "Troubleshooting scan...", "Open log", "Open settings file" });
                List<EventHandler> acts = new List<EventHandler>(new EventHandler[] {
                    delegate { app.RunDiagnostic(); },
                    delegate { try { Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + Log.FilePath + "\""); } catch { } },
                    delegate { app.SaveIfMissing(); try { Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + Settings.FilePath + "\""); } catch { } } });
                if (Installer.IsInstalledCopy())
                {
                    names.Add("Uninstall...");
                    acts.Add(delegate { try { Process.Start(Installer.ExePath, "/uninstall"); } catch { } });
                }
                Buttons(names.ToArray(), acts.ToArray());

                Label note = new Label();
                note.Text = "Changes are saved right away. Claude Alert is unofficial and not affiliated with Anthropic.";
                note.AutoSize = true; note.ForeColor = SystemColors.GrayText; note.Margin = new Padding(0, Px(12), 0, 0);
                col.Controls.Add(note);
                Button close = new Button(); close.Text = "Close"; close.AutoSize = true; close.Margin = new Padding(0, Px(8), 0, 0);
                close.Click += delegate { Close(); };
                col.Controls.Add(close);
                CancelButton = close; AcceptButton = close;
                // Too tall for a small screen at high scaling: scroll instead of running off it.
                int room = Screen.FromPoint(Cursor.Position).WorkingArea.Height - Px(80);
                Size full = col.PreferredSize;
                if (full.Height > room)
                {
                    col.AutoSize = false; col.AutoScroll = true;
                    col.Size = new Size(full.Width + SystemInformation.VerticalScrollBarWidth + Px(4), room);
                }
            }

            static int Px(int n) { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return (int)Math.Round(n * g.DpiX / 96f); }

            void Header(string text, bool first)
            {
                Label l = new Label(); l.Text = text; l.AutoSize = true;
                l.Font = new Font(Font, FontStyle.Bold);
                l.Margin = new Padding(0, first ? 0 : Px(14), 0, Px(4));
                col.Controls.Add(l);
            }

            void HearChime(bool urgent)
            {
                Chimes.SetVolume(app.settings.ChimeVolume);
                if (urgent) Chimes.PlayNeeds(); else Chimes.PlayDone();
            }

            void HearVoice(string text) { HearVoice(text, 0); }
            void HearVoice(string text, int delayMs) { Speech.Say(text, app.settings.Voice, app.settings.VoiceVolume, delayMs, true); }

            delegate void NumberSetter(int v);

            // A 0-100 slider. Once it rests for a moment, it saves and plays a sample at the new volume.
            void Slider(string text, int value, NumberSetter set, MethodInvoker sample)
            {
                FlowLayoutPanel r = Row();
                Label l = new Label(); l.Text = text; l.AutoSize = false; l.TextAlign = ContentAlignment.MiddleLeft;
                l.Size = new Size(TextRenderer.MeasureText("Sound volume:  ", Font).Width, Px(26)); l.Margin = new Padding(Px(18), 0, 0, 0);
                TrackBar t = new TrackBar(); t.AutoSize = false; t.Size = new Size(Px(180), Px(26)); t.Margin = new Padding(0);
                t.Minimum = 0; t.Maximum = 100; t.SmallChange = 5; t.LargeChange = 10; t.TickStyle = TickStyle.None; t.Value = value;
                t.AccessibleName = text.TrimEnd(':');
                Label n = new Label(); n.AutoSize = true; n.Text = value + "%"; n.Margin = new Padding(Px(4), Px(5), 0, 0);
                System.Windows.Forms.Timer rest = new System.Windows.Forms.Timer(); rest.Interval = 400;
                rest.Tick += delegate { rest.Stop(); app.SaveSettings(); sample(); };
                t.ValueChanged += delegate { n.Text = t.Value + "%"; set(t.Value); rest.Stop(); rest.Start(); };
                FormClosed += delegate { if (rest.Enabled) app.SaveSettings(); rest.Dispose(); };
                r.Controls.Add(l); r.Controls.Add(t); r.Controls.Add(n);
            }

            delegate void Setter(bool on);

            CheckBox Box(string text, bool on, Setter set, bool save)
            {
                CheckBox c = new CheckBox(); c.Text = text; c.AutoSize = true; c.Checked = on;
                c.Margin = new Padding(Px(4), 0, 0, Px(2));
                c.CheckedChanged += delegate { set(c.Checked); if (save) app.SaveSettings(); };
                col.Controls.Add(c);
                return c;
            }

            FlowLayoutPanel Row()
            {
                FlowLayoutPanel r = new FlowLayoutPanel();
                r.FlowDirection = FlowDirection.LeftToRight; r.WrapContents = false;
                r.AutoSize = true; r.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                r.Margin = new Padding(Px(4), 0, 0, Px(2));
                col.Controls.Add(r);
                return r;
            }

            Button[] Buttons(string[] texts, EventHandler[] clicks)
            {
                FlowLayoutPanel r = Row();
                r.Margin = new Padding(Px(4), Px(4), 0, Px(2));
                Button[] b = new Button[texts.Length];
                for (int i = 0; i < texts.Length; i++)
                {
                    b[i] = new Button(); b[i].Text = texts[i]; b[i].AutoSize = true; b[i].Click += clicks[i];
                    b[i].Margin = new Padding(0, 0, Px(6), 0);
                    r.Controls.Add(b[i]);
                }
                return b;
            }

            DateTimePicker TimeBox(string hhmm)
            {
                DateTimePicker d = new DateTimePicker();
                d.Format = DateTimePickerFormat.Custom; d.CustomFormat = "HH:mm"; d.ShowUpDown = true;
                int min = Settings.ParseTime(hhmm); if (min < 0) min = 0;
                d.Value = DateTime.Today.AddMinutes(min);
                d.Width = TextRenderer.MeasureText("00:00", Font).Width + Px(36);
                return d;
            }

            // The three pets as they'll look: working, needs you, done.
            void DrawPreview()
            {
                if (preview == null) return;
                int size = Px(32), gap = Px(10);
                Bitmap b = new Bitmap(size * 3 + gap * 2, size);
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                    string[] keys = { "working", "needs", "ready" };
                    for (int i = 0; i < 3; i++)
                        using (Bitmap pet = app.icons[keys[i]].ToBitmap())
                            g.DrawImage(pet, new Rectangle(i * (size + gap), 0, size, size));
                }
                Image old = preview.Image; preview.Image = b; if (old != null) old.Dispose();
            }
        }
        bool quitting = false;
        void Quit()
        {
            if (quitting) return;
            quitting = true;
            timer.Stop();
            if (anim != null) anim.Stop();
            if (deckOn) WriteDeck(true);
            foreach (SessionPet p in pets) { p.Icon.Visible = false; p.Icon.Dispose(); }
            tray.Visible = false; tray.Dispose(); ExitThread();
        }

        // Waits for "ClaudeAlert.exe /quit" from another process (used when updating the exe).
        void ListenForQuit()
        {
            EventWaitHandle q = new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuitEventName);
            q.Reset();   // a /quit sent while nothing was running must not close this new copy
            Thread t = new Thread(delegate ()
            {
                q.WaitOne();
                try { invoker.BeginInvoke((MethodInvoker)delegate { Quit(); }); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // Another copy was started while this one runs (e.g. from the Start menu): say where the pets are.
        void ListenForHello()
        {
            EventWaitHandle h = new EventWaitHandle(false, EventResetMode.AutoReset, Program.HelloEventName);
            h.Reset();
            Thread t = new Thread(delegate ()
            {
                while (true)
                {
                    h.WaitOne();
                    try
                    {
                        invoker.BeginInvoke((MethodInvoker)delegate
                        {
                            ShowWelcome("Claude Alert is already running",
                                "Your pets are by the clock. Hover one for its session, click to open it, right-click for options.");
                        });
                    }
                    catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // Shows a pop-up from the main pet and keeps that pet visible long enough for the pop-up to be read
        // (Windows removes a pop-up when its icon is hidden).
        DateTime keepMainUntil = DateTime.MinValue;
        void ShowWelcome(string title, string text)
        {
            keepMainUntil = DateTime.Now.AddSeconds(12);
            tray.Visible = true;
            Balloon.Show(tray, title, text, false);
        }

        void SaveSettings() { settings.Save(); settingsStamp = SettingsStamp(); if (IconKey() != iconKey) BuildIcons(); }
        // Everything saved that names a session: the log, the pet list, the deck's file, the muted and kept lists.
        void ClearSavedData()
        {
            foreach (SessionPet p in pets) { p.Active = false; p.State = ""; p.Title = ""; p.Row = ""; p.Unseen = false; p.Icon.Visible = false; }
            closedPets.Clear(); renamedAway.Clear(); deckFrames.Clear();
            settings.Muted = new string[0]; settings.Kept = new string[0];
            SaveSettings();
            Log.Clear();
            deckLast = "";
            foreach (string f in new string[] { PetsFile, DeckFile, DeckOpenFile, Path.Combine(Settings.Dir, "settings.bad.ini"),
                PetsFile + ".new", DeckFile + ".new", Settings.FilePath + ".new" })
                try { File.Delete(f); } catch { }
            UpdateMainVisible();
        }

        void SaveIfMissing() { if (!File.Exists(Settings.FilePath)) SaveSettings(); }

        void RunDiagnostic()
        {
            diagnosing = true;
            Balloon.Show(BalloonIcon(), "Claude Alert scan started",
                "Send Claude a message now so it's replying (and trigger an Allow prompt if you can). Scanning for 15 seconds...", false);
            Settings s = settings;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string report;
                try { report = Scanner.DiagnosticScan(s, 15); }
                catch (Exception ex) { report = "Scan failed: " + ex; }
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "ClaudeAlert-scan.txt");
                try { File.WriteAllText(path, report, Encoding.UTF8); } catch { }
                invoker.BeginInvoke((MethodInvoker)delegate
                {
                    diagnosing = false;
                    try { Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + path + "\""); } catch { }
                });
            });
        }
    }
}
