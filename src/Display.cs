using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace BootDelta
{
    public class DisplayRow
    {
        public Delta Data { get; private set; }
        public string Label { get; private set; }
        public string Source { get; private set; }
        public string Tag { get; private set; }
        public string Ink { get; private set; }
        public string Tint { get; private set; }
        public string Previous { get; private set; }
        public string PreviousSub { get; private set; }
        public string Setting { get; private set; }
        public string Activity { get; private set; }
        public string Details { get; private set; }
        public string Search { get; private set; }
        readonly bool zh;
        string L(string cn, string en) { return zh ? cn : en; }

        string Word(string value)
        {
            switch(value)
            {
                case "Service": return L("服务","Service");
                case "Task": return L("计划任务","Task");
                case "Run": return L("登录项","Sign-in");
                case "Present": return L("已记录","Observed");
                case "Same": return L("未变化","Unchanged");
                case "Added": return L("新增","Added");
                case "Removed": return L("已移除","Removed");
                case "Config": return L("配置改变","Changed");
                case "Activity": return L("仅状态","State only");
                case "Unknown": return L("待核实","Unverified");
                case "Manual": return L("手动","Manual");
                case "Auto": return L("自动","Automatic");
                case "Delayed": return L("自动（延迟）","Automatic (delayed)");
                case "Disabled": return L("已禁用","Disabled");
                case "Enabled": return L("已启用","Enabled");
                case "Running": return L("正在运行","Running");
                case "Stopped": return L("已停止","Stopped");
                case "Paused": return L("已暂停","Paused");
                case "OnHint": return L("标记为开*","On marker*");
                case "OffHint": return L("标记为关*","Off marker*");
                case "OtherHint": return L("未知标记*","Unknown marker*");
                case "Registered": return L("仅有注册记录*","Registered only*");
                case "NotTracked": return L("未跟踪进程","Process not tracked");
                case "Ran": return L("本次开机后已触发","Ran since boot");
                case "NoRun": return L("本次开机后未见运行记录","No run since boot");
                case "SCM": return L("服务控制管理器","Service Control Manager");
                case "PerUser": return L("按用户的服务模板","Per-user template");
                case "Mixed": return L("多个实例不一致","Mixed instances");
                case "HKCU": return L("当前用户","Current user");
                case "HKLM": return L("本机所有用户","All users");
                case "HKLM32": return L("本机所有用户 · 32 位","All users · 32-bit");
                case "Daily": return L("每天","Daily");
                case "Weekly": return L("每周","Weekly");
                case "Monthly": return L("每月","Monthly");
                case "MonthlyDOW": return L("每月指定星期","Monthly by weekday");
                case "Once": return L("一次","Once");
                case "Event": return L("事件","Event");
                case "Logon": return L("登录时","At sign-in");
                case "Session": return L("会话变化","Session");
                case "Idle": return L("空闲时","Idle");
                case "Boot": return L("开机时","At boot");
                case "Registration": return L("注册时","Registration");
                default: return value;
            }
        }

        string Rules(Entry e, bool full)
        {
            if (e==null || String.IsNullOrEmpty(e.Rule)) return "";
            var pieces = e.Rule.Split(new []{" | "},StringSplitOptions.RemoveEmptyEntries);
            var display = pieces.Select(p => {
                var word = Regex.Replace(p.TrimStart('!'), @"^[A-Za-z]+", m=>Word(m.Value));
                if (!full) word = Regex.Replace(word, @" @\S+", "");
                word = Regex.Replace(word, @" /PT1H$", L("，每小时"," · hourly"));
                return p.StartsWith("!",StringComparison.Ordinal) ? word + L("（关）"," (off)") : word;
            });
            return String.Join(" + ", display);
        }

        string Config(Entry e)
        {
            if(e==null) return "—";
            var r=Rules(e,false);
            return Word(e.Policy) + (r.Length>0 ? " · " + r : "");
        }
        string State(Entry e) { return e==null ? "" : Word(e.Status); }
        string Describe(Entry e)
        {
            if(e==null) return "—";
            return Word(e.Policy)+" · "+State(e)+(e.Rule.Length>0 ? " · "+Rules(e,true) : "");
        }
        public DisplayRow(Delta d, bool chinese, bool comparing)
        {
            zh=chinese;
            Data=d;
            Entry e=d.Current;
            Label=e.Name;
            Tag=Word(comparing ? d.Type.ToString() : e.Kind);
            Source=comparing ? Word(e.Kind)+"   /   "+Word(e.Group) : Word(e.Group);
            Ink="#44626F"; Tint="#EAF0F2";
            if(d.Type==Change.Config || d.Type==Change.Unknown){Ink="#924709";Tint="#FFF0DA";}
            else if(d.Type==Change.Removed){Ink="#A33643";Tint="#FCE9E9";}
            else if(d.Type==Change.Activity || (!comparing && e.Kind=="Task")){Ink="#355EB2";Tint="#EAF0FF";}
            else if(d.Type==Change.Added || (!comparing && e.Kind=="Service")){Ink="#006D5B";Tint="#DBF6EE";}
            Previous=comparing ? Config(d.Before) : Config(e);
            PreviousSub=comparing ? State(d.Before) : (e.Kind=="Task" ? L("查看完整触发条件请悬停","Hover for full schedule") : "");
            Setting=comparing ? Config(d.After) : State(e);
            Activity=comparing ? State(d.After) : "";
            Details=Label+"   /   "+Word(e.Group)+"\n"+
                (comparing ? L("基准  ","Baseline  ")+Describe(d.Before)+"\n" : "")+
                L("当前  ","Current  ")+Describe(d.After);
            if(e.Kind=="Run") Details+="\n"+L("* 标记来自 StartupApproved，请在 Windows 设置中确认。","* StartupApproved hint. Confirm in Windows Settings.");
            Search=Details+" "+Tag+" "+Source+" "+Setting+" "+Previous+" "+e.Policy+" "+e.Status;
        }
    }

    public static class DemoData
    {
        public static Snapshot Make(bool after)
        {
            var s=new Snapshot {
                CapturedUtc=after ? "2026-03-09T08:42:00.0000000Z" : "2026-03-08T08:15:00.0000000Z",
                BootUtc=after ? "2026-03-09T08:39:00.0000000Z" : "2026-03-07T05:40:00.0000000Z"
            };
            s.Entries.Add(Entry.Create("Service","SCM","Atlas Sync",after?"Manual":"Auto","","Running"));
            s.Entries.Add(Entry.Create("Task",@"\Orbit","Orbit Update","Enabled",after?"Daily":"Daily /PT1H","NoRun"));
            s.Entries.Add(Entry.Create("Run","HKCU","Paper Desk",after?"OffHint":"OnHint","","NotTracked"));
            s.Entries.Add(Entry.Create("Service","SCM","Cedar Print","Manual","",after?"Running":"Stopped"));
            s.Entries.Add(Entry.Create("Task",@"\Notes","Journal Backup","Enabled","Logon",after?"Ran":"NoRun"));
            s.Entries.Add(Entry.Create("Service","SCM","Image Index","Delayed","","Running"));
            if (after) s.Entries.Add(Entry.Create("Task",@"\Studio","Luma Cache","Enabled","Idle","NoRun"));
            else s.Entries.Add(Entry.Create("Run","HKLM","Studio Helper","Registered","","NotTracked"));
            return s;
        }
    }
}
