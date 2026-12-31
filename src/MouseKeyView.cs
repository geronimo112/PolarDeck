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
        static string MouseAction(DeviceSettings s,int code)
        {
            if(code>=14&&code<=17)return SlotTitle(s,code-14);
            return code>=0&&code<Duckbill.Actions.Length?Duckbill.Actions[code]:"设备专用功能";
        }
        static string MouseLabel(DeviceSettings s,int i)
        {
            int code=s["button"+i],arg=s["arg"+i],repeat=s["repeat"+i];
            if(!Duckbill.CanRemap(s,i))return "设备专用功能";
            if(code==Duckbill.Shortcut)
                return String.Join(" + ",MouseScript.Parse("S"+i,s.Programs["S"+i]).Steps.Where(t=>t.State==1).Select(t=>CodeName(t.Key)));
            if(code==Duckbill.Fire)return "火力键   ·   "+arg+" ms   ·   "+(repeat==0?"按住连续":repeat+" 次");
            if(code==Duckbill.Macro)return "宏 "+(arg+1)+"   ·   "+(repeat<=252?repeat+" 次":Duckbill.RepeatOptions[Array.IndexOf(Duckbill.RepeatCodes,repeat)]);
            return MouseAction(s,code);
        }
        void ApplyMouseEdit(DeviceSettings source,DeviceSettings next)
        {
            if(!CanSelectBoard||active!=Peripheral.Atk||source!=current||next.Same(source))return;
            try{DeviceSession.ValidatePreview(source,next);}
            catch(Exception ex){HubMessage(ex.Message,"Orange");return;}
            edit=next;DeviceEdited();DrawHub(true);FlushChanges();
        }
        void MouseButtons(StackPanel panel)
        {
            panel.Children.Add(U.Above(Heading("按键功能","选择功能改键，至少保留一颗左键。"),16));
            for(int i=0;i<(edit.Profile.BottomButton?6:5);i++)
            {
                int n=i;bool can=Duckbill.CanRemap(edit,i);
                string label=MouseLabel(edit,i);
                var change=U.Btn(U.Text(label,13,can?"Blue":"Muted",true),delegate{ButtonOptions(n);},
                    can?"BlueWash":"Inset",can?"Blue":"Muted",can?Buttons[i]+"   ·   "+label:"未识别的按键会保留原设置。");
                change.IsEnabled=can;change.MinWidth=137;change.MaxWidth=184;
                var reset=U.IconBtn("undo","将"+Buttons[i]+"恢复为"+Duckbill.Actions[Duckbill.DefaultActions[i]],delegate{
                    var next=current.Copy();Duckbill.Assign(next,n,Duckbill.DefaultActions[n]);ApplyMouseEdit(current,next);
                },"Clear","Muted",15);
                reset.IsEnabled=can&&edit["button"+i]!=Duckbill.DefaultActions[i];
                if(!reset.IsEnabled)reset.Visibility=Visibility.Hidden;
                var order=U.Text((i+1).ToString("00"),12.5,"Dim");
                panel.Children.Add(U.Rule(11));
                panel.Children.Add(U.Row(U.H(U.Right(order,16),U.Text(Buttons[i],14,"Ink",true)),U.H(change,U.Space(reset,6,0,0,0))));
            }
        }
        static int[] MouseMacroSlots(DeviceSettings state)
        {
            return Enumerable.Range(0,MouseScript.Count).Where(n=>state.Programs.ContainsKey("M"+n)&&
                state.Programs["M"+n]!=MouseScript.Unknown).ToArray();
        }
        void ButtonOptions(int index,int initialTab=-1,int macroSlot=-1)
        {
            if(!CanSelectBoard||active!=Peripheral.Atk||!Duckbill.CanRemap(current,index))return;
            var source=current;
            int old=source["button"+index],arg=source["arg"+index],repeat=source["repeat"+index];
            int page=initialTab<0?old==Duckbill.Shortcut?1:old==Duckbill.Fire?2:old==Duckbill.Macro?3:0:initialTab;
            var hint=U.Paragraph("",12.5,"Orange");
            var editor=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            Action<int,int,int,MouseScript> assign=delegate(int action,int value,int count,MouseScript chord){
                try
                {
                    var next=source.Copy();
                    Duckbill.Assign(next,index,action,value,count,chord);DeviceSession.ValidatePreview(source,next);
                    Dismiss();ApplyMouseEdit(source,next);
                }
                catch(Exception error){hint.Text=error.Message;}
            };
            var modifiers=new List<int>();int outputKey=0;
            if(old==Duckbill.Shortcut)
            {
                var keys=MouseScript.Parse("S"+index,source.Programs["S"+index]).Steps.Where(t=>t.State==1).ToArray();
                modifiers.AddRange(keys.Take(keys.Length-1).Select(t=>t.Key));outputKey=keys.Last().Key;
            }
            int interval=old==Duckbill.Fire?arg:30,presses=old==Duckbill.Fire&&repeat>0?repeat:3;
            bool hold=old==Duckbill.Fire&&repeat==0;
            var slots=MouseMacroSlots(source);
            int selected=macroSlot>=0?macroSlot:old==Duckbill.Macro&&slots.Contains(arg)?arg:slots.FirstOrDefault();
            int times=old==Duckbill.Macro&&repeat<=252?repeat:1;
            int mode=old==Duckbill.Macro&&repeat>252?Array.IndexOf(Duckbill.RepeatCodes,repeat):0;
            Action paint=null;
            paint=delegate{
                hint.Text="";
                var body=U.V();
                if(page==0)
                {
                    var grid=new UniformGrid{Columns=4};
                    foreach(int code in Enumerable.Range(1,Duckbill.Actions.Length-1).Concat(new[]{0}))
                    {
                        int choice=code;
                        string action=MouseAction(source,code);
                        var button=Compact(action,delegate{assign(choice,0,0,null);},code==old);
                        button.ToolTip=code>=14&&code<=17?"切换到「"+action+"」":action;
                        button.Height=40;button.Margin=new Thickness(4);
                        grid.Children.Add(button);
                    }
                    body.Children.Add(grid);
                }
                else if(page==1)
                {
                    var mods=new UniformGrid{Columns=8};
                    var title=U.Text("",14,"Ink",true);
                    var go=U.Btn("绑定快捷键",delegate{
                        try{assign(Duckbill.Shortcut,0,0,MouseScript.Shortcut(index,outputKey,modifiers.ToArray()));}
                        catch(Exception error){hint.Text=error.Message;}
                    },"Primary","White");
                    Action refresh=delegate{
                        hint.Text="";
                        go.IsEnabled=outputKey!=0&&!modifiers.Contains(outputKey);
                        title.Text=String.Join(" + ",modifiers.Select(CodeName).Concat(new[]{outputKey==0?"选择按键":CodeName(outputKey)}));
                        if(modifiers.Contains(outputKey))hint.Text="输出键不能和修饰键重复。";
                        mods.Children.Clear();
                        for(int i=0;i<ModifierNames.Length;i++)
                        {
                            int code=i+224;bool on=modifiers.Contains(code);
                            var b=Compact(ModifierNames[i],delegate{
                                if(on)modifiers.Remove(code);else if(modifiers.Count<2)modifiers.Add(code);
                                paint();
                            },on);
                            b.Margin=new Thickness(2);b.IsEnabled=on||modifiers.Count<2;
                            b.ToolTip="最多选择两个修饰键";mods.Children.Add(b);
                        }
                    };
                    refresh();
                    body.Children.Add(U.Row(title,go));body.Children.Add(U.Above(mods,8));
                    var choose=KeyChoices(outputKey,delegate(int code){outputKey=code;paint();},false,false,k=>MouseScript.CanUse(k,true));
                    body.Children.Add(U.Above(choose,9));
                }
                else if(page==2)
                {
                    body.Children.Add(Heading("火力键","点按指定次数，或按住按键持续连击。每次点击之间可间隔 3 到 255 ms。"));
                    body.Children.Add(U.Above(U.Segments(new[]{"指定次数","按住连续"},hold?1:0,delegate(int n){hold=n==1;paint();}),18));
                    var items=U.H(U.Right(RuleNumber("间隔",interval,3,255,n=>interval=n),30));
                    if(!hold)items.Children.Add(RuleNumber("次数",presses,1,3,n=>presses=n));
                    body.Children.Add(U.Above(U.Row(items,U.Btn("绑定火力键",delegate{assign(Duckbill.Fire,interval,hold?0:presses,null);},"Primary","White")),18));
                }
                else if(slots.Length==0)
                {
                    int free=Enumerable.Range(0,MouseScript.Count).FirstOrDefault(n=>!source.Programs.ContainsKey("M"+n));
                    var create=U.Btn("新建宏",delegate{
                        Dismiss();if(CanSelectBoard&&current==source){tab=2;DrawHub(true);MouseMacroDialog(free,index);}
                    },"Primary","White");
                    create.IsEnabled=!source.Programs.ContainsKey("M"+free);
                    body.Children.Add(U.Row(Heading("还没有可用的宏","创建并保存按键序列后，即可绑定到这颗按键。"),create));
                }
                else
                {
                    var choices=new UniformGrid{Columns=4};
                    foreach(int n in slots)
                    {
                        int id=n;
                        var item=MouseScript.Parse("M"+id,source.Programs["M"+id]);
                        var b=Compact("宏 "+(id+1)+"   ·   "+item.Events+" 个动作",delegate{selected=id;paint();},id==selected);
                        b.Height=38;b.Margin=new Thickness(3);choices.Children.Add(b);
                    }
                    body.Children.Add(choices);
                    body.Children.Add(U.Above(U.Segments(Duckbill.RepeatOptions,mode,delegate(int n){mode=n;paint();}),16));
                    var trigger=U.H();
                    if(mode==0)trigger.Children.Add(RuleNumber("次数",times,1,252,n=>times=n));
                    body.Children.Add(U.Above(U.Row(trigger,U.Btn("绑定宏",delegate{
                        assign(Duckbill.Macro,selected,mode==0?times:Duckbill.RepeatCodes[mode],null);
                    },"Primary","White")),14));
                }
                editor.Content=body;
            };
            paint();
            var nav=U.Segments(new[]{"鼠标与设备","键盘与组合键","火力键","宏"},page,delegate(int n){page=n;paint();});
            ShowSheet("设置"+Buttons[index],U.V(nav,U.Above(editor,12),U.Above(hint,6)),768);
        }
    }
}
