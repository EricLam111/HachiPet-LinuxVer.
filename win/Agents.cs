using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Web.Script.Serialization;

namespace HachiPet
{
    // Only these four properties leave the watcher. No paths, prompts or tool output.
    internal sealed class AgentRun
    {
        public string id { get; set; }
        public string who { get; set; }
        public double start { get; set; }
        public bool working { get; set; }
    }

    internal sealed class AgentWatch : IDisposable
    {
        private sealed class Tail
        {
            public string Who;
            public long Offset, Length;
            public DateTime Modified, Alive;
            public double Born;
            public double? Start;
            public bool? Working;
            public int Lines;

            public Tail Copy() { return (Tail)MemberwiseClone(); }
        }

        private const string Claude = "Claude Code";
        private const string Codex = "Codex";
        private const int MaxTail = 64000000;
        private readonly string home, claudeRoot, codexRoot;
        private readonly Dictionary<string, string> aliases = new Dictionary<string, string>();
        private bool SafePath(string path)
        {
            try
            {
                string current = Path.GetFullPath(path);
                while (current.StartsWith(home, StringComparison.OrdinalIgnoreCase))
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
                    current = Path.GetDirectoryName(current);
                    if (string.Equals(current, home.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }

        // The renderer never receives a real session filename.
        public string PageState()
        {
            var items = Scan();
            var current = new HashSet<string>();
            foreach (var run in items)
            {
                string key = run.who + "/" + run.id;
                current.Add(key);
                string alias;
                if (!aliases.TryGetValue(key, out alias))
                    aliases[key] = alias = Guid.NewGuid().ToString("N");
                run.id = alias;
            }
            foreach (var key in new List<string>(aliases.Keys))
                if (!current.Contains(key)) aliases.Remove(key);
            return new JavaScriptSerializer().Serialize(items);
        }

        private readonly Dictionary<string, Tail> tails = new Dictionary<string, Tail>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> directoryTimes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, FileSystemWatcher> watchers = new Dictionary<string, FileSystemWatcher>();
        private readonly object gate = new object();
        private HashSet<string> dirty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private DateTime swept;
        private bool rescan, disposed;
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public AgentWatch(string profile)
        {
            home = Path.GetFullPath(profile).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            claudeRoot = Path.GetFullPath(Path.Combine(profile, ".claude", "projects"));
            codexRoot = Path.GetFullPath(Path.Combine(profile, ".codex", "sessions"));
        }

        public void Listen()
        {
            lock (gate)
            {
                if (disposed) return;
                foreach (string root in new[] { claudeRoot, codexRoot })
                {
                    if (watchers.ContainsKey(root) || !SafePath(root) || !Directory.Exists(root)) continue;
                    FileSystemWatcher watcher = null;
                    try
                    {
                        watcher = new FileSystemWatcher(root, "*.jsonl");
                        watcher.IncludeSubdirectories = true;
                        watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size;
                        watcher.Changed += Changed;
                        watcher.Created += Changed;
                        watcher.Deleted += Changed;
                        watcher.Renamed += (s, e) => { lock (gate) { dirty.Add(e.OldFullPath); dirty.Add(e.FullPath); } };
                        watcher.Error += delegate { lock (gate) rescan = true; };
                        watcher.EnableRaisingEvents = true;
                        watchers.Add(root, watcher);
                        rescan = true;
                    }
                    catch (IOException) { if (watcher != null) watcher.Dispose(); }
                    catch (UnauthorizedAccessException) { if (watcher != null) watcher.Dispose(); }
                    catch (System.ComponentModel.Win32Exception) { if (watcher != null) watcher.Dispose(); }
                }
            }
        }

        private void Changed(object sender, FileSystemEventArgs e)
        {
            lock (gate) dirty.Add(e.FullPath);
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                foreach (var item in watchers.Values) item.Dispose();
                watchers.Clear();
            }
        }

        // Only one worker calls Scan. Watcher threads merely queue filenames.
        public List<AgentRun> Scan()
        {
            DateTime now = DateTime.UtcNow;
            HashSet<string> paths;
            bool sweep;
            lock (gate)
            {
                paths = dirty;
                dirty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                sweep = watchers.Count == 0 || rescan || now < swept || (now - swept).TotalSeconds >= 60;
                rescan = false;
            }
            // New filenames also change the containing directory's timestamp.
            // Check those and current sessions even if notifications were dropped.
            paths.UnionWith(tails.Keys);
            if (sweep)
            {
                swept = now;
                directoryTimes.Clear();
            }
            try
            {
                var root = new DirectoryInfo(claudeRoot);
                if (SafePath(claudeRoot) && root.Exists)
                    foreach (var dir in root.GetDirectories()) Collect(dir, paths);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            for (int back = 0; back < 2; back++)
            {
                string date = now.ToLocalTime().Date.AddDays(-back).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
                Collect(new DirectoryInfo(Path.Combine(codexRoot, date)), paths);
            }
            foreach (string path in paths) Look(path, now);
            var output = new List<AgentRun>();
            var expired = new List<string>();
            foreach (var pair in tails)
            {
                Tail tail = pair.Value;
                DateTime seen = tail.Modified > tail.Alive ? tail.Modified : tail.Alive;
                if ((now - seen).TotalMinutes >= 11) { expired.Add(pair.Key); continue; }
                if (!tail.Working.HasValue && tail.Lines < 20) continue;
                output.Add(new AgentRun {
                    id = Path.GetFileNameWithoutExtension(pair.Key), who = tail.Who, start = tail.Start ?? tail.Born,
                    working = tail.Working ?? (now - tail.Modified).TotalSeconds < 90
                });
            }
            foreach (string path in expired) tails.Remove(path);
            output.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            return output;
        }

        private void Collect(DirectoryInfo dir, HashSet<string> paths)
        {
            try
            {
                if (!SafePath(dir.FullName) || !dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0) return;
                DateTime previous;
                if (directoryTimes.TryGetValue(dir.FullName, out previous) && previous == dir.LastWriteTimeUtc) return;
                foreach (FileInfo file in dir.GetFiles("*.jsonl")) paths.Add(file.FullName);
                directoryTimes[dir.FullName] = dir.LastWriteTimeUtc;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void Look(string path, DateTime now)
        {
            if (!path.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)) return;
            bool codex = path.StartsWith(codexRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            string root = codex ? codexRoot : claudeRoot;
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
            string[] parts = path.Substring(root.Length + 1).Split(Path.DirectorySeparatorChar);
            if (!codex && parts.Length == 4 && parts[2] == "subagents")
            {
                // Only the child's change notification is used, never its contents.
                Tail parent;
                if (tails.TryGetValue(Path.Combine(root, parts[0], parts[1] + ".jsonl"), out parent))
                    parent.Alive = now;
                return;
            }
            if (codex)
            {
                DateTime date;
                if (parts.Length != 4 || !DateTime.TryParseExact(string.Join("/", parts, 0, 3), "yyyy/MM/dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return;
            }
            else if (parts.Length != 2) return;

            try
            {
                var file = new FileInfo(path);
                if (!file.Exists) { tails.Remove(path); return; }
                if (!SafePath(path)) return;
                DateTime modified = file.LastWriteTimeUtc;
                if (modified > now) modified = now;
                Tail old;
                tails.TryGetValue(path, out old);
                if ((now - modified).TotalMinutes >= 11)
                {
                    if (old == null || (now - old.Alive).TotalMinutes >= 11) tails.Remove(path);
                    return;
                }
                if (old != null && old.Modified == modified && old.Length == file.Length) return;
                using (var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long end = stream.Length;
                    Tail next;
                    bool appended = old != null && end > old.Length && old.Offset > 0 && end - old.Offset < MaxTail;
                    if (appended)
                    {
                        // Truncate + rewrite can leave a file larger than before.
                        stream.Position = old.Offset - 1;
                        appended = stream.ReadByte() == 10;
                    }
                    if (appended)
                    {
                        next = old.Copy();
                        ReadLines(stream, next, old.Offset, end, false);
                    }
                    else
                    {
                        next = null;
                        foreach (int limit in new[] { 256000, 4000000, MaxTail })
                        {
                            next = new Tail { Who = codex ? Codex : Claude, Born = (modified - Epoch).TotalSeconds };
                            ReadLines(stream, next, Math.Max(0, end - limit), end, end > limit);
                            if (end <= limit || next.Start.HasValue || next.Working == false) break;
                        }
                    }
                    next.Modified = modified;
                    next.Length = end;
                    tails[path] = next;
                }
            }
            catch (IOException) { lock (gate) dirty.Add(path); }
            catch (UnauthorizedAccessException) { }
        }

        // A tail may span tens of MB. Keep one line at a time and checkpoint only
        // after a newline so an in-progress record will be read again in full.
        private static void ReadLines(FileStream stream, Tail tail, long from, long end, bool skipFragment)
        {
            stream.Position = from;
            byte[] block = new byte[65536];
            using (var line = new MemoryStream())
            {
                while (stream.Position < end)
                {
                    long offset = stream.Position;
                    int count = stream.Read(block, 0, (int)Math.Min(block.Length, end - offset));
                    if (count == 0) throw new EndOfStreamException();
                    int first = 0;
                    while (first < count)
                    {
                        int last = Array.IndexOf(block, (byte)10, first, count - first);
                        int stop = last < 0 ? count : last;
                        if (!skipFragment) line.Write(block, first, stop - first);
                        if (last < 0) break;
                        tail.Offset = offset + last + 1;
                        if (line.Length != 0)
                        {
                            tail.Lines++;
                            Marker marker = Parse(line.GetBuffer(), 0, (int)line.Length, tail.Who == Codex);
                            if (marker != null)
                            {
                                if (marker.Working && (tail.Working == false || (!tail.Working.HasValue && marker.Begins)))
                                    tail.Start = marker.Time;
                                tail.Working = marker.Working;
                            }
                            line.SetLength(0);
                        }
                        skipFragment = false;
                        first = last + 1;
                    }
                }
            }
        }

        private sealed class Marker
        {
            public bool Working, Begins, Ignore, HasMessage, ContentBeforeType, Tool, Interrupted, LocalCommand;
            public string Type, Payload, Stop;
            public double? Time;
        }

        // Stream over the JSON object, skipping unneeded subtrees. Only a Claude user
        // marker can require a text prefix, never an assistant reply or a tool result.
        private static Marker Parse(byte[] data, int offset, int length, bool codex, bool knownUser = false)
        {
            // Some framework JSON readers close truncated objects at EOF.
            while (length > 0 && data[offset + length - 1] <= 32) length--;
            if (length == 0 || data[offset + length - 1] != (byte)'}') return null;
            var m = new Marker { Type = knownUser ? "user" : null };
            try
            {
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(data, offset, length, new XmlDictionaryReaderQuotas()))
                {
                    reader.MoveToContent();
                    reader.ReadStartElement();
                    while (reader.IsStartElement())
                    {
                        string field = reader.LocalName;
                        if (field == "type") m.Type = reader.ReadElementContentAsString();
                        else if (field == "timestamp")
                        {
                            DateTimeOffset time;
                            if (DateTimeOffset.TryParse(reader.ReadElementContentAsString(), CultureInfo.InvariantCulture,
                                                        DateTimeStyles.AssumeUniversal, out time))
                                m.Time = (time.UtcDateTime - Epoch).TotalSeconds;
                        }
                        else if (!codex && (field == "isSidechain" || field == "isMeta"))
                            m.Ignore |= reader.ReadElementContentAsString() == "true";
                        else if (codex && field == "payload" && m.Type != "response_item")
                            ReadFields(reader, m, true);
                        else if (!codex && field == "message" && reader.GetAttribute("type") == "object")
                        {
                            m.HasMessage = true;
                            ReadFields(reader, m, false);
                        }
                        else reader.Skip();
                    }
                    reader.ReadEndElement();
                    if (!reader.EOF) return null;
                }
            }
            catch (XmlException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (FormatException) { return null; }
            catch (ArgumentException) { return null; }
            catch (System.Runtime.Serialization.SerializationException) { return null; }
            if (codex)
            {
                if (m.Type == "response_item") m.Working = true;
                else if (m.Type != "event_msg") return null;
                else if (m.Payload == "task_started" || m.Payload == "turn_started") m.Working = m.Begins = true;
                else if (m.Payload != "task_complete" && m.Payload != "turn_complete" && m.Payload != "turn_aborted")
                    return null;
            }
            else if (m.Ignore || !m.HasMessage) return null;
            else if (m.Type == "assistant")
                m.Working = m.Stop != "end_turn" && m.Stop != "stop_sequence" && m.Stop != "max_tokens" && m.Stop != "refusal";
            else if (m.Type != "user") return null;
            else if (m.ContentBeforeType && !knownUser) return Parse(data, offset, length, false, true);
            else if (m.Tool) m.Working = true;
            else if (m.LocalCommand) return null;
            else m.Working = m.Begins = !m.Interrupted;
            return m;
        }

        private static void ReadFields(XmlReader reader, Marker m, bool codex)
        {
            if (reader.GetAttribute("type") != "object") { reader.Skip(); return; }
            reader.ReadStartElement();
            while (reader.IsStartElement())
            {
                string key = reader.LocalName;
                if (codex && key == "type") m.Payload = reader.ReadElementContentAsString();
                else if (!codex && key == "stop_reason") m.Stop = reader.ReadElementContentAsString();
                else if (!codex && key == "content" && m.Type == "user") ReadUserMarker(reader, m);
                else if (!codex && key == "content" && m.Type == null)
                {
                    m.ContentBeforeType = true;
                    reader.Skip();
                }
                else reader.Skip();
            }
            reader.ReadEndElement();
        }

        private static void ReadUserMarker(XmlReader reader, Marker m)
        {
            string prefix = null;
            if (reader.GetAttribute("type") == "string") prefix = Prefix(reader);
            else if (reader.GetAttribute("type") == "array")
            {
                reader.ReadStartElement();
                while (reader.IsStartElement())
                {
                    if (reader.GetAttribute("type") != "object") { reader.Skip(); continue; }
                    reader.ReadStartElement();
                    string kind = null, text = null;
                    while (reader.IsStartElement())
                    {
                        if (reader.LocalName == "type") kind = reader.ReadElementContentAsString();
                        else if (reader.LocalName == "text" && prefix == null) text = Prefix(reader);
                        else reader.Skip();
                    }
                    reader.ReadEndElement();
                    if (kind == "tool_result") m.Tool = true;
                    if (kind == "text" && prefix == null) prefix = text ?? "";
                }
                reader.ReadEndElement();
            }
            else reader.Skip();
            if (prefix == null) return;
            m.Interrupted = prefix.StartsWith("[Request interrupted", StringComparison.Ordinal);
            m.LocalCommand = prefix.StartsWith("<local-command", StringComparison.Ordinal) ||
                             prefix.StartsWith("<command-name>", StringComparison.Ordinal);
        }

        private static string Prefix(XmlReader reader)
        {
            int depth = reader.Depth;
            string prefix = "";
            while (reader.Read() && reader.Depth > depth)
            {
                if (reader.NodeType != XmlNodeType.Text || prefix.Length >= 20) continue;
                string chunk = reader.Value;
                prefix += chunk.Substring(0, Math.Min(chunk.Length, 20 - prefix.Length));
            }
            reader.ReadEndElement();
            return prefix;
        }
    }
}
