using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static Rect BoundsIn(FrameworkElement item,Visual ancestor)
        {
            return item.TransformToAncestor(ancestor).TransformBounds(new Rect(item.RenderSize));
        }

        // Measure the actual WPF templates, including the gutters between
        // hit targets. Scrollable content can extend beyond the viewport.
        void CheckTuningTargets()
        {
            var tree=TooltipTests.Elements(keyControls).ToArray();
            var panels=tree.OfType<Border>().Where(b=>b.Background==U.B("Inset")&&b.Padding.Left>0)
                .Select(b=>BoundsIn(b,keyControls)).OrderBy(b=>b.Left).ToArray();
            AssertHub(panels.Length==3&&panels[1].Left-panels[0].Right>=12&&panels[2].Left-panels[1].Right>=12,
                "separate switch, actuation and rapid trigger panels");
            var targets=tree.Where(t=>t is Button||t is ToggleButton||t is KeyDial).ToArray();
            var rects=targets.Select(t=>BoundsIn(t,keyControls)).ToArray();
            for(int i=0;i<rects.Length;i++)
            {
                var r=rects[i];
                AssertHub(r.Height>=24&&panels.Count(p=>p.Contains(r))==1,"tuning target contained in one panel");
                for(int j=0;j<i;j++)
                {
                    var overlap=Rect.Intersect(r,rects[j]);
                    AssertHub(overlap.IsEmpty||overlap.Width<.1||overlap.Height<.1,"independent tuning hit targets");
                }
            }
            var badge=switchView.StateBadge;
            AssertHub(badge.Width>=52&&badge.Left>=0&&badge.Right<=switchView.ScaleX-41.9,"status clears bottom ruler label");
            AssertHub(switchView.Handle.Width>=91&&switchView.Handle.Right<switchView.ActualWidth,"AP label has room");
            foreach(var rail in tree.OfType<KeyDial>())
            {
                AssertHub(!TooltipTests.Elements(rail).OfType<Border>().Any(b=>b.BorderThickness.Left>0),
                    "slider focus stays on the thumb");
            }
            var mode=tree.OfType<Border>().Single(b=>AutomationProperties.GetName(b)=="快速触发模式");
            var buttons=TooltipTests.Elements(mode).OfType<Button>().ToArray();
            AssertHub(buttons.Length==2&&buttons.All(b=>b.Effect==null&&b.FocusVisualStyle!=null),
                "crisp segmented labels and keyboard cues");
            var action=tree.OfType<Button>().FirstOrDefault(b=>new[]{"分开调节","合并调节","全部关闭"}.Contains(b.Content as string));
            if(action!=null)
            {
                var toggle=tree.OfType<ToggleButton>().Single(t=>AutomationProperties.GetName(t)=="快速触发 RT");
                var link=BoundsIn(action,keyControls);
                AssertHub(link.Top-BoundsIn(toggle,keyControls).Bottom>=6&&link.Left-BoundsIn(mode,keyControls).Right>=10,
                    "rapid action clear of switch and mode selector");
            }
        }

        void CheckTriggerLayout()
        {
            var originalDpi=VisualTreeHelper.GetDpi(root);
            int oldTab=tab;
            try
            {
                tab=1;ResetKeySelection();
                foreach(double scale in new[]{1,1.25,1.5,1.75,2})
                {
                    VisualTreeHelper.SetRootDpi(root,new DpiScale(scale,scale));
                    edit=current.Copy();DrawHub();
                    double firstWidth=0;
                    foreach(string variant in new[]{"joined","split","adaptive","off","mixed"})
                    {
                        if(variant=="split"){edit["split"]=1;BuildKeyEditor();}
                        if(variant=="adaptive")
                        {
                            foreach(int k in selectedKeys)edit["adaptive"+k]=1;
                            BuildKeyEditor();
                        }
                        if(variant=="off"){edit=current.Copy();PickKeys(new[]{0});}
                        if(variant=="mixed")PickKeys(Enumerable.Range(0,Made68.Count));
                        LayoutAt(1076,804);
                        if(firstWidth==0)firstWidth=keyControls.ActualWidth;
                        AssertHub(productScroll.ComputedVerticalScrollBarVisibility!=Visibility.Visible&&
                            Math.Abs(keyControls.ActualWidth-firstWidth)<1,"stable width "+variant+" at "+scale);
                        CheckTuningTargets();
                        LayoutAt(904,610);
                        CheckTuningTargets();
                        if(variant=="adaptive")AssertHub(!switchView.Focusable&&!FindDistance("dead").IsEnabled,
                            "keyboard navigation skips automatic controls");
                    }
                    ResetKeySelection();tab=9;DrawHub();LayoutAt(1076,804);
                    AssertHub(productScroll.ComputedVerticalScrollBarVisibility!=Visibility.Visible,
                        "switch type grid fits without a fractional scrollbar at "+scale);
                    tab=1;
                }
                tab=7;DrawHub();LayoutAt(1076,804);
                var label=TooltipTests.Elements(productScroll).OfType<Button>().Single(b=>(b.Content as string)=="行程 mm");
                var frame=TooltipTests.Elements(productScroll).OfType<Border>()
                    .Single(b=>b.Child is UniformGrid&&b.IsAncestorOf(label));
                AssertHub(frame.ActualHeight-label.ActualHeight<=8,"single-line selector stays compact beside wrapped caption");
                tab=1;
                DrawHub();
                LayoutAt(1310,960);
                ParameterHelp();
                LayoutAt(1310,960);
                var body=TooltipTests.Elements(overlay).OfType<ScrollViewer>().Single();
                double large=body.ViewportHeight;
                LayoutAt(904,610);
                var close=TooltipTests.Elements(overlay).OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="返回");
                var box=BoundsIn(body,overlay);
                AssertHub(large>body.ViewportHeight&&body.ScrollableHeight>0&&box.Bottom<=overlay.ActualHeight-22&&
                    BoundsIn(close,overlay).Top>=22&&BoundsIn(close,overlay).Bottom+12<=box.Top,
                    "shrinking an open sheet preserves title, close button and scrolling");
                Dismiss();
                AssertHub(current.Same(edit)&&!SavingChanges,"layout checks cannot edit the keyboard");
            }
            finally
            {
                if(overlay!=null)Dismiss();
                VisualTreeHelper.SetRootDpi(root,originalDpi);
                tab=oldTab;edit=current.Copy();ResetKeySelection();DrawHub();
            }
            Console.WriteLine("PASS trigger hit targets, mode changes, 100-200% DPI and open sheet resize");
        }
    }
}
