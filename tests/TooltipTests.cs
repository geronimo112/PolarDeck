using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace NT1Desk
{
    // Regression for v1.0.0. Measuring the hint text alone does not instantiate the deferred
    // ControlTemplate. Test the actual ToolTip, its contents and the Windows popup lifecycle.
    internal static class TooltipTests
    {
        static int templates,rich,opened;
        internal static IEnumerable<FrameworkElement> Elements(DependencyObject root)
        {
            var fe=root as FrameworkElement;
            if(fe!=null)yield return fe;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var child in Elements(VisualTreeHelper.GetChild(root,i)))yield return child;
        }
        static void MeasureTip(ToolTip t,string label)
        {
            t.Style=(Style)Application.Current.FindResource(typeof(ToolTip));
            t.ApplyTemplate();
            t.Measure(new Size(800,600));
            t.Arrange(new Rect(t.DesiredSize));
            t.UpdateLayout();
            Tests.Check(t.ActualWidth>0&&t.ActualWidth<=341&&t.ActualHeight>0,"tip layout "+label);
            Tests.Check(VisualTreeHelper.GetChildrenCount(t)>0,"tip template "+label);
            var blocks=Elements(t).OfType<TextBlock>().ToArray();
            Tests.Check(blocks.Length>0,"tip body "+label);
            if(t.Content is string)
            {
                Tests.Check(blocks.Any(b=>b.Text==(string)t.Content),"plain text retained "+label);
                Tests.Check(blocks.Any(b=>b.TextWrapping==TextWrapping.Wrap),"ordinary tip wraps "+label);
            }
            else
            {
                Tests.Check(blocks.Length>=4&&blocks.All(b=>b.ActualHeight>0),"detailed tip content "+label);
                rich++;
            }
            templates++;
        }
        internal static void CheckPage(FrameworkElement root,Page page)
        {
            foreach(var element in Elements(root).Where(x=>x.ToolTip!=null).ToArray())
            {
                var holder=element.ToolTip;
                var tip=holder as ToolTip??new ToolTip{Content=holder};
                MeasureTip(tip,page.ToString()+" / "+element.GetType().Name);
            }
        }
        internal static void NativePopups()
        {
            // No microphone, focus or pointer input. A transparent owner keeps the test off the desktop.
            var button=new Button{Content="probe",Width=150,Height=28};
            var owner=new Window{WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,
                AllowsTransparency=true,Opacity=0,IsHitTestVisible=false,Focusable=false,Left=-8000,Top=-8000,
                WindowStartupLocation=WindowStartupLocation.Manual,Width=200,Height=60,Content=button};
            owner.Show();
            try
            {
                foreach(bool night in new[]{false,true})
                {
                    U.Theme(night);
                    var actual=new List<ToolTip>();
                    var label=new string('声',86)+"\n这行位于换行符之后。";
                    var normal=new ToolTip{Content=label};
                    actual.Add(normal);
                    foreach(var p in Codec.Keys)
                    {
                        Hint.For(p).Attach(button,Hint.Mark(Codec.Def(p),Quick.Reference(p)));
                        actual.Add((ToolTip)button.ToolTip);
                    }
                    foreach(var tip in actual)
                    {
                        tip.Opacity=0;tip.HasDropShadow=false;tip.IsHitTestVisible=false;
                        tip.Placement=PlacementMode.Bottom;tip.PlacementTarget=button;
                        button.ToolTip=tip;
                        for(int cycle=0;cycle<2;cycle++)
                        {
                            tip.IsOpen=true;
                            tip.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,(Action)delegate{});
                            Tests.Check(tip.IsOpen&&tip.IsLoaded&&PresentationSource.FromVisual(tip)!=null,"native ToolTip opened");
                            Tests.Check(tip.ActualHeight>40&&tip.ActualWidth>50&&tip.ActualWidth<=342,"native tip bounds "+tip.RenderSize);
                            Tests.Check(tip.Template!=null&&tip.Template==((Style)Application.Current.FindResource(typeof(ToolTip))).Setters.OfType<Setter>().Single(s=>s.Property==Control.TemplateProperty).Value,"production template");
                            if(tip==normal)Tests.Check(tip.ActualHeight>=74,"long native tip wraps");
                            tip.IsOpen=false;
                            tip.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,(Action)delegate{});
                            Tests.Check(!tip.IsOpen,"native ToolTip closed");
                            opened++;
                        }
                    }
                }
            }
            finally{owner.Close();}
            Console.WriteLine("PASS {0} full tooltip templates ({1} detailed) and {2} native popup opens and closes",templates,rich,opened);
        }
    }
}
