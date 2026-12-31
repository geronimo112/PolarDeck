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
        static int[] MouseLocations(DeviceSettings state,int slot)
        {
            return Enumerable.Range(0,state.Profile.BottomButton?6:5).Where(i=>state["button"+i]==Duckbill.Macro&&state["arg"+i]==slot).ToArray();
        }
        void MouseMacros(StackPanel panel)
        {
            var source=edit;
            panel.Children.Add(Heading("板载宏","每个宏最多 70 个动作，支持录制、手动编辑与绑定。"));
            var tiles=new UniformGrid{Columns=2};
            for(int i=0;i<MouseScript.Count;i++)
            {
                int id=i;string key="M"+id,value;
                bool stored=source.Programs.TryGetValue(key,out value);
                bool known=value!=MouseScript.Unknown;
                var positions=MouseLocations(source,id);
                string desc=stored?(known?MouseScript.Parse(key,value).Events+" 个动作":"设备专用"):"未设置";
                var title=U.Text("宏 "+(id+1),14,stored?"Ink":"Muted",true);
                var line=U.H(U.Right(title,8),positions.Length>0?U.Dot("Blue",6):null);
                var modify=Compact(stored?"编辑":"新建",delegate{MouseMacroDialog(id);},stored&&known);
                AutomationProperties.SetName(modify,(stored?"编辑":"新建")+"宏 "+(id+1));
                modify.IsEnabled=known&&(stored||positions.Length==0);modify.Padding=new Thickness(8,1,8,1);
                var actions=U.H();
                if(stored&&known)
                {
                    var bind=Compact("绑定",delegate{MouseMacroTarget(id);});
                    bind.Padding=new Thickness(8,1,8,1);AutomationProperties.SetName(bind,"绑定宏 "+(id+1));
                    actions.Children.Add(U.Right(bind,5));
                }
                actions.Children.Add(modify);
                var label=U.Text(desc+(positions.Length==0?stored?"   ·   尚未绑定":"":"   ·   "+String.Join("、",positions.Select(k=>Buttons[k]))),
                    12,positions.Length==0?"Dim":"Blue");
                label.ToolTip=label.Text;
                var info=U.V(U.Row(line,actions),U.Above(label,3));
                var tile=U.Box(info,"Inset",11,12,8);
                tile.Margin=new Thickness(i%2==0?0:5,0,i%2==0?5:0,9);
                tiles.Children.Add(tile);
            }
            panel.Children.Add(U.Above(tiles,13));
        }
        void MouseMacroTarget(int slot)
        {
            if(!CanSelectBoard||active!=Peripheral.Atk)return;
            var source=current;
            var options=new UniformGrid{Columns=2};
            for(int i=0;i<(source.Profile.BottomButton?6:5);i++)
            {
                int index=i;
                var bind=Compact(Buttons[i],delegate{
                    Dismiss();if(source==current)ButtonOptions(index,3,slot);
                },source["button"+i]==Duckbill.Macro&&source["arg"+i]==slot);
                bind.Margin=new Thickness(4);bind.Height=40;
                bind.IsEnabled=Duckbill.CanRemap(source,i);
                bind.ToolTip=MouseLabel(source,index);
                options.Children.Add(bind);
            }
            ShowSheet("为宏 "+(slot+1)+" 选择按键",options,437);
        }
        void MouseMacroDialog(int slot,int bindAfter=-1)
        {
            if(!CanSelectBoard||active!=Peripheral.Atk)return;
            var source=current;
            string id="M"+slot,value;
            bool exists=source.Programs.TryGetValue(id,out value);
            if(value==MouseScript.Unknown)return;
            var item=exists?MouseScript.Parse(id,value):new MouseScript(false,slot);
            var pane=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            int[] page={0};
            int gap=40;
            Action render=null;
            Action<int,Action<int>> pick=delegate(int old,Action<int> set){
                bool scroll=MouseScript.WheelCodes.Contains(old);
                Func<int,bool> allowed=k=>MouseScript.CanUse(k,false)&&(old==0||MouseScript.WheelCodes.Contains(k)==scroll);
                var host=KeyChoices(old,delegate(int next){set(next);render();},false,false,allowed);
                pane.Content=U.V(U.Row(U.Text("选择输出动作",14,"Ink",true),Compact("返回编辑",render)),U.Above(host,11));
            };
            render=delegate{
                var message=U.Paragraph("",12.5,"Orange");
                var body=U.V();
                var add=Compact("＋ 添加动作",delegate{
                    pick(0,delegate(int key){
                        if(MouseScript.WheelCodes.Contains(key))item.Steps.Add(new Stroke(key,3,gap));
                        else{item.Steps.Add(new Stroke(key,1,gap));item.Steps.Add(new Stroke(key,2,gap));}
                        page[0]=(item.Steps.Count-1)/4;
                    });
                });
                var record=Compact("录制按键",delegate{
                    BeginMacroRecord(pane,MouseScript.Limit-item.Events,delegate(IEnumerable<Stroke> tape){
                        item.Steps.AddRange(tape);page[0]=(item.Steps.Count-1)/4;render();
                    },render);
                },true);
                record.IsEnabled=add.IsEnabled=item.Events+2<=MouseScript.Limit;
                var uniform=Compact("应用到全部",delegate{foreach(var step in item.Steps)step.Delay=gap;render();});
                uniform.IsEnabled=item.Events>0;
                var delay=U.H(U.Right(RuleNumber("间隔",gap,0,65535,n=>gap=n),9),uniform);
                body.Children.Add(U.Row(U.Text(item.Events+" / 70 个动作",14,"Ink",true),U.H(U.Right(delay,18),U.Right(add,8),record)));
                body.Children.Add(U.Rule(12));
                if(item.Events==0)
                    body.Children.Add(U.Box(U.Paragraph("添加按键会生成按下和松开两个动作，滚轮动作占两个位置。可单独编辑每步间隔，或将同一间隔应用到全部动作。"),"Inset",12,15,18));
                else
                {
                    var motion=new MacroTimeline(item.Steps);body.Children.Add(motion);
                    ActionRows(body,item.Steps,render,pick,page,true,true,motion);
                }
                var save=U.Btn(bindAfter<0?"写入板载":"保存并选择触发方式",delegate{
                    if(source!=current)return;
                    try
                    {
                        item.Validate();
                        var next=source.Copy();next.Programs[id]=item.Text();
                        DeviceSession.ValidatePreview(source,next);
                        Dismiss();ApplyMouseEdit(source,next);
                        if(bindAfter>=0)WaitForSave(delegate{
                            if(active==Peripheral.Atk&&current!=null&&current.Programs.ContainsKey(id))
                                ButtonOptions(bindAfter,3,slot);
                        });
                    }
                    catch(Exception error){message.Text=error.Message;}
                },"Primary","White");
                save.IsEnabled=item.Events>0;
                var actions=U.H();
                if(exists)
                {
                    var delete=U.Btn("删除宏",delegate{
                        Confirm("删除宏 "+(slot+1)+"？","删除后，此宏的按键序列将从鼠标上移除。","删除",delegate{
                            if(source!=current)return;
                            var next=source.Copy();next.Programs.Remove(id);ApplyMouseEdit(source,next);
                        });
                    },"Clear","Red");
                    delete.IsEnabled=MouseLocations(source,slot).Length==0;
                    if(!delete.IsEnabled)message.Text="删除前，请先在「按键」里更换已绑定该宏的按键功能。";
                    actions.Children.Add(delete);
                }
                body.Children.Add(U.Above(message,8));
                body.Children.Add(U.Above(U.Row(actions,DialogActions(save)),12));
                pane.Content=body;
            };
            render();ShowSheet((exists?"编辑":"新建")+"宏 "+(slot+1),pane,780,EndMacroRecord);
        }
    }
}
