using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static readonly string[] RapidNames={"稳定","均衡","敏捷"};
        static string RapidPreference(DeviceSettings s,int i)
        {
            return s["extreme"+i]!=0?"极致":s["preference"+i]<0||s["preference"+i]>2?"自动":RapidNames[s["preference"+i]];
        }
        bool AutoTrigger{get{return selectedKeys.Any(i=>edit["rt"+i]!=0&&edit["adaptive"+i]==1);}}
        int SharedRapid(string key)
        {
            var values=selectedKeys.Select(i=>edit[key+i]).Distinct().ToArray();
            return values.Length==1?values[0]:-1;
        }
        static Button RapidLink(string label,Action click)
        {
            var b=U.Btn(label,click,"Clear","Blue");
            b.Padding=new Thickness(7,0,7,0);b.MinHeight=32;b.FontSize=12.5;
            return b;
        }
        void RapidToggle(string field,bool on)
        {
            double from=switchView==null?1:switchView.RangeEdge;
            SetSelected(field,on?1:0);
            BuildKeyEditor();
            if(switchView!=null)switchView.AnimateEdge(from);
        }
        FrameworkElement RapidOptions()
        {
            bool some=selectedKeys.Any(i=>edit["rt"+i]!=0),all=selectedKeys.All(i=>edit["rt"+i]!=0);
            var toggle=U.Switch("快速触发 RT",all,delegate(bool on){RapidToggle("rt",on);});
            int mode=SharedRapid("adaptive");
            bool split=edit["split"]==1;
            Button link=null;
            if(some&&!all)link=RapidLink("全部关闭",delegate{RapidToggle("rt",false);});
            else if(some&&mode==0)
            {
                link=RapidLink(split?"合并调节":"分开调节",delegate{
                    edit["split"]=split?0:1;
                    FollowTrigger("split");DeviceEdited();BuildKeyEditor();
                });
                link.ToolTip="切换全键盘的调节方式。合并后，下次拖动灵敏度会同步设置所选键的再按和抬起距离。";
            }
            var head=U.Text(some&&!all?"RT · 部分开启":"快速触发  RT",14,"Ink",true);
            var rapid=HubRows(-1,0);
            Put(rapid,U.Row(head,toggle),0);
            var modes=U.Segments(new[]{"自定义","自适应"},mode,delegate(int n){
                if(n!=mode){SetSelected("adaptive",n);BuildKeyEditor();}
            });
            AutomationProperties.SetName(modes,"快速触发模式");
            var options=U.V(link==null?(FrameworkElement)modes:U.Row(U.Right(modes,12),link));
            bool dual=mode==0&&split;
            if(mode<0)
            {
                options.Children.Add(U.Above(U.Paragraph("所选按键的 RT 模式不同。选择一种模式后可统一调节。"),10));
            }
            else if(mode==0)
            {
                var down=KeyRange(split?"↓ 再按触发":"按下 / 抬起","down",1,240,1,null);
                down.ToolTip=(split?"释放后再次触发所需的下移距离。":"从最近一次折返的位置，向下触发或向上释放所需的距离。")+
                    "小于 0.04 mm 时，手指轻微抖动也可能引发误触。";
                options.Children.Add(U.Above(down,dual?7:11));
                if(split)
                {
                    var up=KeyRange("↑ 抬起释放","up",1,240,1,null);
                    up.ToolTip="从最近的按下位置向上移动这段距离即释放。小于 0.04 mm 时，手指轻微抖动也可能引发误释放。";
                    options.Children.Add(U.Above(up,4));
                }
                else options.Children.Add(U.Above(U.Paragraph("从折返点起算，数值越小，响应越快。",12,"Dim"),6));
            }
            else
            {
                int extreme=SharedRapid("extreme");
                var states=U.Segments(RapidNames,extreme==0?SharedRapid("preference"):-1,delegate(int n){
                    SetSelected("preference",n);BuildKeyEditor();
                });
                AutomationProperties.SetName(states,"自适应偏好");
                options.Children.Add(U.Above(states,8));
                options.Children.Add(U.Above(KeyFlag("极致模式","extreme",null,true),7));
                options.Children.Add(U.Above(U.Paragraph(extreme!=0?"可能断触。选任一偏好可退出极致模式。":
                    "键盘自动调节，敏捷模式更易误触。",12,extreme!=0?"Orange":"Dim"),5));
            }
            int crt=SharedRapid("cont");
            var continuous=SettingRow(crt<0?"CRT  ·  部分开启":"连续快速触发  CRT",null,
                U.Switch("连续快速触发  CRT",crt==1,delegate(bool on){RapidToggle("cont",on);}));
            continuous.ToolTip="首次按到 AP 后，普通 RT 抬过 AP 就重置。开启 CRT 后，抬过 AP 仍能快速再触发，完全松开才重置。";
            var note=U.Text(!all?some?"只对开启 RT 的按键生效":"开启 RT 后可设置动态触发距离":
                crt<0?"各键按自己的重置点触发":crt==1?"抬过 AP 后仍可再触发，完全松开重置":"抬过 AP 后重置，再按需到达 AP",12,"Dim");
            var settings=HubRows(0,-1);
            Put(settings,options,0);
            Put(settings,U.V(U.Rule(dual?6:10),continuous,U.Above(note,4)),1);
            settings.IsEnabled=some;
            Put(rapid,U.Above(settings,8),1);
            return rapid;
        }
    }
}
