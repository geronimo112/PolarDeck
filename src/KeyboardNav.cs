using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        internal static int KeyboardSection(int page)
        {
            if(page==3||page==8||page==11)return page;
            return page>=4&&page<=6||page==12?4:0;
        }
        FrameworkElement KeyboardNav()
        {
            int category=KeyboardSection(tab);
            if(category!=4&&category!=0)return null;
            var names=category==4?new[]{"按键灯效","灯光主题","逐键配色","顶部灯箱"}:new[]{"触发设置","轴体","按键校准"};
            var pages=category==4?new[]{4,12,5,6}:new[]{0,9,7};
            int currentPage=Array.IndexOf(pages,tab<3?0:tab);
            var select=U.Segments(names,currentPage,delegate(int n){
                if(n==currentPage)return;
                tab=pages[n];DrawHub();
            });
            select.Width=category==4?356:275;
            AutomationProperties.SetName(select,category==4?"灯光选项":"性能选项");
            return U.Space(select,0,0,0,6);
        }
        void KeyboardDetails(StackPanel body)
        {
            var picture=ProductPicture(Peripheral.MelGeek,138,current.Profile);picture.MaxWidth=380;
            var caption=current.Profile==DeviceModel.GL?"MADE68ULTRA+ GL   ·   透明灯箱":current.Profile.Title;
            var card=U.Box(U.V(picture,U.Above(U.Text(caption,13,"Muted",true),11)),"Inset",15,18,16);
            var details=U.V(Heading("设备信息"));
            details.VerticalAlignment=VerticalAlignment.Center;
            Action<string,string> row=delegate(string name,string value){
                var data=U.Text(value,13,"Muted");
                data.ToolTip=value;
                details.Children.Add(U.Above(U.Row(U.Text(name,13,"Dim"),data),10));
            };
            row("连接","USB 有线");
            row("固件 / 硬件版本",current.Firmware+"    /    "+current.Hardware);
            DateTime build;
            if(current.ReleaseDate!=null&&current.ReleaseDate.Length==16&&
                DateTime.TryParseExact(current.ReleaseDate.Substring(0,8),"yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,out build))
                row("固件构建日期",build.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));
            row("布局","68 键   ·   4 个按键层");
            row("当前板载配置",current.SlotName);
            row("轴体",String.Join("  /  ",current.SwitchTypes.GroupBy(n=>n).Select(g=>Made68.SwitchName(g.Key)+" × "+g.Count())));
            body.Children.Add(U.Cols(32,card,details));
            body.Children.Add(U.Rule(16));
            body.Children.Add(FlagSetting("全键无冲  NKRO","同时按下多个键时，分别上报每个按键。","nkro"));
            body.Children.Add(U.Rule(13));
            body.Children.Add(FlagSetting("分开设置 RT 灵敏度","可独立调节再按触发和抬起释放的距离。关闭后，下次调节时会同步两个数值。","split"));
            body.Children.Add(U.Rule(13));
            body.Children.Add(FlagSetting("自动校准","日常使用时由键盘校准磁轴。更换轴体后，建议在「性能」里手动校准。","autoCal"));
            body.Children.Add(U.Rule(14));
            var archive=U.Btn("备份全部…",delegate{ArchiveDialog(false);},"Control","Ink");
            var reset=U.Btn("恢复出厂设置…",delegate{ArchiveDialog(true);},"Clear","Red");
            body.Children.Add(SettingRow("板载数据","可将四个位置的设置分别备份到本机。",U.H(U.Right(archive,8),reset)));
        }
    }
}
