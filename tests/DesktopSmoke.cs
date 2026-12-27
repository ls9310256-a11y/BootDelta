using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

namespace BootDelta
{
    // Compiled only into the test runner. No native dialogs are opened.
    public sealed partial class Desktop
    {
        void Verify(bool condition,string label)
        {
            if (!condition) throw new InvalidOperationException("UI: "+label);
            Console.WriteLine("ok  "+label);
        }

        internal void Exercise(string localCapture)
        {
            Sample();
            Verify(!B("Save").IsEnabled && list.Items.Count==8, "demo cannot be saved as real data");
            B("ShowConfig").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Verify(list.Items.Count==5,"config filter");
            B("Tasks").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Verify(list.Items.Count==2,"combine source + change filter");
            search.Text="orbit";
            Verify(list.Items.Count==1,"search by name");
            list.SelectedIndex=0;
            Verify(At<TextBlock>("Foot").Text.Contains("Orbit Update"),"selected row details");
            B("Lang").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Verify(list.Items.Count==1,"language retains search");
            search.Clear();
            demo=false; mode=kind=0; baseline=null;
            now=DemoData.Make(false); Render();
            Verify(B("Save").IsEnabled && list.Items.Count==7 && modes[1].Visibility==Visibility.Collapsed,
                "initial inventory");
            now.Miss("Task"); Render();
            Verify(At<TextBlock>("StatusLine").Text.Contains(zh ? "读取不全":"Incomplete"),"partial scan warning");
            if (!String.IsNullOrEmpty(localCapture))
            {
                baseline = Snapshot.Read(localCapture);
                now = Task.Run(()=>Collect.Local()).GetAwaiter().GetResult();
                Render();
                Verify(list.Items.Count>0 && now.BootUtc!="" && now.Entries.Count>0,"real background scan + saved baseline");
                foreach (var source in Snapshot.Kinds)
                    Console.WriteLine("  {0}: {1} observed, {2} unverified",source,
                        now.Entries.Count(x=>x.Kind==source),view.Count(x=>x.Data.Current.Kind==source && x.Data.Type==Change.Unknown));
                Console.WriteLine("  Config differences: {0}; state only: {1}",view.Count(x=>x.Data.IsConfig),
                    view.Count(x=>x.Data.Type==Change.Activity));
            }
        }
    }

    class DesktopSmoke
    {
        [STAThread]
        static void Main(string[] args)
        {
            var app=new Application();
            new Desktop().Exercise(args.Length==0 ? null:args[0]);
            app.Shutdown();
        }
    }
}
