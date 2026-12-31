using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Shapes;
using System.Windows.Media.Effects;
using Path=System.Windows.Shapes.Path;

namespace NT1Desk
{
    internal static class U
    {
        public static readonly FontFamily Typeface=new FontFamily("Segoe UI, Microsoft YaHei UI");
        public static readonly FontFamily Numerals=new FontFamily("Segoe UI, Microsoft YaHei UI");
        public static bool Dark;
        static readonly Dictionary<string,SolidColorBrush> colors=new Dictionary<string,SolidColorBrush>();
        public static void Theme(bool dark)
        {
            Dark=dark;colors.Clear();
            string[,] palette={
                {"Background","#FFFFFF","#1E1E20"},{"Sidebar","#F3F3F5","#28282B"},
                {"SideTop","#F4F4F6","#29292C"},{"SideBottom","#F1F1F3","#28282A"},
                {"Surface","#FFFFFF","#1E1E20"},{"Inset","#F6F6F7","#2C2C2E"},
                {"Control","#EEEEF0","#39393C"},{"RailBase","#DFDFE3","#4B4B50"},
                {"Rule","#E5E5E7","#39393C"},{"Divider","#DDDDDF","#3A3A3C"},
                {"Ink","#1D1D1F","#F5F5F7"},{"Muted","#525257","#CDCDD1"},
                {"Dim","#68686F","#ACACB2"},{"Blue","#006BD6","#55A7FF"},
                {"Primary","#0074E8","#0A70D9"},{"Focus","#67AAEB","#87BCFF"},
                {"BlueWash","#EDF4FE","#233349"},{"SwitchOn","#007AFF","#0A84FF"},
                {"ActiveNav","#E2E3E7","#424247"},{"Off","#C8C8CD","#5F5F66"},
                {"Green","#207B55","#6ED5A5"},{"GreenWash","#EEF6F2","#20352C"},
                {"Orange","#92520F","#F2B66D"},{"Amber","#45464B","#F0F0F2"},
                {"OrangeWash","#FFF5E6","#403225"},{"Purple","#006BD6","#55A7FF"},
                {"PurpleWash","#F1F1F3","#333337"},{"Red","#BF343A","#FF878B"},
                {"RedWash","#FEEBED","#49282D"},{"Hover","#000000","#FFFFFF"},
                {"PlotIn","#858890","#A4A6AD"},{"PlotOut","#007AFF","#409CFF"},
                {"Target","#D9F0E3","#224739"},{"TargetKey","#51A776","#65C88D"},{"Over","#FBE9E3","#532E2B"},
                {"Grid","#EDEDEF","#38383C"},{"Clear","#00000000","#00000000"},
                {"White","#FFFFFF","#FFFFFF"},{"Black","#101014","#101014"}
            };
            var resources=new ResourceDictionary();
            for(int i=0;i<palette.GetLength(0);i++)resources[palette[i,0]]=colors[palette[i,0]]=Solid(palette[i,dark?2:1]);
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            Application.Current.Resources=resources;
        }
        public static SolidColorBrush Solid(string value)
        {
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));brush.Freeze();return brush;
        }
        public static SolidColorBrush B(string name)
        {
            SolidColorBrush brush;
            if(!colors.TryGetValue(name,out brush))colors.Add(name,brush=Solid(name));
            return brush;
        }
        public static LinearGradientBrush Gradient(string from,string to,double angle)
        {
            var b=new LinearGradientBrush(B(from).Color,B(to).Color,angle);b.Freeze();return b;
        }
        public static T Space<T>(T item,double l,double t,double r,double b) where T:FrameworkElement
        { item.Margin=new Thickness(l,t,r,b);return item; }
        public static T Above<T>(T item,double height) where T:FrameworkElement
        {return Space(item,0,height,0,0);}
        public static T Right<T>(T item,double width) where T:FrameworkElement
        {return Space(item,0,0,width,0);}
        public static TextBlock Text(string value,double size=14,string color="Ink",bool bold=false)
        {
            var t=new TextBlock{Text=value,FontFamily=Typeface,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=B(color),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
            if(bold&&value!=null&&value.Any(c=>c>=0x4e00&&c<0xa000))t.FontWeight=FontWeights.Bold;
            return t;
        }
        public static TextBlock Paragraph(string s,double size=13,string color="Muted")
        {
            var t=Text(s,size,color);
            t.TextWrapping=TextWrapping.Wrap;t.LineHeight=Math.Ceiling(size*1.58);return t;
        }
        public static StackPanel H(params UIElement[] items)
        {
            var p=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            foreach(var item in items)if(item!=null)p.Children.Add(item);
            return p;
        }
        public static StackPanel V(params UIElement[] items)
        {
            var p=new StackPanel();
            foreach(var item in items)if(item!=null)p.Children.Add(item);
            return p;
        }
        public static Grid Row(UIElement left,UIElement right)
        {
            var g=new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            g.Children.Add(left);Grid.SetColumn(right,1);g.Children.Add(right);return g;
        }
        public static Grid Cols(double gap,params FrameworkElement[] elements)
        {
            var g=new Grid();
            for(int i=0;i<elements.Length;i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition());
                var host=new Border{Child=elements[i],Margin=new Thickness(i==0?0:gap/2,0,i==elements.Length-1?0:gap/2,0)};
                Grid.SetColumn(host,i);g.Children.Add(host);
            }
            return g;
        }
        public static Border Rule(double gap=14) {return Space(new Border{Height=1,Background=B("Rule")},0,gap,0,gap);}
        public static Border Box(UIElement child,string color="Surface",double radius=15,double px=18,double py=16)
        {
            return new Border{Child=child,Background=B(color),CornerRadius=new CornerRadius(radius),Padding=new Thickness(px,py,px,py)};
        }
        public static Border Card(UIElement content,double px=20,double py=18)
        {
            return Box(content,"Clear",0,0,0);
        }
        public static DropShadowEffect Shadow(double blur=7,double opacity=.08)
        { return new DropShadowEffect{Color=B("#152C4F").Color,BlurRadius=blur,ShadowDepth=2,Direction=270,Opacity=opacity}; }
        public static Border Dot(string key,double size=7)
        {return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size),Background=B(key),VerticalAlignment=VerticalAlignment.Center};}
        public static Button Btn(object content,Action click,string bg="Control",string ink="Ink",string tooltip=null)
        {
            var b=new Button{Content=content,Background=B(bg),Foreground=B(ink),FontFamily=Typeface,FontWeight=FontWeights.Medium};
            b.Click+=delegate{click();};
            if(tooltip!=null) {b.ToolTip=tooltip;AutomationProperties.SetName(b,tooltip);}
            return b;
        }
        public static Button IconBtn(string icon,string title,Action action,string bg="Clear",string color="Muted",int size=17)
        {
            var btn=Btn(Icon(icon,color,size),action,bg,color,title);
            btn.Width=33;btn.Height=32;btn.Padding=new Thickness(0);return btn;
        }
        public static Button ActionBtn(string icon,string label,Action action,bool primary=false)
        {
            var ink=primary?"White":"Ink";
            var b=Btn(H(Right(Icon(icon,ink,16),6),Text(label,13,ink,true)), action,primary?"Primary":"Control",ink);
            b.MinHeight=35;AutomationProperties.SetName(b,label);return b;
        }
        public static ToggleButton Switch(string name,bool value,Action<bool> change)
        {
            var b=new ToggleButton{Style=(Style)Application.Current.Resources["Switch"],IsChecked=value,ToolTip=name};
            b.Click+=delegate{change(b.IsChecked==true);};AutomationProperties.SetName(b,name);
            return b;
        }
        public static Border Segments(string[] labels,int active,Action<int> action,out Action<int> select)
        {
            var grid=new UniformGrid{Rows=1,Columns=labels.Length};
            var btns=new List<Button>();
            var container=Box(grid,"Control",10,2,3);
            // A two-line caption in the adjacent column must not stretch
            // the selector's background beyond its single row of buttons.
            container.VerticalAlignment=VerticalAlignment.Center;
            int lastSelection=Int32.MinValue;
            Action<int> sync=delegate(int n){
                if(lastSelection==n)return;
                lastSelection=n;
                for(int i=0;i<btns.Count;i++)
                {
                    bool chosen=i==n;
                    var b=btns[i];
                    b.Background=B(chosen?(Dark?"#565B65":"White"):"Clear");
                    b.Foreground=B(chosen?"Ink":"Muted");
                    b.FontWeight=chosen?FontWeights.SemiBold:FontWeights.Normal;
                    AutomationProperties.SetItemStatus(b,chosen?"已选择":"未选择");
                }
            };
            for(int i=0;i<labels.Length;i++)
            {
                int k=i;
                var b=Btn(labels[i],delegate{sync(k);action(k);});
                b.FontSize=13;b.Padding=new Thickness(5,1,5,1);b.MinHeight=26;b.Height=26;
                b.Margin=new Thickness(1,0,1,0);
                btns.Add(b);grid.Children.Add(b);
            }
            select=sync;sync(active);return container;
        }
        public static Border Segments(string[] labels,int active,Action<int> action)
        { Action<int> discard;return Segments(labels,active,action,out discard); }
        public static Border Tile(string name,string color,string fill,int side=33)
        { var b=Box(Icon(name,color,side*.57),fill,side*.29,0,0);b.Width=side;b.Height=side;return b; }
        public static UIElement Label(string icon,string name,string color="Blue",string bg="BlueWash")
        {return Text(name,15,"Ink",true);}

        public static FrameworkElement Icon(string key,string color="Ink",double size=18)
        {
            string d;
            switch(key)
            {
                case "overview":d="M4,3 H9 Q10,3 10,4 V10 H3 V4 Q3,3 4,3 Z M14,3 H20 Q21,3 21,4 V10 H14 Z M3,14 H10 V21 H4 Q3,21 3,20 Z M14,14 H21 V20 Q21,21 20,21 H14 Z";break;
                case "wave":d="M2 10V14 M6 6V18 M10 2V22 M14 7V17 M18 5V19 M22 10V14";break;
                case "gate":d="M2 12H5 L7 7 L10 18 L13 4 L16 15 L18 12H22 M4 3H20 M4 21H20";break;
                case "comp":d="M3 3V21H21 M6 17L13 9L21 6 M13 13V14 M13 17V18";break;
                case "tone":d="M5 3V12 M5 18V21 M12 3V6 M12 12V21 M19 3V14 M19 20V21 M2.5 12H7.5V17H2.5Z M9.5 6H14.5V11H9.5Z M16.5 14H21.5V19H16.5Z";break;
                case "save":d="M5 5Q5 3 7 3H17Q19 3 19 5V21L12 16L5 21Z M12 6V12 M9 9H15";break;
                case "presets":d="M5 7V5Q5 3 7 3H17Q19 3 19 5V7 M4 7H20Q22 7 22 9V19Q22 21 20 21H4Q2 21 2 19V9Q2 7 4 7 Z M9 11H15";break;
                case "receiver":d="M7 10V3Q7 2 8 2H16Q17 2 17 3V10 M10 5V6 M14 5V6 M6 10H18Q20 10 20 12V18Q20 21 17 21H7Q4 21 4 18V12Q4 10 6 10Z M10 16H14";break;
                case "gear":d="M9.6 2H14.4L15.2 4.8L17.2 5.9L20 5.3L22 9.2L20 11V13L22 14.8L20 18.7L17.2 18.1L15.2 19.2L14.4 22H9.6L8.8 19.2L6.8 18.1L4 18.7L2 14.8L4 13V11L2 9.2L4 5.3L6.8 5.9L8.8 4.8Z M15.5 12A3.5 3.5 0 1 1 8.5 12A3.5 3.5 0 1 1 15.5 12";break;
                case "mic":d="M8 6A4 4 0 0 1 16 6V11A4 4 0 0 1 8 11Z M4.5 10V11A7.5 7.5 0 0 0 19.5 11V10 M12 18.5V22 M8.5 22H15.5";break;
                case "mute":d="M2 2L22 22 M8 8V11Q8 15 12 15 M9 3Q10 2 12 2Q16 2 16 6V11 M4 10V11Q4 19 12 19Q15 19 17 17 M20 10V11Q20 13 19 14 M12 19V22 M9 22H15";break;
                case "undo":d="M10 5L4 11L10 17 M5 11H14Q20 11 20 17V19";break;
                case "redo":d="M14 5L20 11L14 17 M19 11H10Q4 11 4 17V19";break;
                case "refresh":d="M20 4V10H14 M20 10A8 8 0 1 0 19 16";break;
                case "update":d="M12 15V3 M7 8L12 3L17 8 M4 14V19Q4 21 6 21H18Q20 21 20 19V14";break;
                case "pencil":d="M4 15L16 3Q17 2 18 3L21 6Q22 7 21 8L9 20L3 21Z M14 5L19 10 M4 15L9 20";break;
                case "chord":d="M8 9H6A3 3 0 1 1 9 6V18A3 3 0 1 1 6 15H18A3 3 0 1 1 15 18V6A3 3 0 1 1 18 9Z";break;
                case "lockKey":d="M7 10V7A5 5 0 0 1 17 7V10M6 10H18Q20 10 20 12V19Q20 21 18 21H6Q4 21 4 19V12Q4 10 6 10Z M12 14V17";break;
                case "timeKey":d="M12 4A8.5 8.5 0 1 1 11.99 4 M12 8V13L15 15 M9 1.5H15 M18 6L20 4";break;
                case "toggleKey":d="M8 6H16A6 6 0 0 1 16 18H8A6 6 0 0 1 8 6 M16 9.5A2.5 2.5 0 1 1 15.99 9.5";break;
                case "depthKey":d="M3 7L12 2L21 7L12 12Z M3 12L12 17L21 12 M3 17L12 22L21 17";break;
                case "timeline":d="M3 4H13V8H3Z M8 11H18V15H8Z M15 18H21V21H15Z M4 12V21 M4 21H11";break;
                case "record":d="M12 2A10 10 0 1 1 11.99 2 M12 8A4 4 0 1 1 11.99 8";break;
                case "pause":d="M8 5V19 M16 5V19";break;
                case "play":d="M6 4L20 12L6 20Z";break;
                case "check":d="M4 12L9.5 17.5L20 6";break;
                case "down":d="M5 9L12 16L19 9";break;
                case "next":d="M9 5L16 12L9 19";break;
                case "back":d="M15 5L8 12L15 19";break;
                case "previousTrack":d="M5 5V19 M19 5L8 12L19 19Z";break;
                case "nextTrack":d="M19 5V19 M5 5L16 12L5 19Z";break;
                case "playPause":d="M3 5L13 12L3 19Z M16 5V19 M21 5V19";break;
                case "speakerOff":d="M3 9H7L13 4V20L7 15H3Z M17 9L23 15 M23 9L17 15";break;
                case "arrow":d="M4 12H20 M14 6L20 12L14 18";break;
                case "minus":d="M5 12H19";break;
                case "plus":d="M5 12H19 M12 5V19";break;
                case "close":d="M5 5L19 19 M19 5L5 19";break;
                case "max":d="M5 5H19V19H5Z";break;
                case "restore":d="M8 8V4H20V16H16 M4 8H16V20H4Z";break;
                case "spark":d="M10 3Q11 11 19 12Q11 13 10 21Q9 13 1 12Q9 11 10 3Z M19 2V8M16 5H22M20 16V21M17.5 18.5H22.5";break;
                case "load":d="M12 3V15 M7 10L12 15L17 10 M4 14V20H20V14";break;
                case "export":d="M12 16V2 M7 7L12 2L17 7 M4 11V21H20V11";break;
                case "user":d="M16 7A4 4 0 1 1 8 7A4 4 0 1 1 16 7 M4 20Q4 14 12 14Q20 14 20 20Z";break;
                case "chat":d="M3 6Q3 3 7 3H17Q21 3 21 7V13Q21 17 17 17H11L6 21V17Q3 16 3 13Z M7 10H8M11.5 10H12.5M16 10H17";break;
                case "filter":d="M3 18H6Q8 18 10 11Q12 5 15 5H21 M4 5H5 M4 10H5 M15 18H16 M20 18H21";break;
                case "info":d="M22 12A10 10 0 1 1 2 12A10 10 0 1 1 22 12 M11.9 7H12.1 M11 11H12V17 M10 17H14";break;
                case "clock":d="M4 7A9 9 0 1 1 3.5 16 M3 2V8H9 M12 7V12L16 14";break;
                case "speaker":d="M3 9H7L13 4V20L7 15H3Z M16 8Q20 12 16 16 M19 5Q25 12 19 19";break;
                case "trash":d="M3 6H21M9 6V3H15V6M5 6L6 21H18L19 6M10 10V17 M14 10V17";break;
                case "folder":d="M2 5H10L12 8H22V19Q22 21 20 21H4Q2 21 2 19ZM2 11H22";break;
                case "quick":d="M12 2A10 10 0 1 1 11.99 2 M12 12L17 7 M5 12H6 M12 5V6 M18 12H19";break;
                default:d="M2 15L6 15L10 6L14 18L18 10L22 10";break;
            }
            var path=new Path{Data=Geometry.Parse(d),Stroke=B(color),StrokeThickness=key=="pause"?3:1.85,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            var canvas=new Canvas{Height=24,Width=24};canvas.Children.Add(path);
            return new Viewbox{Height=size,Width=size,Child=canvas,VerticalAlignment=VerticalAlignment.Center};
        }
    }
}
