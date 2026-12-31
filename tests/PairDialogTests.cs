using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        // Opening the editor alone does not refresh the header. Click through
        // the actual WPF buttons, including a second key and replacement picks.
        void CheckPairDialogActions()
        {
            var previous=current;
            int originalTab=tab,originalGroup=superKind;
            var oldSend=sendToDevice;
            var oldRead=readAfterFailure;
            bool wasStarted=started;
            tab=8;
            foreach(int family in new[]{KeyPair.End,KeyPair.Socd,KeyPair.Rs})
            {
                var wire=new SimMade();
                var keyboard=new Made68(wire);
                sendToDevice=(a,b)=>keyboard.ApplySelection(a,b);
                readAfterFailure=p=>keyboard.Read();
                started=true;
                superKind=family;current=keyboard.Read();edit=current.Copy();
                var baseline=current.Copy();
                string title=new KeyPair(family,0).Title;
                int width=family==KeyPair.Socd?904:1076;
                int height=width==904?610:804;
                Action layout=delegate{LayoutAt(width,height);};
                DrawHub();layout();
                Func<string,Button> find=label=>TooltipTests.Elements(overlay!=null?(DependencyObject)overlay:productScroll)
                    .OfType<Button>().Single(b=>b.Content as string==label||AutomationProperties.GetName(b)==label);
                Action<string> hit=delegate(string label){
                    var button=find(label);
                    AssertHub(button.IsEnabled,title+" enabled "+label);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    layout();
                };
                Func<string,bool> text=value=>TooltipTests.Elements(overlay).OfType<TextBlock>().Any(b=>b.Text==value);
                // Enter through a position directly, as in the original END crash.
                hit("A 键");
                var clear=find("重新选择");
                var submit=find("添加规则");
                AssertHub(!submit.IsEnabled&&text("①   A"),title+" A selected");
                hit("D 键");
                AssertHub(submit.IsEnabled&&ReferenceEquals(clear,find("重新选择"))&&text("②   D"),title+" A and D");
                if(family==KeyPair.End)AssertHub(text("松开 A 时点按 D"),"END A -> D label");
                if(family==KeyPair.Rs)AssertHub(text("同时按下时，行程更深的键生效"),"RS caption");
                hit("①   A");hit("W 键");hit("②   D");hit("S 键");
                AssertHub(text("①   W")&&text("②   S")&&submit.IsEnabled,title+" change both positions");
                hit("重新选择");
                AssertHub(!submit.IsEnabled&&text("①   选择第一键")&&text("②   选择第二键"),title+" reset both picks");
                hit("A 键");hit("A 键");
                AssertHub(!submit.IsEnabled&&text("请使用两个不同的按键。"),title+" reject same key");
                hit("D 键");
                AssertHub(submit.IsEnabled&&!text("请使用两个不同的按键。"),title+" valid again");
                if(family==KeyPair.Socd)
                {
                    hit("A 优先");AssertHub(text("同时按下时只输出 A"),"SOCD first key priority");
                    hit("D 优先");AssertHub(text("同时按下时只输出 D"),"SOCD second key priority");
                    hit("同时按下时中立");hit("后按优先");
                    var toggle=TooltipTests.Elements(overlay).OfType<ToggleButton>().Single(t=>AutomationProperties.GetName(t)=="完全触底动作");
                    toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));layout();
                    AssertHub(submit.IsEnabled&&ReferenceEquals(clear,find("重新选择")),"SOCD refresh after toggle");
                }
                hit("取消");
                AssertHub(overlay==null&&wire.writes==0&&!SavingChanges&&baseline.Same(edit),title+" cancel is read only");
                // The Add button begins with neither key selected. The submit,
                // edit and delete operations below only touch a simulated wire.
                hit("添加 "+title);hit("②   选择第二键");hit("D 键");hit("A 键");
                AssertHub(wire.writes==0&&find("添加规则").IsEnabled,title+" second first");
                hit("添加规则");PumpUntil(()=>!SavingChanges);layout();
                var row=KeyPair.From(current,family,0);
                AssertHub(row.A==31&&row.B==(family==KeyPair.End?Made68.Defaults[33]:33)&&
                    keyboard.Read().Same(current)&&wire.writes==1,title+" first simulated save");
                hit("编辑");
                AssertHub(!find("更新规则").IsEnabled,title+" unchanged update disabled");
                hit("S 键");hit("更新规则");PumpUntil(()=>!SavingChanges);layout();
                row=KeyPair.From(current,family,0);
                AssertHub(row.A==31&&row.B==(family==KeyPair.End?Made68.Defaults[32]:32)&&
                    keyboard.Read().Same(current)&&wire.writes==2,title+" edit simulated rule");
                hit("删除");hit("删除");PumpUntil(()=>!SavingChanges);layout();
                AssertHub(current.Same(baseline)&&keyboard.Read().Same(baseline)&&wire.writes==3,title+" restore simulated rule");
            }
            sendToDevice=oldSend;readAfterFailure=oldRead;started=wasStarted;
            superKind=originalGroup;tab=originalTab;current=previous;edit=current.Copy();
            lastApplied=null;hubNotice="";DrawHub();
            Console.WriteLine("PASS END A -> D, SOCD and RS WPF picks, reselect, cancel, simulated add, edit and delete");
        }
    }
}
