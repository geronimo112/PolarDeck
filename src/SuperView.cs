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
        int superKind=KeyPair.Socd;
        static readonly int[] Families={3,4,5,0,2,1};
        static readonly string[] GroupNames={"瞬时释放 SOCD","反向急停 END","迅捷 RS","动态键程 DKS","宏 Macro","高级键"};
        static string PairCaption(KeyPair row)
        {
            if(!row.Editable)return "设备专用键值";
            if(row.Family==KeyPair.Socd)return KeyPair.Priorities[row.Mode]+(row.Bottom==1?"   ·   触底动作":"");
            if(row.Family==KeyPair.End)return "松开第一键时触发第二键";
            return "按得更深的键优先";
        }
        static string PairKeys(KeyPair row)
        {
            if(!row.Editable)return "保留规则";
            return Made68.KeyName(row.A)+(row.Family==KeyPair.End?"  →  ":"  +  ")+
                (row.Family==KeyPair.End?CodeName(row.B):Made68.KeyName(row.B));
        }
        static FrameworkElement PositionPad(Func<int,string> label,Func<int,int> mark,Action<int> choose,
            Func<int,bool> allowed=null,bool small=false)
        {
            var pad=U.V();int start=0;
            foreach(int count in new[]{15,15,14,14,10})
            {
                var row=new Grid();
                for(int column=0;column<count;column++)
                {
                    int i=start+column,status=mark(i);
                    row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(WidthUnit(i),GridUnitType.Star)});
                    string info=label(i);
                    string fill=status==1?"Primary":status==2?"Green":status==3?"BlueWash":"Surface";
                    string ink=status==1||status==2?"White":status==3?"Blue":"Ink";
                    var title=U.Text(Made68.Names[i],small?11.5:12.5,ink,true);
                    title.HorizontalAlignment=HorizontalAlignment.Center;
                    var note=U.Text(info??"",10.5,status==0?"Dim":ink);
                    note.HorizontalAlignment=HorizontalAlignment.Center;
                    var b=U.Btn(info==null?(FrameworkElement)title:U.V(title,note),delegate{choose(i);},fill,ink);
                    b.Margin=new Thickness(small?2:2.8,2.4,small?2:2.8,2.4);b.Height=small?34:41;b.MinHeight=30;b.Padding=new Thickness(1);
                    b.BorderThickness=new Thickness(1);b.BorderBrush=U.B(status>0?"Clear":"Divider");
                    b.ToolTip=Made68.KeyName(i)+(String.IsNullOrEmpty(info)?"":"   ·   "+info);
                    AutomationProperties.SetName(b,Made68.KeyName(i)+" 键");
                    if(allowed!=null&&!allowed(i)){b.IsEnabled=false;b.Opacity=.43;}
                    Put(row,b,0,column);
                }
                pad.Children.Add(row);start+=count;
            }
            return U.Box(pad,"Inset",15,8,8);
        }
        void SuperPage(StackPanel body)
        {
            var tabs=U.Segments(GroupNames,Array.IndexOf(Families,superKind),delegate(int i){superKind=Families[i];DrawHub();});
            AutomationProperties.SetName(tabs,"超级键类型");
            body.Children.Add(tabs);
            if(superKind>=3)PairList(body);
            else SuperActionList(body);
        }
        void PairList(StackPanel body)
        {
            var rules=KeyPair.All(edit);
            var here=rules.Where(r=>r.Family==superKind).ToArray();
            int used=here.Count(r=>r.Used);
            string hint=superKind==3?"为两个按键设置优先级，决定同时按下时输出哪个键。":
                superKind==4?"松开第一个键时，键盘会短暂触发第二个键。":"两个按键同时按下时，键盘优先输出行程更深的按键。";
            var add=U.Btn("添加 "+here[0].Title,delegate{
                if(used<here.Length)PairEditor(here.First(r=>!r.Used),-1);
            },"Primary","White");
            add.IsEnabled=used<here.Length;
            body.Children.Add(U.Above(U.Row(Heading(here[0].Title+"    "+used+" / "+here.Length,hint),add),17));
            Func<int,KeyPair> find=i=>rules.FirstOrDefault(r=>r.Used&&r.Includes(i));
            var pad=PositionPad(i=>{var r=find(i);return r==null?"":r.Title+" "+(r.Index+1);},
                i=>{var r=find(i);return r==null?0:r.Family!=superKind?3:r.A==i?1:2;},
                delegate(int i){
                    var rule=find(i);
                    if(rule!=null){if(rule.Editable)PairEditor(rule,-1);return;}
                    if(used<here.Length)PairEditor(here.First(r=>!r.Used),i);
                },i=>find(i)!=null?find(i).Editable:used<here.Length&&Made68.Standard(edit["map"+i]));
            body.Children.Add(U.Above(pad,14));
            if(used==0)
            {
                body.Children.Add(U.Above(U.Paragraph("点选第一个键开始绑定。浅蓝色按键已用于其他规则。",13,"Dim"),14));
                return;
            }
            foreach(var rule in here.Where(r=>r.Used))
            {
                var row=rule;
                var actions=U.H(U.Right(Compact("编辑",delegate{PairEditor(row,-1);}),7),
                    Compact("删除",delegate{Confirm("删除 "+row.Title+" 规则？",PairKeys(row)+" 将恢复独立触发。","删除",delegate{
                        ChangePair(new KeyPair(row.Family,row.Index));
                    });}));
                actions.IsEnabled=row.Editable;
                body.Children.Add(U.Rule(12));
                body.Children.Add(SettingRow((row.Index+1).ToString("00")+"    "+PairKeys(row),PairCaption(row),actions));
            }
        }
        void ChangePair(KeyPair value)
        {
            if(!CanSelectBoard)return;
            var next=edit.Copy();value.Store(next);
            try{KeyPair.Validate(current,next);}
            catch(Exception error){HubMessage(error.Message,"Orange");return;}
            if(current.Same(next))return;
            superKind=value.Family;
            edit=next;DeviceEdited();DrawHub(true);FlushChanges();
        }
        void PairEditor(KeyPair original,int first)
        {
            if(!CanSelectBoard||!original.Editable)return;
            int family=original.Family;
            bool end=family==KeyPair.End;
            var source=current;
            var value=KeyPair.From(source,family,original.Index);
            if(first>=0)value.A=first;
            int focus=value.A<0?0:1;
            var all=KeyPair.All(edit).Where(r=>r.Used&&(r.Family!=family||r.Index!=value.Index)).ToArray();
            Func<int,bool> free=i=>Made68.Standard(edit["map"+i])&&!all.Any(r=>r.Includes(i));
            var map=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            var error=U.Text("",12.5,"Orange");
            var priority=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            var result=U.Text("",13,"Blue",true);
            var submit=U.Btn(original.Used?"更新规则":"添加规则",delegate{
                if(source!=current||value.A<0||value.B<0)return;
                Dismiss();ChangePair(value);
            },"Primary","White");
            Action paint=null;
            // Keep the header in one logical tree while the key choices change.
            var pickA=Compact("",delegate{focus=0;paint();});
            var pickB=Compact("",delegate{focus=1;paint();});
            pickA.MinWidth=pickB.MinWidth=116;
            var clear=Compact("重新选择",delegate{value.A=value.B=-1;focus=0;paint();});
            var choices=U.H(U.Right(pickA,8),U.Right(U.Text(end?"→":"＋",16,"Muted"),8),U.Right(pickB,18));
            var header=new DockPanel();
            DockPanel.SetDock(clear,Dock.Right);
            header.Children.Add(clear);
            header.Children.Add(choices);
            header.Children.Add(U.Right(result,10));
            paint=delegate{
                int right=end?Array.FindIndex(Made68.Defaults,k=>k==value.B):value.B;
                string a=value.A<0?"第一键":Made68.KeyName(value.A);
                string b=value.B<0?"第二键":end?CodeName(value.B):Made68.KeyName(value.B);
                pickA.Content="①   "+(value.A<0?"选择":"")+a;
                pickB.Content="②   "+(value.B<0?"选择":"")+b;
                pickA.Background=pickB.Background=U.B("Control");
                pickA.Foreground=pickB.Foreground=U.B("Ink");
                var selected=focus==0?pickA:pickB;
                selected.Background=U.B("BlueWash");selected.Foreground=U.B("Blue");
                AutomationProperties.SetItemStatus(pickA,focus==0?"选择中":"");
                AutomationProperties.SetItemStatus(pickB,focus==1?"选择中":"");
                if(family==KeyPair.Socd)
                {
                    var options=new[]{"后按优先",a+" 优先",b+" 优先","同时按下时中立"};
                    priority.Content=U.Segments(options,value.Mode,delegate(int n){value.Mode=n;paint();});
                }
                result.Text=value.A<0||value.B<0?"":
                    end?"松开 "+a+" 时点按 "+b:family==KeyPair.Rs?"同时按下时，行程更深的键生效":
                    new[]{"同时按下时，后按的键生效","同时按下时只输出 "+CodeName(source["map"+value.A]),
                        "同时按下时只输出 "+CodeName(source["map"+value.B]),"同时按下时两个键都不输出"}[value.Mode];
                map.Content=PositionPad(i=>null,i=>i==value.A?1:right==i?2:0,delegate(int i){
                    if(focus==0){value.A=i;focus=1;}
                    else{value.B=end?Made68.Defaults[i]:i;if(value.A<0)focus=0;}
                    paint();
                },i=>focus==1&&end?Made68.Standard(Made68.Defaults[i]):free(i),true);
                string issue="";
                if(value.A>=0&&value.B>=0)
                {
                    var next=source.Copy();value.Store(next);
                    try{KeyPair.Validate(source,next);}catch(Exception ex){issue=ex.Message;}
                }
                error.Text=issue;
                submit.IsEnabled=value.A>=0&&value.B>=0&&issue==""&&!original.Same(value);
            };
            var body=U.V(header,U.Above(map,12));
            if(family==KeyPair.Socd)
            {
                body.Children.Add(U.Above(priority,13));
                body.Children.Add(U.Above(SettingRow("完全触底动作","按键触底时启用设备的附加处理。",U.Switch("完全触底动作",value.Bottom!=0,delegate(bool on){value.Bottom=on?1:0;paint();})),12));
            }
            else body.Children.Add(U.Above(U.Paragraph(end?"第一键选择物理位置，第二键指定松开时发出的键值。":"两个键会按实际下压深度决定优先级。"),12));
            body.Children.Add(U.Above(error,6));body.Children.Add(U.Above(DialogActions(submit),7));paint();
            ShowSheet((original.Used?"编辑 ":"添加 ")+value.Title+"   ·   "+(value.Index+1),body,778);
        }
    }
}
