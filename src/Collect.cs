using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BootDelta
{
    public static class Collect
    {
        public static Snapshot Local()
        {
            var s = new Snapshot();
            DateTime boot = DateTime.MinValue;
            try
            {
                using (var query = new ManagementObjectSearcher("SELECT LastBootUpTime FROM Win32_OperatingSystem"))
                using (var data = query.Get())
                    foreach (ManagementObject item in data)
                    using (item)
                    {
                        boot = ManagementDateTimeConverter.ToDateTime((string)item["LastBootUpTime"]);
                        s.BootUtc = Snapshot.Stamp(boot);
                    }
            }
            catch (Exception) { /* Boot time is optional. Do not infer it from wall clock. */ }
            try
            {
                var instances = new List<Entry>();
                using (var query = new ManagementObjectSearcher(
                    "SELECT Name, StartMode, State, DelayedAutoStart FROM Win32_Service"))
                using (var data = query.Get())
                    foreach (ManagementObject svc in data)
                    using (svc)
                    {
                        string mode = Convert.ToString(svc["StartMode"]);
                        if (mode == "Auto" && true.Equals(svc["DelayedAutoStart"])) mode = "Delayed";
                        string service = (string)svc["Name"];
                        string template = PerUserTemplate(service);
                        var entry = Entry.Create("Service",template == null ? "SCM" : "PerUser",
                            template ?? service, mode, "", Convert.ToString(svc["State"]));
                        if (template == null) s.Entries.Add(entry);
                        else instances.Add(entry);
                    }
                s.Entries.AddRange(GroupInstances(instances));
                if (!s.Entries.Any(e => e.Kind == "Service")) s.Miss("Service");
            }
            catch (Exception) { s.Miss("Service"); }

            RegistryView native = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32;
            RunKeys(s, RegistryHive.CurrentUser, native, "HKCU", false);
            RunKeys(s, RegistryHive.LocalMachine, native, "HKLM", false);
            if (native == RegistryView.Registry64)
                RunKeys(s, RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32", true);
            try
            {
                dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
                try
                {
                    scheduler.Connect();
                    Walk(s, scheduler.GetFolder(@"\"), boot, 0);
                }
                finally { Marshal.ReleaseComObject(scheduler); }
            }
            catch (Exception) { s.Miss("Task"); }
            s.CapturedUtc = Snapshot.Stamp(DateTime.UtcNow);
            s.Validate();
            return s;
        }

        static string PerUserTemplate(string service)
        {
            if (!Regex.IsMatch(service, @"_[a-fA-F0-9]+$")) return null;
            // A suffix alone is insufficient: an ordinary vendor service can end in hex.
            using (var lm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,
                Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32))
            using (var key = lm.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + service, false))
            {
                if (key == null || (Convert.ToInt32(key.GetValue("Type",0)) & 0x80) == 0) return null;
                return service.Substring(0,service.LastIndexOf('_'));
            }
        }

        public static IEnumerable<Entry> GroupInstances(IEnumerable<Entry> instances)
        {
            foreach (var g in instances.GroupBy(row=>row.Key))
            {
                Entry row=g.First();
                if (g.Any(e=>e.Policy!=row.Policy)) row.Policy="Mixed";
                if (g.Any(e=>e.Status!=row.Status)) row.Status="Mixed";
                yield return row;
            }
        }

        // Shell flags are observations, not a documented Windows enable/disable API.
        public static string Marker(byte[] value)
        {
            if (value == null || value.Length < 4) return "Registered";
            switch (BitConverter.ToUInt32(value, 0))
            {
                case 1: case 3: case 7: return "OffHint";
                case 2: case 6: return "OnHint";
                default: return "OtherHint";
            }
        }

        static void RunKeys(Snapshot s, RegistryHive hive, RegistryView view, string label, bool wow)
        {
            const string root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\";
            try
            {
                using (var keys = RegistryKey.OpenBaseKey(hive, view))
                using (var flags = RegistryKey.OpenBaseKey(hive,
                    Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32))
                using (var run = keys.OpenSubKey(root + "Run", false))
                using (var approved = flags.OpenSubKey(root + @"Explorer\StartupApproved\" +
                                                      (wow ? "Run32" : "Run"), false))
                {
                    if (run == null) return;
                    foreach (var name in run.GetValueNames())
                    {
                        if (name.Length == 0) continue;
                        var bytes = approved == null ? null : approved.GetValue(name) as byte[];
                        s.Entries.Add(Entry.Create("Run", label, name, Marker(bytes), "", "NotTracked"));
                    }
                }
            }
            catch (Exception) { s.Miss("Run"); }
        }

        static void Walk(Snapshot snap, dynamic folder, DateTime boot, int depth)
        {
            try
            {
                if (depth > 32) { snap.Miss("Task"); return; }
                string path = folder.Path;
                if (path.Equals(@"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase)) return;
                try
                {
                    foreach (dynamic task in folder.GetTasks(1))
                    {
                        try
                        {
                            string name = task.Name;
                            bool enabled = task.Enabled;
                            int state = task.State;
                            string status = state == 4 ? "Running" : "Unknown";
                            if (state != 4 && boot != DateTime.MinValue)
                            {
                                DateTime last = task.LastRunTime;
                                status = last >= boot ? "Ran" : "NoRun";
                            }
                            string rules = Triggers(task.Definition.Triggers);
                            snap.Entries.Add(Entry.Create("Task", path, name,
                                enabled ? "Enabled" : "Disabled", rules, status));
                        }
                        catch (Exception) { snap.Miss("Task"); }
                        finally { Marshal.ReleaseComObject(task); }
                    }
                }
                catch (Exception) { snap.Miss("Task"); }
                try
                {
                    foreach (dynamic child in folder.GetFolders(0))
                        Walk(snap, child, boot, depth + 1);
                }
                catch (Exception) { snap.Miss("Task"); }
            }
            finally { Marshal.ReleaseComObject(folder); }
        }

        static readonly string[] Types = { "Event","Once","Daily","Weekly","Monthly","MonthlyDOW",
            "Idle","Registration","Boot","Logon","Unknown","Session","Custom" };

        public static string Trigger(int type, bool enabled, string interval, string start, int days)
        {
            var name = type >= 0 && type < Types.Length ? Types[type] : "Other";
            if (type == 2 && days > 1) name += " ×" + days.ToString(CultureInfo.InvariantCulture);
            var time = Regex.Match(start ?? "", @"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(?::\d{2})?(?:Z|[+-]\d{2}:\d{2})?");
            if (time.Success) name += " @" + time.Value;
            if (!String.IsNullOrEmpty(interval) && Regex.IsMatch(interval, @"^P[0-9YMWDTHS.]+$"))
                name += " /" + interval;
            return enabled ? name : "!" + name;
        }

        static string Triggers(dynamic collection)
        {
            var labels = new List<string>();
            foreach (dynamic trigger in collection)
            {
                int type = trigger.Type;
                int days = type == 2 ? (int)trigger.DaysInterval : 0;
                labels.Add(Trigger(type, (bool)trigger.Enabled, (string)trigger.Repetition.Interval,
                                   (string)trigger.StartBoundary, days));
            }
            labels.Sort(StringComparer.Ordinal);
            return String.Join(" | ", labels);
        }
    }
}
