using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static FrameworkElement Heading(string title,string hint=null)
        {
            return U.V(U.Text(title,16.5,"Ink",true),hint==null?null:U.Above(U.Paragraph(hint,12.5,"Dim"),4));
        }
        static Button Compact(string name,Action action,bool selected=false)
        {
            var btn=U.Btn(name,action,selected?"BlueWash":"Control",selected?"Blue":"Ink");
            btn.Padding=new Thickness(10,2,10,2);btn.MinHeight=29;btn.FontSize=12.5;
            return btn;
        }
        static FrameworkElement Choice(string label,string hint,string[] names,int selected,Action<int> changed,double width)
        {
            var options=U.Segments(names,selected,changed);
            options.Width=width;AutomationProperties.SetName(options,label);
            return SettingRow(label,hint,options);
        }
        static FrameworkElement SettingRow(string label,string hint,FrameworkElement control)
        {
            var title=U.Text(label,14,"Ink",true);
            var desc=hint==null?null:U.Above(U.Paragraph(hint,12.5,"Dim"),4);
            control.VerticalAlignment=VerticalAlignment.Center;
            var caption=U.V(title,desc);
            caption.VerticalAlignment=VerticalAlignment.Center;
            return U.Row(U.Right(caption,16),control);
        }
        FrameworkElement FlagSetting(string label,string hint,string key,bool redraw=false)
        {
            return SettingRow(label,hint,U.Switch(label,edit[key]!=0,delegate(bool on){
                edit[key]=on?1:0;DeviceEdited();if(redraw)DrawHub(true);
            }));
        }
        static string Millimetres(int n){return (n*.01).ToString("0.00",CultureInfo.InvariantCulture)+" mm";}
        static string Unitless(int n){return n.ToString(CultureInfo.InvariantCulture);}
        static int Bounded(int x,int lo,int hi){return Math.Max(lo,Math.Min(hi,x));}

        // A normalized Rail handles the entire track. Integer stops avoid accumulating
        // floating point drift, including at the two sensor DPI step boundaries.
        FrameworkElement Adjust(string label,int value,int min,int max,int step,Func<int,string> format,Action<int> change,
            string hint=null,bool mixed=false,int divisor=1,bool inline=false)
        {
            int[] stops=Enumerable.Range(0,1+(max-min)/step).Select(i=>min+i*step).ToArray();
            return AdjustStops(label,value,stops,format,change,hint,mixed,divisor,inline);
        }
        FrameworkElement AdjustStops(string label,int value,int[] stops,Func<int,string> format,Action<int> change,
            string hint=null,bool mixed=false,int divisor=1,bool inline=false)
        {
            int end=stops.Length-1;
            int pos=Array.IndexOf(stops,value);
            if(pos<0)pos=Bounded(~Array.BinarySearch(stops,value),0,end);
            var rail=new Rail{SmallChange=1.0/end,LargeChange=10.0/end,Value=(double)pos/end};
            var caption=U.Text(label,14,"Ink",true);
            var pill=Compact(mixed?"多值":format(value),delegate{},true);
            pill.MinWidth=76;
            pill.ToolTip="点击输入精确数值";
            AutomationProperties.SetName(rail,label);
            AutomationProperties.SetHelpText(rail,hint??"方向键微调，按住 Shift 加快。");
            AutomationProperties.SetName(pill,"输入"+label);
            Action<int> set=delegate(int index){
                if(index==pos&&!mixed&&value==stops[index])return;
                mixed=false;pos=index;value=stops[pos];pill.Content=format(value);
                AutomationProperties.SetItemStatus(rail,format(value));
                change(value);
            };
            rail.ValueChanged+=delegate{set(Bounded((int)Math.Round(rail.Value*end),0,end));};
            rail.Nudge=delegate(int delta){rail.Value=(double)Bounded(pos+delta,0,end)/end;};
            rail.End=delegate{rail.Value=(double)pos/end;FinishAdjustment();};
            pill.Click+=delegate{EnterSetting(label,value,stops,divisor,format,delegate(int index){
                set(index);rail.Value=(double)pos/end;
            });
            };
            if(inline)
            {
                pill.MinWidth=68;return U.Row(U.Right(rail,10),pill);
            }
            return U.V(U.Row(caption,pill),U.Above(rail,4),hint==null?null:U.Above(U.Paragraph(hint,12.5,"Dim"),2));
        }
        void EnterSetting(string label,int value,int[] stops,int divisor,Func<int,string> format,Action<int> accept)
        {
            int end=stops.Length-1;
            var text=new TextBox{Text=(value/(double)divisor).ToString("0.##",CultureInfo.InvariantCulture),
                FontSize=16,Height=37,Foreground=U.B("Ink"),Background=U.B("Inset"),BorderBrush=U.B("Rule"),
                CaretBrush=U.B("Blue"),Padding=new Thickness(9,4,9,4),VerticalContentAlignment=VerticalAlignment.Center,MaxLength=10};
            var problem=U.Text("",12,"Red");
            AutomationProperties.SetName(text,label);
            Action done=delegate{
                decimal typed;int found=-1;
                if(decimal.TryParse(text.Text.Trim(),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out typed)
                    &&typed*divisor>=int.MinValue&&typed*divisor<=int.MaxValue&&typed*divisor==decimal.Truncate(typed*divisor))
                    found=Array.IndexOf(stops,(int)(typed*divisor));
                if(found<0){problem.Text="请按设备支持的步长输入。";return;}
                Dismiss();accept(found);
            };
            text.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;done();}};
            string stepHint=stops.Length>2&&stops[1]-stops[0]==stops[end]-stops[end-1]?
                "，步长 "+((stops[1]-stops[0])/(double)divisor).ToString("0.##",CultureInfo.InvariantCulture):"";
            ShowSheet(label,U.V(U.Paragraph(format(stops[0])+" 至 "+format(stops[end])+stepHint),U.Above(text,10),
                U.Above(problem,6),U.Above(DialogActions(U.Btn("确定",done,"Primary","White")),12)),380);
            text.Focus();text.SelectAll();
        }
        FrameworkElement AdjustValue(string title,string key,int min,int max,int step,Func<int,string> format,string description=null)
        {
            return Adjust(title,edit[key],min,max,step,format,delegate(int v){edit[key]=v;DeviceEdited();},description);
        }
    }
}
