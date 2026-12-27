using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using System.Xml;

[assembly: AssemblyTitle("BootDelta")]
[assembly: AssemblyProduct("BootDelta")]
[assembly: AssemblyVersion("0.1.0.0")]

namespace BootDelta
{
    public sealed partial class Desktop
    {
        readonly Window root;
        readonly Button[] modes, types;
        readonly ListBox list;
        readonly TextBox search;
        Snapshot baseline, now;
        List<DisplayRow> view = new List<DisplayRow>();
        bool zh = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        bool demo, busy;
        int mode, kind;
        static readonly string[] sources = {"", "Service", "Task", "Run"};

        [STAThread]
        public static int Main(string[] args)
        {
            bool preview = args.Length == 2 && args[0] == "--preview";
            try
            {
                var app = new Application();
                var ui = new Desktop();
                if (preview)
                {
                    ui.Preview(args[1]);
                    return 0;
                }
                bool sample = args.Length==1 && args[0]=="--demo";
                ui.root.Loaded += delegate {
                    if (sample) ui.Sample(); else ui.Scan(null);
                };
                return app.Run(ui.root);
            }
            catch (Exception ex)
            {
                if (!preview) MessageBox.Show(ex.GetType().Name+" · BootDelta could not start.", "BootDelta");
                return 1;
            }
        }

        T At<T>(string key) where T : class { return (T)root.FindName(key); }
        Button B(string key) { return At<Button>(key); }
        void T(string key,string text) { At<TextBlock>(key).Text = text; }
        string L(string cn,string en) { return zh?cn:en; }
        string Clock(string stamp)
        {
            return String.IsNullOrEmpty(stamp) ? "—" :
                DateTime.Parse(stamp,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind)
                    .ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public Desktop()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
            using (var xml = XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null}))
                root = (Window)XamlReader.Load(xml);
            root.MaxHeight = Math.Max(570, SystemParameters.WorkArea.Height);
            root.Height = Math.Min(root.Height, root.MaxHeight);
            root.Width = Math.Min(root.Width, Math.Max(870, SystemParameters.WorkArea.Width));
            list=At<ListBox>("Rows");
            search=At<TextBox>("Find");
            modes = new []{ B("ShowAll"),B("ShowConfig"),B("ShowStatus"),B("ShowUnclear") };
            types = new []{ B("AllTypes"),B("Services"),B("Tasks"),B("Runs") };
            foreach (var btn in modes)
                btn.Click += delegate(object sender,RoutedEventArgs e) {
                    mode=Array.IndexOf(modes,(Button)sender); Filter();
                };
            foreach (var btn in types)
                btn.Click += delegate(object sender,RoutedEventArgs e) {
                    kind=Array.IndexOf(types,(Button)sender); Filter();
                };
            search.TextChanged += delegate { Filter(); };
            list.SelectionChanged += delegate { Selection(); };
            B("Lang").Click += delegate { zh=!zh; Render(); };
            B("Demo").Click += delegate { if(demo) Scan(null); else Sample(); };
            B("Reset").Click += delegate {
                if(demo) Scan(null); else { baseline=null; mode=kind=0; search.Clear(); Render(); }
            };
            B("Load").Click += delegate { Choose(); };
            B("Save").Click += delegate { Save(); };
            B("Refresh").Click += delegate { Scan(baseline); };
            Render();
        }

        void Sample()
        {
            demo=true; mode=kind=0;
            baseline=DemoData.Make(false);
            now=DemoData.Make(true);
            search.Clear();
            Render();
        }

        async void Scan(Snapshot prior)
        {
            if (busy) return;
            busy=true;
            Render();
            try
            {
                Snapshot captured = await Task.Run(()=>Collect.Local());
                if (captured.Entries.Count==0) throw new InvalidDataException("Empty scan");
                bool newSource=prior!=baseline || demo;
                demo=false; baseline=prior; now=captured;
                if (newSource) { mode=kind=0; search.Clear(); }
            }
            catch (Exception)
            {
                Alert(L("读取失败，未更新当前视图。请检查本机 WMI 及任务计划服务。","Scan failed. View unchanged. Check local WMI and Task Scheduler."));
            }
            finally { busy=false; Render(); }
        }

        void Choose()
        {
            var dlg=new OpenFileDialog{Filter="BootDelta (*.bootdelta.json)|*.bootdelta.json|JSON (*.json)|*.json",
                Title=L("选择同一电脑和用户的历史快照","Choose a capture from this user and PC")};
            if(dlg.ShowDialog(root)!=true) return;
            try
            {
                Snapshot chosen=Snapshot.Read(dlg.FileName);
                Scan(chosen);
            }
            catch(Exception)
            {
                Alert(L("无法读取该文件。请选择 BootDelta 1 号格式的完整快照（最大 16 MiB）。",
                        "Use a valid BootDelta schema 1 snapshot of at most 16 MiB."));
            }
        }
        void Save()
        {
            if(now==null || demo || busy) return;
            var dlg=new SaveFileDialog{Filter="BootDelta (*.bootdelta.json)|*.bootdelta.json",
                Title=L("保存当前快照（使用新文件名）","Save current snapshot under a new name"),
                DefaultExt=".bootdelta.json",OverwritePrompt=false,
                FileName="BootDelta-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".bootdelta.json"};
            if(dlg.ShowDialog(root)!=true) return;
            try
            {
                now.Save(dlg.FileName);
                T("StatusLine",L("快照已保存。下次点击「对比快照」并选择此文件。请勿公开真实快照。",
                        "Saved. Next time choose Compare snapshot and open this file. Keep real snapshots private."));
            }
            catch(Exception)
            {
                Alert(L("保存失败。请使用可写位置和新的文件名，旧快照不会被覆盖。",
                        "Could not save. Choose a writable location and an unused filename."));
            }
        }
        void Alert(string text) { MessageBox.Show(root,text,"BootDelta",MessageBoxButton.OK,MessageBoxImage.Information); }

        void Render()
        {
            bool compare=baseline!=null;
            B("Lang").Content=L("English","中文");
            B("Load").Content=L("对比快照","Compare snapshot");
            B("Refresh").Content=L("刷新","Refresh");
            B("Save").Content=L("保存快照","Save snapshot");
            B("Demo").Content=demo ? L("返回本机","Back to PC") : L("示例对比","Try demo");
            B("Reset").Content=L("退出对比","Close comparison");
            B("Reset").Visibility=compare && !demo ? Visibility.Visible : Visibility.Collapsed;
            B("Demo").Visibility=compare && !demo ? Visibility.Collapsed : Visibility.Visible;
            B("Save").IsEnabled=now!=null && !busy && !demo;
            B("Refresh").IsEnabled=!busy && !demo;
            B("Demo").IsEnabled=B("Reset").IsEnabled=B("Load").IsEnabled=!busy;
            T("ReadOnly", demo?L("示例数据 · 非本机","Demo · synthetic data"):L("本机只读","Local · read-only"));
            T("TitleLine", busy?L("正在读取系统…","Reading Windows…"):
                (compare?L("启动变化对比","Startup comparison"):L("启动项概览","Startup overview")));
            string time="";
            if(now!=null) {
                if(compare) {
                    string boot = now.BootUtc=="" || baseline.BootUtc=="" ? L("启动时间未知","Boot time unavailable") :
                        (now.BootUtc==baseline.BootUtc ? L("同一次启动","Same boot") : L("不同启动时间","Different boots"));
                    time=Clock(baseline.CapturedUtc)+"    →    "+Clock(now.CapturedUtc)+"     /     "+boot;
                } else time=L("采集于 ","Scan  ")+Clock(now.CapturedUtc)+L("     /     系统启动于 ","     /     Boot  ")+Clock(now.BootUtc);
            }
            T("When",time);
            At<TextBlock>("When").ToolTip = time;
            T("Hint",L("搜索名称、状态或触发条件","Search names, states or schedules"));
            AutomationProperties.SetName(search,At<TextBlock>("Hint").Text);
            T("ColTag",compare?L("变化","Change"):L("类型","Type"));
            T("ColName",L("名称与来源","Name and source"));
            T("ColOld",compare?L("基准快照","Baseline"):L("启动配置","Configuration"));
            T("ColNew",compare?L("当前快照","Current"):L("运行状态","Activity"));
            var notes=new List<string>();
            if (now!=null) notes.AddRange(now.Incomplete);
            if (compare) notes.AddRange(baseline.Incomplete);
            var sections=notes.Distinct().Select(v=>v=="Task"?L("计划任务","tasks"):v=="Service"?L("服务","services"):L("登录项","sign-in"));
            string msg=demo ? L("演示使用虚构数据。点击「返回本机」重新读取电脑状态。","Fictional data. Return to your PC to take a live snapshot.") :
                (compare ? L("仅状态变化不代表配置改变。* 登录标记请在 Windows 设置中复核。",
                             "State changes do not imply configuration changes. * Confirm sign-in markers in Settings.") :
                L("先保存快照。重启或更新软件后，再打开此文件对比。* 登录标记以 Windows 设置为准。",
                  "Save a snapshot, then compare after restart. * Confirm sign-in markers in Windows Settings."));
            if(notes.Count!=0) msg=L("读取不全：","Incomplete: ")+String.Join(", ",sections)+
                L("。缺失项按待核实处理。"," · Missing entries in partial scans are unverified.");
            if(busy) msg=L("仅查询服务、计划任务和登录项。","Reading services, tasks and sign-in entries.");
            T("StatusLine",msg);
            At<TextBlock>("StatusLine").Foreground=Brush(notes.Count>0?"#9E5000":"#49616C");
            view=now==null?new List<DisplayRow>():Delta.Compare(baseline,now).Select(x=>new DisplayRow(x,zh,compare)).ToList();
            Filter();
        }

        static Brush Brush(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
        void StyleButtons(Button[] bar, string[] labels, int selected)
        {
            for(int i=0;i<bar.Length;i++)
            {
                bar[i].Content=labels[i];
                bar[i].Background=i==selected?Brush("#153D47"):Brush("#00FFFFFF");
                bar[i].Foreground=i==selected?Brush("#FFFFFF"):Brush("#425D66");
            }
        }
        void Filter()
        {
            string term=search.Text.Trim();
            At<TextBlock>("Hint").Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            var eligible=view.Where(r=>(kind==0 || r.Data.Current.Kind==sources[kind]) &&
                (term=="" || r.Search.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
            int changed=eligible.Count(r=>r.Data.IsConfig);
            int runtime=eligible.Count(r=>r.Data.Type==Change.Activity);
            int unknown=eligible.Count(r=>r.Data.Type==Change.Unknown);
            for(int i=1;i<4;i++) modes[i].Visibility=baseline==null || (i==3 && unknown==0 && mode!=3)?
                Visibility.Collapsed:Visibility.Visible;
            StyleButtons(modes,new []{L("全部  ","All  ")+eligible.Count,L("配置变化  ","Config  ")+changed,
                L("仅状态变化  ","State only  ")+runtime,L("待核实  ","Unverified  ")+unknown},mode);
            StyleButtons(types,new []{L("全部类型","All types"),L("服务","Services"),L("计划任务","Tasks"),L("登录项","Sign-in")},kind);
            var rows=eligible.Where(x=>mode==0 || (mode==1 && x.Data.IsConfig) ||
                (mode==2 && x.Data.Type==Change.Activity) || (mode==3 && x.Data.Type==Change.Unknown)).ToList();
            list.ItemsSource=rows;
            if(rows.Count>0) list.ScrollIntoView(rows[0]);
            T("Empty",rows.Count>0 ? "" : busy ? L("读取中…","Scanning…") : L("没有符合条件的记录","No matching entries"));
            Selection();
        }

        void Selection()
        {
            DisplayRow row=list.SelectedItem as DisplayRow;
            string doc=row==null?list.Items.Count+L(" 项    ·    点击任意一行查看完整内容。"," rows    ·    Select a row for details."):row.Details;
            var status=At<TextBlock>("Foot");
            status.Text=doc;
            status.MaxHeight=86;
            status.TextTrimming=TextTrimming.CharacterEllipsis;
            status.ToolTip=row==null?null:doc;
        }

        // Offscreen render for maintainers. This mode never touches live system data.
        void Preview(string file)
        {
            zh = !file.EndsWith("-en.png", StringComparison.OrdinalIgnoreCase);
            Sample();
            if (view.Count!=8 || view.Count(x=>x.Data.IsConfig)!=5) throw new InvalidOperationException();
            mode=2; Filter();
            if(list.Items.Count!=2)throw new InvalidOperationException();
            mode=0; search.Text="atlas";
            if(list.Items.Count!=1)throw new InvalidOperationException();
            search.Clear();
            var panel=(FrameworkElement)root.Content;
            panel.Measure(new Size(1096,714));
            panel.Arrange(new Rect(0,0,1096,714));
            panel.UpdateLayout();
            var pixels=new RenderTargetBitmap(1096,714,96,96,PixelFormats.Pbgra32);
            pixels.Render(panel);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(pixels));
            using (var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write)) png.Save(output);
        }
    }
}
