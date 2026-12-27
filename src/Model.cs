using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BootDelta
{
    [DataContract]
    public sealed class Entry
    {
        [DataMember] public string Kind;
        [DataMember] public string Key;
        [DataMember] public string Name;
        [DataMember] public string Group;
        [DataMember] public string Policy;
        [DataMember] public string Rule;
        [DataMember] public string Status;

        public static Entry Create(string kind, string group, string name, string policy,
                                   string rule, string status)
        {
            // Identity is deliberately independent of display redaction and current state.
            string source = (kind + "\0" + group + "\0" + name).ToUpperInvariant();
            using (var sha = SHA256.Create())
            {
                return new Entry {
                    Kind = kind, Key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(source))).Replace("-", ""),
                    Name = Labels.Clean(name), Group = Labels.Clean(group),
                    Policy = policy, Rule = rule ?? "", Status = status
                };
            }
        }
    }

    public static class Labels
    {
        public static string Clean(string raw)
        {
            string value = Regex.Replace(raw ?? "", @"[\p{C}]", " ");
            value = Regex.Replace(value, @"(?i)S-1-\d+(?:-\d+){2,}", "[sid]");
            value = Regex.Replace(value, @"(?i)\{?[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}\}?", "[id]");
            value = Regex.Replace(value, @"[^\s\\/]+@[^\s\\/]+\.[^\s\\/]+", "[email]");
            value = Regex.Replace(value, @"(?i)[a-z]:\\.*", "[path]");
            value = Regex.Replace(value, @"(?i)[a-f0-9]{32,}", "[id]");
            foreach (string local in new [] { Environment.UserName, Environment.MachineName })
                if (!String.IsNullOrWhiteSpace(local))
                    value = Regex.Replace(value, @"(?<![\p{L}\p{N}])" + Regex.Escape(local) +
                        @"(?![\p{L}\p{N}])", "[local]", RegexOptions.IgnoreCase);
            return value.Length > 220 ? value.Substring(0, 219) + "…" : value;
        }
    }

    [DataContract]
    public sealed class Snapshot
    {
        [DataMember] public int Schema = 1;
        [DataMember] public string CapturedUtc = Stamp(DateTime.UtcNow);
        [DataMember] public string BootUtc = "";
        [DataMember] public List<string> Incomplete = new List<string>();
        [DataMember] public List<Entry> Entries = new List<Entry>();
        public static readonly string[] Kinds = { "Service", "Task", "Run" };

        public static string Stamp(DateTime time)
        {
            return time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        }

        public void Miss(string source)
        {
            if (!Incomplete.Contains(source)) Incomplete.Add(source);
        }

        static bool IsStamp(string s)
        {
            DateTime t;
            return s != null && s.EndsWith("Z", StringComparison.Ordinal) &&
                DateTime.TryParseExact(s, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t);
        }

        public void Validate()
        {
            if (Schema != 1 || !IsStamp(CapturedUtc) || BootUtc == null ||
                (BootUtc.Length > 0 && !IsStamp(BootUtc)) || Entries == null ||
                Entries.Count > 30000 || Incomplete == null || Incomplete.Count > 3 ||
                Incomplete.Any(x => !Kinds.Contains(x)))
                throw new InvalidDataException("Invalid snapshot or unsupported schema.");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (Entry e in Entries)
            {
                if (e == null || !Kinds.Contains(e.Kind) || e.Key == null ||
                    !Regex.IsMatch(e.Key, @"\A[A-F0-9]{64}\z") || !keys.Add(e.Key) ||
                    new []{e.Name,e.Group,e.Policy,e.Rule,e.Status}.Any(
                        x => x == null || x.Length > 2048 || x.Any(Char.IsControl)))
                    throw new InvalidDataException("Invalid or duplicated snapshot entry.");
            }
        }

        const int Limit = 16 * 1024 * 1024;
        static DataContractJsonSerializer Codec()
        {
            return new DataContractJsonSerializer(typeof(Snapshot),
                new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 300000 });
        }

        public static Snapshot Read(string file)
        {
            using (var stream = File.OpenRead(file))
            {
                if (stream.Length > Limit) throw new InvalidDataException("File is over 16 MiB.");
                var data = (Snapshot)Codec().ReadObject(stream);
                if (data == null) throw new InvalidDataException("Missing snapshot.");
                data.Validate();
                return data;
            }
        }

        public void Save(string file)
        {
            Validate();
            using (var memory = new MemoryStream())
            {
                Codec().WriteObject(memory, this);
                if (memory.Length > Limit) throw new InvalidDataException("Snapshot is over 16 MiB.");
                // Never replace a previous capture, including when two saves race.
                using (var dest = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    memory.WriteTo(dest);
            }
        }
    }

    public enum Change { Present, Same, Added, Removed, Config, Activity, Unknown }

    public sealed class Delta
    {
        public Entry Before;
        public Entry After;
        public Change Type;
        public Entry Current { get { return After ?? Before; } }
        public bool IsConfig { get { return Type == Change.Config || Type == Change.Added || Type == Change.Removed; } }
        public bool ActivityChanged
        {
            get { return Before != null && After != null && Before.Status != After.Status; }
        }

        public static List<Delta> Compare(Snapshot older, Snapshot current)
        {
            current.Validate();
            if (older != null) older.Validate();
            var left = (older == null ? new List<Entry>() : older.Entries).ToDictionary(x => x.Key);
            var right = current.Entries.ToDictionary(x => x.Key);
            var result = new List<Delta>();
            foreach (var key in left.Keys.Union(right.Keys))
            {
                Entry a, b;
                left.TryGetValue(key, out a);
                right.TryGetValue(key, out b);
                var row = new Delta { Before = a, After = b };
                if (older == null) row.Type = Change.Present;
                else if (a == null) row.Type = older.Incomplete.Contains(b.Kind) ? Change.Unknown : Change.Added;
                else if (b == null) row.Type = current.Incomplete.Contains(a.Kind) ? Change.Unknown : Change.Removed;
                else if (a.Kind != b.Kind) throw new InvalidDataException("Mismatched key.");
                else if (a.Policy != b.Policy || a.Rule != b.Rule) row.Type = Change.Config;
                else if (row.ActivityChanged) row.Type = Change.Activity;
                else row.Type = Change.Same;
                result.Add(row);
            }
            return result.OrderBy(r => r.IsConfig ? 0 : r.Type == Change.Activity ? 1 : 2)
                .ThenBy(r => r.Current.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Current.Group, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
