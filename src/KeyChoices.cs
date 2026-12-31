using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        int mappingLayer;
        static readonly string[] LayerTitles={"主层","Fn 层","第 3 层","第 4 层"};
        static readonly string[] ModifierNames={"左 Ctrl","左 Shift","左 Alt","左 Win","右 Ctrl","右 Shift","右 Alt","右 Win"};
        static readonly string[] ExtendedNames={"Num","小键盘 /","小键盘 ×","小键盘 −","小键盘 +","小键盘 ↵","小键盘 1","小键盘 2",
            "小键盘 3","小键盘 4","小键盘 5","小键盘 6","小键盘 7","小键盘 8","小键盘 9","小键盘 0","小键盘 .","\\ |","菜单","电源","小键盘 ="};
        internal static string CodeName(int code)
        {
            if(code<0)return "保留";
            if(code==1)return "穿透";
            if(code==0)return "禁用";
            if(code==41)return "Esc";
            if(code==53)return "\u0060";
            if(code==50)return "#";
            if(code>=58&&code<=69)return "F"+(code-57);
            if(code>=70&&code<=73)return new[]{"PrtSc","ScrLk","Pause","Ins"}[code-70];
            if(code==77)return "End";
            if(code>=83&&code<104)return ExtendedNames[code-83];
            if(code>=104&&code<=115)return "F"+(code-91);
            if(code>=224&&code<=231)return ModifierNames[code-224];
            if(code==0x740004)return "出厂重置";
            if(Made68.ProgramCode(code))
                return new[]{"DKS","高级","宏"}[Made68.Tag(code)>>4]+" "+((code&65535)+1);
            string v;
            if(Made68.Tag(code)==2&&MouseScript.ExtraMedia.TryGetValue(code&65535,out v))return v;
            if(Made68.HardwareKeys.TryGetValue(code,out v)||Made68.PointerKeys.TryGetValue(code,out v)||
                Made68.Tag(code)==2&&Made68.MediaKeys.TryGetValue(code&65535,out v))return v;
            int pos=code<=255?Array.IndexOf(Made68.Defaults,(byte)code):-1;
            return pos>=0?Made68.Names[pos]:"专用键";
        }
        static string BindingTitle(DeviceSettings s,int code)
        {
            if(code>=0x740005&&code<=0x740008)return SlotTitle(s,code-0x740005);
            if(!Made68.ProgramCode(code))return CodeName(code);
            string id=Made68.ProgramId(code),value;
            if(!s.Programs.TryGetValue(id,out value))return CodeName(code)+" · 空槽位";
            var entry=SuperKey.Parse(id,value);
            return CodeName(code)+"  ·  "+(String.IsNullOrEmpty(entry.Name)?entry.Caption:entry.Name);
        }
        static bool Remappable(DeviceSettings s,int layer,int index)
        {
            int code=Made68.Binding(s,layer,index);
            return !Made68.Reserved(layer,index,code)&&Made68.AllowedBinding(s,code);
        }
        void MappingControls(StackPanel panel)
        {
            int i=selectedKeys.Min,layer=mappingLayer;
            int old=Made68.Binding(edit,layer,i);
            string title=Made68.KeyName(i)+"  →  "+BindingTitle(edit,old);
            if(!Remappable(edit,layer,i))
            {
                panel.Children.Add(Heading(title,"这个位置保留了键盘的系统功能。"));
                return;
            }
            int reset=layer==0?Made68.Defaults[i]:1;
            var restore=U.Btn(layer==0?"恢复原键":"设为穿透",delegate{MapKey(i,layer,reset);});
            restore.IsEnabled=old!=reset;
            var choose=U.Btn("选择功能",delegate{PickCode(i);},"Primary","White");
            panel.Children.Add(SettingRow(title,LayerTitles[layer]+(layer==0?"   ·   点击按键选择位置，再指定输出功能。":"   ·   穿透时使用下层按键功能。"),
                U.H(U.Right(restore,9),choose)));
        }
        void MapKey(int i,int layer,int value)
        {
            if(!Remappable(edit,layer,i)||!Made68.AllowedBinding(edit,value)||layer!=mappingLayer)return;
            edit[Made68.MapField(edit,layer,i)]=value;
            UpdateCaps();BuildKeyEditor();DeviceEdited();
        }
        void PickCode(int index)
        {
            var source=edit;
            int layer=mappingLayer;
            var choices=KeyChoices(Made68.Binding(source,layer,index),delegate(int code){
                Dismiss();if(source==edit)MapKey(index,layer,code);
            },true,false);
            ShowSheet(LayerTitles[layer]+"   ·   为 "+Made68.KeyName(index)+" 选择功能",choices,778);
        }
        // Also used inline by the super-key editor. Choosing an output never
        // injects input events into Windows.
        FrameworkElement KeyChoices(int selected,Action<int> choose,bool hardware,bool shortCode,Func<int,bool> allowed=null)
        {
            var names=new List<string>();
            var values=new List<int[]>();
            Action<string,IEnumerable<int>> add=delegate(string name,IEnumerable<int> keys){
                var row=keys.Where(k=>(!shortCode||(k&65535)<256)&&(allowed==null||allowed(k))).Distinct().ToArray();
                if(row.Length==0&&name!="超级键")return;
                names.Add(name);values.Add(row);
            };
            add("键盘",Enumerable.Range(4,79).Concat(Enumerable.Range(224,8)));
            add("扩展",Enumerable.Range(83,33).Where(k=>k!=102));
            add("多媒体",Made68.MediaKeys.Keys.Concat(MouseScript.ExtraMedia.Keys.Where(k=>active==Peripheral.Atk)).Select(k=>Made68.Usage(2,k)));
            add("鼠标",Made68.PointerKeys.Keys);
            if(hardware)
            {
                add("设备功能",(mappingLayer==0?new[]{0}:new[]{0,1}).Concat(Made68.HardwareKeys.Keys));
                add("超级键",edit.Programs.Keys.Select(id=>SuperKey.Empty(id)).OrderBy(a=>a.Family).ThenBy(a=>a.Slot)
                    .Select(a=>Made68.ProgramUsage(a.Family,a.Slot)));
            }
            var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            Action<int> paint=delegate(int index){
                var codes=values[index];
                if(codes.Length==0)
                {
                    host.Content=U.Paragraph("当前板载配置还没有可绑定的规则。请先在「超级键」里创建 DKS、宏或高级键。");
                    return;
                }
                bool rules=hardware&&index==names.Count-1;
                var choices=new UniformGrid{Columns=rules?3:index==0?10:index==1?7:5};
                foreach(int k in codes)
                {
                    int c=k;
                    string name=hardware?BindingTitle(edit,c):CodeName(c);
                    var b=Compact(name,delegate{choose(c);},c==selected);
                    b.Content=U.Text(name,12.5,c==selected?"Blue":"Ink",c==selected);
                    b.ToolTip=name;AutomationProperties.SetName(b,name);
                    b.Padding=new Thickness(2,1,2,1);b.Margin=new Thickness(2.5);b.Height=32;
                    choices.Children.Add(b);
                }
                host.Content=choices;
            };
            int page=Math.Max(0,values.FindIndex(group=>group.Contains(selected)));
            paint(page);
            return U.V(U.Segments(names.ToArray(),page,paint),U.Above(host,10));
        }
    }
}
