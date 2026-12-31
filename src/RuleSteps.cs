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
        static Button StepButton(string title,Action click,bool selected=false)
        {
            var b=Compact(title,click,selected);
            b.Padding=new Thickness(3,1,3,1);b.Margin=new Thickness(3);
            b.ToolTip=title;return b;
        }
        static FrameworkElement DelayMode(SuperKey item,Action paint,Action refresh=null)
        {
            var mode=U.Segments(item.Family==0?new[]{"固定延迟","随机延迟"}:new[]{"逐步间隔","随机间隔"},
                item.Style,delegate(int n){item.Style=n;paint();});
            mode.Width=194;
            var min=RuleNumber(item.Style==0?"间隔":"最短",item.Min,0,65535,delegate(int n){item.Min=n;if(refresh!=null)refresh();});
            var max=RuleNumber("最长",item.Max,0,65535,delegate(int n){item.Max=n;if(refresh!=null)refresh();});
            return U.H(U.Right(mode,24),item.Style!=0||item.Family==0?U.Right(min,20):null,item.Style!=0?max:null);
        }
        void DksEditor(StackPanel body,SuperKey item,Action paint,Action<int,Action<int>> pick)
        {
            int span=Made68.DksTravel(current);
            bool absolute=Made68.DynamicDks(current);
            var diagram=new DksDiagram(item,span,absolute);
            body.MouseLeave+=delegate{diagram.Select(-1);};
            var points=U.H(U.Right(RuleNumber("① 浅触",item.First,10,span-10,delegate(int n){item.First=n;diagram.Reset();},true),22),
                U.Right(RuleNumber("② 深触",absolute?item.Second:span-item.Second,20,span,
                    delegate(int n){item.Second=absolute?n:span-n;diagram.Reset();},true),21),
                U.Text("点按阶段可切换动作",12,"Dim"));
            body.Children.Add(points);
            body.Children.Add(U.Above(DelayMode(item,paint),11));
            body.Children.Add(U.Above(diagram,11));
            var add=Compact("＋ 输出键",delegate{
                if(item.Steps.Count<8)pick(0,delegate(int k){item.Steps.Add(new Stroke(k,3));});
            },true);
            add.IsEnabled=item.Steps.Count<8;
            var head=new UniformGrid{Columns=6};
            head.Children.Add(add);
            foreach(string caption in new[]{"① 浅触按下","② 深触按下","③ 深触抬起","④ 浅触抬起","操作"})
            {
                var t=U.Text(caption,12.5,"Dim",true);
                t.HorizontalAlignment=HorizontalAlignment.Center;head.Children.Add(t);
            }
            body.Children.Add(U.Above(head,7));
            foreach(var step in item.Steps)
            {
                var action=step;
                var row=new UniformGrid{Columns=6};
                row.Children.Add(StepButton(CodeName(action.Key),delegate{pick(action.Key,k=>action.Key=k);},true));
                for(int n=0;n<4;n++)
                {
                    int offset=n*2;
                    string[] names={"—","按住","松开","点按"};
                    int[] cycle={3,2,0,1};
                    int state=(action.State>>offset)&3;
                    string stage=new[]{"按下至浅触","按下至深触","抬起到深触","抬起到浅触"}[n];
                    Button stepCell=null;
                    Action mark=delegate{
                        stepCell.Content=names[state];
                        stepCell.Background=U.B(state==0?"Inset":state==2?"Green":"Primary");
                        stepCell.Foreground=U.B(state==0?"Dim":"White");
                        stepCell.ToolTip=stage+"   ·   "+names[state]+"\n点击切换为"+(state==2?"无动作":names[cycle[state]]);
                        AutomationProperties.SetName(stepCell,CodeName(action.Key)+"，"+stage+"，"+names[state]);
                    };
                    stepCell=StepButton("",delegate{
                        state=cycle[state];action.State=(action.State&~(3<<offset))|(state<<offset);mark();diagram.Reset();
                    });
                    int column=n;
                    stepCell.MouseEnter+=delegate{diagram.Select(column);};
                    stepCell.GotKeyboardFocus+=delegate{diagram.Select(column);};
                    mark();row.Children.Add(stepCell);
                }
                row.Children.Add(StepButton("移除",delegate{item.Steps.Remove(action);paint();}));
                body.Children.Add(U.Above(row,3));
            }
            if(item.Steps.Count==0)body.Children.Add(U.Above(U.Box(U.Paragraph("添加输出键后，在四个阶段里选择点按、按住或松开。一次按住需要配一次松开。"),"Inset",9,13,15),10));
        }
        void AdvancedEditor(StackPanel body,SuperKey item,Action paint,Action<int,Action<int>> pick,bool existing)
        {
            int index=Array.IndexOf(AdvancedTypes,item.Style);
            var types=U.Segments(AdvancedTypes.Select(n=>SuperKey.Styles[n]).ToArray(),index,delegate(int n){
                if(index==n)return;
                ConfigureStyle(item,AdvancedTypes[n]);
                paint();
            });
            body.Children.Add(types);
            string[] hints={
                "一次按键可同时输出最多六个键，例如 Ctrl 和 C。",
                "按绑定键可锁定或解锁下方选定的按键。",
                "在设定时间前松开会触发轻点，按到设定时间会触发长按。",
                "短按切换按住与松开，长按按常规按键工作。",
                "从浅到深依次切换三个输出。请按行程递增的顺序设置。"
            };
            body.Children.Add(U.Above(U.Paragraph(hints[index]),13));
            if(index<2)
            {
                var entries=new UniformGrid{Columns=3};
                for(int n=0;n<item.Steps.Count;n++)
                {
                    int i=n;
                    var step=item.Steps[i];
                    var remove=U.IconBtn("close","移除 "+CodeName(step.Key),delegate{item.Steps.RemoveAt(i);paint();});
                    entries.Children.Add(U.Row(StepButton(CodeName(step.Key),delegate{pick(step.Key,k=>step.Key=k);},true),remove));
                }
                if(item.Steps.Count<item.Capacity)entries.Children.Add(StepButton("＋ 添加按键",delegate{
                    pick(0,k=>item.Steps.Add(new Stroke(k)));
                }));
                body.Children.Add(U.Above(entries,15));return;
            }
            Func<int,string,Button> output=delegate(int i,string name){
                int code=i<item.Steps.Count?item.Steps[i].Key:0;
                var button=Compact(code==0?"＋ 选择输出键":CodeName(code),delegate{
                    pick(code,delegate(int value){
                        while(item.Steps.Count<=i)item.Steps.Add(new Stroke(0));
                        item.Steps[i].Key=value;
                    });
                },code!=0);
                button.ToolTip=name+"  ·  "+(code==0?"选择输出键":CodeName(code));
                AutomationProperties.SetName(button,(string)button.ToolTip);
                button.Height=37;button.FontSize=14;button.FontWeight=FontWeights.SemiBold;
                return button;
            };
            if(index==4)
            {
                var columns=new FrameworkElement[3];
                var order=U.Text("",12.5,"Orange");
                int limit=Math.Min(330,Made68.DksTravel(current));
                Action verify=delegate{
                    bool valid=item.First<item.Second&&item.Second<item.Third;
                    order.Visibility=valid?Visibility.Collapsed:Visibility.Visible;
                    order.Text="请让下一段比上一段更深，最深可设 "+Millimetres(limit)+"。";
                };
                var measures=new[]{item.First,item.Second,item.Third};
                for(int j=0;j<3;j++)
                {
                    int i=j;
                    string name=new[]{"浅按","中段","深按"}[i];
                    var field=RuleNumber("深度",measures[i],10,limit,delegate(int k){
                        if(i==0)item.First=k;else if(i==1)item.Second=k;else item.Third=k;
                        verify();
                    },true,name+"深度");
                    var caption=U.Row(U.Text(name,14,"Ink",true),U.Text("0"+(i+1),12.5,"Dim"));
                    columns[i]=U.Box(U.V(caption,U.Above(field,13),U.Above(output(i,name),11)),"Surface",10,14,13);
                }
                verify();
                body.Children.Add(U.Above(U.Box(U.Cols(10,columns),"Inset",14,10,10),14));
                body.Children.Add(U.Above(order,5));return;
            }
            var tap=U.Text("",12.5,"Muted");var hold=U.Text("",12.5,"Muted");
            Action update=delegate{
                tap.Text="短于 "+item.First+" ms";
                hold.Text="达到 "+item.First+" ms";
            };
            var duration=RuleNumber("长按时间",item.First,100,1000,delegate(int n){item.First=n;update();});
            update();
            if(index==2)
            {
                body.Children.Add(U.Above(duration,15));
                var quick=U.V(U.Row(U.Text("轻点",14,"Ink",true),tap),U.Above(output(1,"轻点"),12));
                var longPress=U.V(U.Row(U.Text("长按",14,"Ink",true),hold),U.Above(output(0,"长按"),12));
                body.Children.Add(U.Above(U.Cols(12,U.Box(quick,"Inset",12,16,15),U.Box(longPress,"Inset",12,16,15)),14));
            }
            else
            {
                var key=output(0,"切换输出");
                key.Width=195;
                body.Children.Add(U.Above(U.Box(U.Row(duration,U.H(U.Right(U.Text("切换输出",13,"Ink",true),12),key)),"Inset",12,16,14),15));
            }
        }
    }
}
