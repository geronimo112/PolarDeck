using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static readonly int[] AdvancedTypes={0,2,4,5,6};
        static string SuperName(SuperKey key)
        {
            string title=(key.Family==0?"DKS":key.Family==2?"宏":key.Caption)+" "+(key.Slot+1);
            return String.IsNullOrWhiteSpace(key.Name)?title:key.Name;
        }
        static IEnumerable<string> Locations(DeviceSettings state,SuperKey key)
        {
            int code=Made68.ProgramUsage(key.Family,key.Slot);
            for(int layer=0;layer<4;layer++)
            for(int i=0;i<Made68.Count;i++)
                if(Made68.Binding(state,layer,i)==code)
                    yield return LayerTitles[layer]+" · "+Made68.KeyName(i);
        }
        void SuperActionList(StackPanel body)
        {
            int family=superKind;
            string label=family==0?"动态键程 DKS":family==2?"宏":"高级键";
            string hint=family==0?"在按下和抬起时经过的四个位置，分别设置点按、按住和松开。":
                family==2?"记录按键顺序和间隔，也可以逐步编排。宏保存在当前板载配置。":
                    "选择一种触发方式，设置输出动作后即可绑定到按键。";
            var all=Enumerable.Range(0,family==1?16:8).Select(slot=>new SuperKey(family,slot)).ToArray();
            var rows=all.Where(k=>edit.Programs.ContainsKey(k.Id)).Select(k=>SuperKey.Parse(k.Id,edit.Programs[k.Id])).ToArray();
            var free=all.FirstOrDefault(k=>!edit.Programs.ContainsKey(k.Id)&&!Locations(edit,k).Any());
            var tools=U.H();
            if(family==2)
            {
                var record=U.ActionBtn("record","录制按键",delegate{AddProgram(free,0,true);},true);
                var arrange=U.ActionBtn("timeline","逐步编排",delegate{AddProgram(free,0);});
                record.IsEnabled=arrange.IsEnabled=free!=null;
                tools.Children.Add(U.Right(arrange,9));tools.Children.Add(record);
            }
            if(family==0)
            {
                var add=U.ActionBtn("plus","新建 DKS",delegate{AddProgram(free,0);},true);
                add.IsEnabled=free!=null;
                tools.Children.Add(add);
            }
            string usage=rows.Length+" / "+all.Length;
            body.Children.Add(U.Above(U.Row(Heading(label+"    "+usage,hint),tools),19));
            if(family==1)body.Children.Add(U.Above(AdvancedCards(style=>AddProgram(free,style),free!=null),17));
            if(rows.Length==0)
            {
                string detail=family==2?"点击「录制按键」开始记录，按 Esc 停止。录制只在此窗口内生效，写入前可逐个修改动作和间隔。":
                    "创建后可在此绑定物理键，也可以在「按键」中按层指定。";
                body.Children.Add(U.Above(U.Box(U.V(U.Text("这个板载配置还没有"+label,14,"Ink",true),
                    U.Above(U.Paragraph(detail),5)),"Inset",14,18,21),18));
            }
            else if(family==1)body.Children.Add(U.Above(U.Text("已保存的高级键",14,"Muted",true),26));
            foreach(var key in rows)
            {
                var k=key;
                var places=Locations(edit,k).ToArray();
                bool canEdit=true;
                try{k.CheckForWrite();}catch{canEdit=false;}
                string preview=String.Join("  +  ",k.Steps.Take(6).Select(a=>CodeName(a.Key)));
                if(k.Family==2)preview=k.Steps.Count+" 个动作";
                if(k.Family==1&&k.Style==4&&k.Steps.Count==2)preview="轻点 "+CodeName(k.Steps[1].Key)+"  /  长按 "+CodeName(k.Steps[0].Key);
                var bind=Compact("绑定按键",delegate{BindProgram(k);});
                var modify=Compact("编辑",delegate{ProgramEditor(k,true);});
                var remove=Compact("删除",delegate{
                    var source=current;
                    Confirm("删除「"+SuperName(k)+"」？","此规则会从当前板载配置中移除。","删除",delegate{
                        if(current!=source||!CanSelectBoard)return;
                        var next=edit.Copy();next.Programs.Remove(k.Id);CommitRule(next);
                    });
                });
                modify.IsEnabled=canEdit;
                remove.IsEnabled=canEdit&&places.Length==0;
                if(places.Length>0)remove.ToolTip="先在「绑定按键」解除全部绑定。";
                var actions=U.H(U.Right(bind,7),U.Right(modify,7),remove);
                string desc=canEdit?k.Caption+"    ·    "+preview:"设备专用规则，保留原有内容";
                string where=places.Length==0?"尚未绑定":String.Join("    /    ",places);
                var info=U.V(U.Text((k.Slot+1).ToString("00")+"     "+SuperName(k),15,"Ink",true),
                    U.Above(U.Paragraph(desc,12.5,"Dim"),4),U.Above(U.Paragraph(where,12.5,places.Length==0?"Muted":"Blue"),2));
                body.Children.Add(U.Rule(15));
                body.Children.Add(U.Row(U.Right(info,18),actions));
            }
        }
        void CommitRule(DeviceSettings next)
        {
            if(!CanSelectBoard||next.Same(current))return;
            try{Made68.ValidateLayers(current,next);}
            catch(Exception error){HubMessage(error.Message,"Orange");return;}
            edit=next;DeviceEdited();DrawHub(true);FlushChanges();
        }
        void BindProgram(SuperKey key)
        {
            if(!CanSelectBoard)return;
            var source=current;
            var next=source.Copy();
            int layer=mappingLayer,code=Made68.ProgramUsage(key.Family,key.Slot);
            var pad=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            var info=U.Paragraph("",13,"Muted");
            var ok=U.Btn("写入绑定",delegate{
                if(source!=current)return;
                Dismiss();CommitRule(next);
            },"Primary","White");
            Action redraw=null;
            redraw=delegate{
                pad.Content=PositionPad(i=>CodeName(Made68.Binding(next,layer,i)),
                    i=>Made68.Binding(next,layer,i)==code?1:Made68.Binding(source,layer,i)!=Made68.Binding(next,layer,i)?3:0,
                    delegate(int i){
                        int old=Made68.Binding(source,layer,i);
                        int restore=old==code?(layer==0?Made68.Defaults[i]:1):old;
                        next[Made68.MapField(next,layer,i)]=Made68.Binding(next,layer,i)==code?restore:code;
                        redraw();
                    },i=>Remappable(source,layer,i));
                string[] places=Locations(next,key).ToArray();
                info.Text=places.Length==0?"未绑定":String.Join("    /    ",places);
                ok.IsEnabled=!source.Same(next);
            };
            var tabs=U.Segments(LayerTitles,layer,delegate(int n){layer=n;redraw();});
            redraw();
            ShowSheet("绑定按键   ·   "+SuperName(key),U.V(tabs,U.Above(pad,12),
                U.Above(U.Paragraph("点击可替换该位置的输出。取消已有绑定时，主层恢复原键，其余层设为穿透。"),9),
                U.Above(info,6),U.Above(DialogActions(ok),14)),780);
        }
        static TextBox EditorText(string value,string name,int limit=16,double width=150)
        {
            var box=new TextBox{Text=value,Width=width,MaxLength=limit,Height=32,FontSize=13.5,
                TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
                Foreground=U.B("Ink"),Background=U.B("Inset"),BorderBrush=U.B("Divider"),CaretBrush=U.B("Blue"),
                FontFamily=U.Typeface,Padding=new Thickness(4,1,4,1),ToolTip=name};
            box.GotKeyboardFocus+=delegate{box.SelectAll();};
            AutomationProperties.SetName(box,name);return box;
        }
        static FrameworkElement RuleNumber(string title,int value,int lo,int hi,Action<int> set,bool mm=false,string fieldName=null)
        {
            Func<int,string> format=x=>mm?(x*.01).ToString("0.0",CultureInfo.InvariantCulture):Unitless(x);
            var box=EditorText(format(value),fieldName??title,mm?4:5,68);
            Action change=delegate{
                decimal n;
                if(Decimal.TryParse(box.Text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n))
                {
                    value=Bounded(mm?(int)Math.Round(n*10,MidpointRounding.AwayFromZero)*10:(int)Math.Round(n),lo,hi);
                    set(value);
                }
                box.Text=format(value);
            };
            box.LostKeyboardFocus+=delegate{change();};
            box.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){change();e.Handled=true;}};
            return U.H(U.Right(U.Text(title,12.5,"Muted"),7),U.Right(box,5),U.Text(mm?"mm":title=="次数"?"次":"ms",12,"Dim"));
        }
        void ProgramEditor(SuperKey item,bool existing,bool record=false)
        {
            if(!CanSelectBoard)return;
            var source=current;
            var name=EditorText(item.Name,"名称",16,184);
            var count=U.Text("",12,"Dim");
            Action renamed=delegate{
                item.Name=name.Text;
                int n=Encoding.UTF8.GetByteCount(name.Text);
                count.Text=n+" / 16 字节";count.Foreground=U.B(n>16?"Orange":"Dim");
            };
            renamed();name.TextChanged+=delegate{renamed();};
            var message=U.Paragraph("",12.5,"Orange");
            var area=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            var pane=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            int[] page={0};
            StackPanel panel=null;
            Action render=null;
            Action<int,Action<int>> picker=delegate(int selected,Action<int> receive){
                Action back=delegate{pane.Content=panel;};
                pane.Content=U.V(U.Row(U.Text("选择输出动作",14,"Ink",true),Compact("返回编辑",back)),
                    U.Above(KeyChoices(selected,delegate(int code){receive(code);render();back();},false,item.Family==0),11));
            };
            var submit=U.Btn(existing?"更新规则":"写入板载",delegate{
                if(current!=source)return;
                try
                {
                    item.Name=name.Text.Trim();item.CheckForWrite();
                    if(item.Family==0)Made68.VerifyDks(source,item);
                    var next=source.Copy();next.Programs[item.Id]=item.Text();
                    Dismiss();CommitRule(next);
                }
                catch(Exception error){message.Text=error.Message;}
            },"Primary","White");
            var capacity=U.Text("",12.5,"Muted");
            panel=U.V(U.Row(U.H(U.Right(U.Text("名称",14,"Ink",true),14),U.Right(name,10),count),capacity),
                U.Above(area,15),U.Above(message,7),U.Above(DialogActions(submit),5));
            render=delegate{
                message.Text="";
                var body=U.V();
                if(item.Family==0)DksEditor(body,item,render,picker);
                if(item.Family==1)AdvancedEditor(body,item,render,picker,existing);
                if(item.Family==2)MacroEditor(body,item,render,picker,page,delegate(int room,Action<IEnumerable<Stroke>> receive){
                    BeginMacroRecord(pane,room,delegate(IEnumerable<Stroke> steps){
                        receive(steps);render();pane.Content=panel;
                    },delegate{pane.Content=panel;});
                });
                capacity.Text="槽位 "+(item.Slot+1)+"    ·    "+item.Steps.Count+" / "+item.Capacity;
                area.Content=body;
            };
            // The header and submit controls remain mounted while rows are edited.
            render();pane.Content=panel;
            ShowSheet((existing?"编辑":"新建")+(item.Family==0?"动态键程 DKS":item.Family==2?"宏":"高级键"),pane,774,EndMacroRecord);
            if(record&&item.Family==2)
                BeginMacroRecord(pane,80,delegate(System.Collections.Generic.IEnumerable<Stroke> steps){
                    item.Steps.AddRange(steps);page[0]=(item.Steps.Count-1)/4;
                    render();pane.Content=panel;
                },delegate{pane.Content=panel;});
        }
    }
    internal sealed partial class Made68
    {
        internal static bool DynamicDks(DeviceSettings s)
        {
            Version v;
            return Version.TryParse(s.Firmware,out v)&&v>=new Version(1,8,5);
        }
        internal static int DksTravel(DeviceSettings s)
        {
            return DynamicDks(s)?400:Enumerable.Range(0,Made68.Count).Select(i=>s["max"+i]).Max();
        }
        internal static void VerifyDks(DeviceSettings state,SuperKey item)
        {
            int max=DksTravel(state),end=DynamicDks(state)?item.Second:max-item.Second;
            if(item.First>=end||end>max)throw new InvalidOperationException("第二触发点必须深于第一触发点，且不能超出总行程。");
        }
    }
}
