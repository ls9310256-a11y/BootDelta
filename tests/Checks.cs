using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Runtime.Serialization;
using BootDelta;

class Checks
{
    static int passed;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAILED: " + label);
        Console.WriteLine("ok  " + label);
        passed++;
    }
    static void Fails<T>(Action run, string label) where T : Exception
    {
        try { run(); } catch (T) { Check(true,label); return; }
        throw new Exception("Expected rejection: " + label);
    }
    static Snapshot Snap(params Entry[] items)
    {
        return new Snapshot { Entries = items.ToList() };
    }
    static Entry S(string policy, string state)
    {
        return Entry.Create("Service","SCM","Sample.Service",policy,"",state);
    }
    static void Test(string scratch)
    {
        var a = Snap(S("Auto","Running"));
        var b = Snap(S("Manual","Stopped"));
        var manual = Snap(S("Manual","Running"));
        var empty = Snap();
        var both = Delta.Compare(a,b).Single();
        Check(both.IsConfig && both.ActivityChanged, "two independent changes");
        Check(Delta.Compare(manual,b).Single().Type == Change.Activity, "running manual service is not a reverted setting");
        Check(Delta.Compare(a,manual).Single().Type == Change.Config, "policy alone");
        Check(Delta.Compare(a,a).Single().Type == Change.Same, "stable comparison");
        Check(Delta.Compare(null,b).Single().Type == Change.Present, "initial scan does not imply new items");
        Check(Delta.Compare(empty,a).Single().Type == Change.Added, "added");
        Check(Delta.Compare(a,empty).Single().Type == Change.Removed, "removed");
        empty.Miss("Service");
        Check(Delta.Compare(a,empty).Single().Type == Change.Unknown, "blocked scan cannot prove removal");
        Check(Delta.Compare(empty,a).Single().Type == Change.Unknown, "blocked baseline cannot prove addition");
        var q = Entry.Create("Task",@"\One","Check","Enabled","Daily /PT1H","Ran");
        var w = Entry.Create("Task",@"\Two","Check","Enabled","Daily","Ran");
        Check(Delta.Compare(Snap(q),Snap(w)).Count==2,"identical leaf names in distinct folders");
        var next = Entry.Create("Task",@"\one","CHECK","Enabled","Daily","Ran");
        Check(Delta.Compare(Snap(q),Snap(next)).Single().IsConfig, "trigger changed with stable insensitive key");
        Check(Collect.Trigger(2,true,"PT1H","2026-04-01T13:20:00Z",1)=="Daily @2026-04-01T13:20:00Z /PT1H","hourly repetition");
        Check(Collect.Trigger(9,false,null,"",0)=="!Logon","disabled trigger");
        Check(Collect.Marker(null)=="Registered" && Collect.Marker(new byte[]{42,0,0,0})=="OtherHint","unknown approval flags");
        Check(Collect.Marker(new byte[]{1,0,0,0})=="OffHint","observed disabled flag");
        Check(Labels.Clean("acct@sample.invalid S-1-5-21-121-44-33-1000 {11111111-1234-1234-1234-123456789000}")=="[email] [sid] [id]","sensitive labels");
        Check(Labels.Clean(@"C:\Users\person\note")=="[path]","drive path");
        Check(Labels.Clean(Environment.UserName)=="[local]","local account");
        Check(Labels.Clean("App_1234567890abcdef1234567890abcdef")=="App_[id]","opaque identifier");
        var perUser = Collect.GroupInstances(new[]{
            Entry.Create("Service","PerUser","Example","Manual","","Running"),
            Entry.Create("Service","PerUser","Example","Manual","","Stopped")}).Single();
        Check(perUser.Policy=="Manual" && perUser.Status=="Mixed","per-user service aggregation");
        Check(perUser.Key!=Entry.Create("Service","SCM","Example","Manual","","Mixed").Key,"per-user namespace");
        Check(Collect.GroupInstances(new []{
            Entry.Create("Service","PerUser","Example","Manual","","Running"),
            Entry.Create("Service","PerUser","Example","Auto","","Running")}).Single().Policy=="Mixed","multiple user policies");
        var demo=Delta.Compare(DemoData.Make(false),DemoData.Make(true));
        Check(demo.Count==8 && demo.Count(x=>x.IsConfig)==5 && demo.Count(x=>x.Type==Change.Activity)==2,"demo truth table");
        Check(new DisplayRow(demo[0],true,true).Details.Contains("基准") && new DisplayRow(demo[0],false,true).Details.Contains("Baseline"),"bilingual labels");
        var dupe=Snap(q,q);
        Fails<InvalidDataException>(dupe.Validate,"duplicate keys");
        var bad=Snap(); bad.Schema=77;
        Fails<InvalidDataException>(bad.Validate,"unknown schema");
        var round=Snap(Entry.Create("Run","HKCU","测试 • Check","Registered","","NotTracked"));
        round.Save(scratch);
        var again=Snapshot.Read(scratch);
        Check(again.Entries[0].Name==round.Entries[0].Name && again.CapturedUtc==round.CapturedUtc,"UTF-8 round trip");
        Fails<IOException>(()=>a.Save(scratch),"no overwrite");
        Check(Snapshot.Read(scratch).Entries[0].Key==again.Entries[0].Key,"existing file intact");
        var badText = scratch+".invalid";
        using(var f=new FileStream(badText,FileMode.CreateNew))
        using(var writer=new StreamWriter(f)) writer.Write("{ broken");
        Fails<SerializationException>(()=>Snapshot.Read(badText),"malformed input");
        Console.WriteLine(passed+" checks passed");
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length==2 && args[0]=="--local")
        {
            Snapshot data = Collect.Local();
            data.Save(args[1]);
            var check = Snapshot.Read(args[1]);
            foreach (string kind in Snapshot.Kinds)
                Console.WriteLine("{0}: {1}; incomplete={2}",kind,check.Entries.Count(e=>e.Kind==kind),check.Incomplete.Contains(kind));
            Check(check.Entries.Count>0 && check.BootUtc!="","live data and boot timestamp");
            Check(Delta.Compare(check,data).All(d=>d.Type==Change.Same),"live round trip");
            return;
        }
        Test(args[0]);
    }
}
