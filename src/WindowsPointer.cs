using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    // Windows settings stay independent from device presets and board copies.
    internal static class WindowsPointer
    {
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",SetLastError=true)]
        static extern bool ReadValue(uint action,uint param,out int value,uint flags);
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",SetLastError=true)]
        static extern bool WriteValue(uint action,uint param,IntPtr value,uint flags);
        internal static int Read(bool wheel)
        {
            int value;
            if(!ReadValue(wheel?0x68u:0x70u,0,out value,0))throw new Win32Exception();
            return value;
        }
        internal static int Change(bool wheel,int expected,int next)
        {
            if(next<(wheel?-1:1)||next>(wheel?100:20))throw new InvalidDataException("该数值超出范围。");
            if(Read(wheel)!=expected)throw new IOException("Windows 设置已被其他应用更改，请重新读取。");
            if(next==expected)return expected;
            if(!WriteValue(wheel?0x69u:0x71u,wheel?unchecked((uint)next):0,wheel?IntPtr.Zero:new IntPtr(next),3))
                throw new Win32Exception();
            int actual=Read(wheel);
            if(actual!=next)throw new IOException("Windows 未确认更改，请重新读取。");
            return actual;
        }
    }

    internal sealed partial class Desk
    {
        void SystemMouse(StackPanel body)
        {
            var panel=U.V(U.Row(Heading("Windows 鼠标设置","影响本机的所有鼠标，独立于板载配置。"),
                Compact("重新读取",delegate{DrawHub(true);})));
            body.Children.Add(U.Box(panel,"Inset",14,17,14));
            try
            {
                panel.Children.Add(U.Above(MouseColumns(PointerRow(false),PointerRow(true)),11));
            }
            catch(Exception error){body.Children.Add(U.Above(U.Paragraph("读取失败。"+error.Message,13,"Orange"),12));}
        }
        FrameworkElement PointerRow(bool wheel)
        {
            string name=wheel?"垂直滚轮":"指针速度";
            int stored=WindowsPointer.Read(wheel);
            var value=U.Text("",15,"Blue",true);value.MinWidth=74;value.TextAlignment=TextAlignment.Center;
            var note=U.Paragraph("",12.5,"Dim");note.Visibility=Visibility.Collapsed;
            var presets=new[]{1,3,5,10,20,-1};
            if(!wheel)presets=new[]{2,5,8,10,12,15,18,20};
            var buttons=U.H();var row=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};
            Button less=null,more=null;
            Action render=delegate{
                value.Text=wheel?stored==-1?"一屏":stored==0?"关闭":stored+" 行":stored+" / 20";
                less.IsEnabled=stored>(wheel?0:1)&&stored<=(wheel?101:20);
                more.IsEnabled=stored>=0&&stored<(wheel?100:20);
                for(int i=0;i<row.Children.Count;i++)
                {
                    var b=(Button)row.Children[i];
                    b.Background=U.B(presets[i]==stored?"BlueWash":"Control");
                    b.Foreground=U.B(presets[i]==stored?"Blue":"Ink");
                }
            };
            Action<int> set=delegate(int n){
                if(active!=Peripheral.Atk||tab!=0||closing||hubReading||overlay!=null||BlockControls)return;
                note.Visibility=Visibility.Visible;
                try
                {
                    stored=WindowsPointer.Change(wheel,stored,n);
                    note.Foreground=U.B("Green");note.Text="已同步到 Windows。";render();
                }
                catch(Exception error){note.Foreground=U.B("Orange");note.Text=error.Message;}
            };
            less=Compact("−",delegate{set(stored-1);});more=Compact("＋",delegate{set(stored+1);});
            AutomationProperties.SetName(less,"降低"+name);AutomationProperties.SetName(more,"提高"+name);
            buttons.Children.Add(less);buttons.Children.Add(value);buttons.Children.Add(more);
            foreach(int n in presets)
            {
                int requested=n;
                var b=Compact(wheel&&requested<0?"一屏":requested.ToString(),delegate{set(requested);});
                b.Padding=new Thickness(1,3,1,3);b.Margin=new Thickness(3,0,3,0);
                AutomationProperties.SetName(b,name+" "+b.Content);row.Children.Add(b);
            }
            render();
            var title=U.Text(name,14,"Ink",true);
            title.ToolTip=wheel?"每次滚动的行数，可选择一次翻一屏。":"调整屏幕指针移动速度，DPI 保持不变。";
            return U.V(U.Row(title,buttons),U.Above(row,9),U.Above(note,6));
        }
    }
}
