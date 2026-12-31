using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        SwitchView switchView;
        Action<int> keyLabels;
        TextBlock strokeHint,deadHint,travelCaption,switchSignature,strokeLength;
        void ClearTriggerView()
        {
            StopKeyAdjustment();actuationChoices=null;scopeHint=null;
            if(lampBoard!=null){lampBoard.DisposeView();lampBoard=null;}
            switchView=null;keyLabels=null;strokeHint=deadHint=travelCaption=selectionLabel=null;keyControls=null;
            switchSignature=strokeLength=null;
            ClearCalibrationView();
        }
        FrameworkElement TriggerSelector()
        {
            var pick=U.Segments(new[]{"触发 AP","快速 RT","死区 DZ"},tab,delegate(int n){
                tab=n;
                UpdateCaps();RefreshSwitch();
            },out keyLabels);
            pick.Width=252;pick.ToolTip="选择在键帽上显示的参数。按住 Ctrl 或拖动可多选。";
            AutomationProperties.SetName(pick,"键位图显示参数");
            var help=U.IconBtn("info","查看 AP、RP、RT、CRT 和 DZ 的含义",ParameterHelp,"Clear","Blue",17);
            AutomationProperties.SetName(help,"磁轴参数说明");
            return U.H(U.Right(pick,6),help);
        }
        void ParameterHelp()
        {
            var list=U.V(U.Paragraph("点选单键，按住 Ctrl 加选或拖动多选。切换键位图上方的参数，只会改变显示。",13,"Dim"));
            Action<string,string> add=delegate(string name,string hint){
                list.Children.Add(U.Rule(11));list.Children.Add(U.Text(name,14,"Ink",true));list.Children.Add(U.Above(U.Paragraph(hint),4));
            };
            add("AP    触发点  ·  Actuation Point","向下按到 AP，按键开始生效。上下拖动轴体旁的 AP 标记或点击刻度调整。松手保存，Esc 取消。彩色数字可以左右微调，也可以单击输入。");
            add("RP    释放点  ·  Reset Point","没有开启 RT 时，按键回弹到这里就会释放。这款键盘调节 AP 时，RP 会随之改变。");
            add("RT    快速触发  ·  Rapid Trigger","达到 AP 后，抬起足够距离就释放，再向下移动足够距离就重新触发。按下和抬起分别设置，例如上抬 0.10 mm 释放，再按 0.15 mm 触发。");
            add("CRT    连续快速触发  ·  Continuous Rapid Trigger","首次触发后，回到 AP 上方也能使用 RT，直到完全松开。");
            add("DZ    下死区  ·  Bottom Dead Zone","触底后，在这段距离内的细小回弹会被忽略。过小可能误释放，过大可能影响快速抬起。橙色局部图展示最底部的 0.10 mm。");
            add("实按联动","按下任一选中键，轴芯就跟随它移动。按住一个键再按另一个，图会跟随新按的键，松开后回到仍按住的键。带 ≈ 的毫米数由传感器读数和轴体总行程估算。离开触发页或切到后台即停止，不保存按键记录。");
            list.Children.Add(U.Above(U.Paragraph("选择多个按键时，轴体图以标题标出的按键为例。标有「多值」的参数在各键之间有差异，调节后选中的按键会统一使用这个数值。",12.5,"Dim"),14));
            ShowSheet("磁轴参数说明",list,543);
        }
        void FollowTrigger(string key)
        {
            int next=key=="ap"?0:key=="dead"?2:1;
            if(tab!=next){tab=next;if(keyLabels!=null)keyLabels(tab);}
            RefreshSwitch();
        }
        void RefreshSwitch()
        {
            if(switchView==null||selectedKeys.Count==0||edit==null||tab>2)return;
            if(!selectedKeys.Contains(sampleKey))sampleKey=selectedKeys.Min;
            var m=new SwitchMotion(edit,sampleKey);
            switchView.Show(m,tab);
            switchSignature.Text="轴体示意  ·  "+m.Key;
            strokeLength.Text="总行程 "+Millimetres(edit["max"+sampleKey]);
            RefreshDepthCaption();
            TriggerHints();
        }
        static Border TuningBlock(FrameworkElement content)
        {
            return U.Box(content,"Inset",15,16,13);
        }
        FrameworkElement TriggerPanel()
        {
            int max=selectedKeys.Min(i=>Math.Min(330,edit["max"+i]));
            var picture=switchView=new SwitchView();
            var feedback=travelCaption=U.Text("",12,"Dim");
            feedback.HorizontalAlignment=HorizontalAlignment.Center;
            var signature=switchSignature=U.Text("",14,"Ink",true);
            var total=strokeLength=U.Text("",12,"Dim");
            feedback.ToolTip="选好键，再按下对应的实体键。实按毫米数和触发状态依据传感器及设置估算，受上报精度限制。";
            var heading=U.Row(U.Right(signature,8),total);
            heading.MinHeight=30;
            var view=U.V(heading,U.Above(picture,7),U.Above(feedback,7));
            strokeHint=U.Text("",12,"Dim");deadHint=U.Text("",12,"Dim");
            scopeHint=U.Text("",12,"Dim");
            var ap=KeyRange("触发行程  AP","ap",10,max,10,"上下拖动 AP 标记，单击标记输入毫米数。白圆点只跟随实按。");
            var quick=new UniformGrid{Rows=1};
            foreach(int value in new[]{50,100,150,200,250})
            {
                int n=value;if(n>max)continue;
                var button=Compact((n*.01).ToString("0.0"),delegate{picture.Apply(n,true);});
                button.Tag=n;
                button.ToolTip="触发行程 "+Millimetres(n);
                button.Padding=new Thickness(1);button.MinHeight=28;button.Height=28;
                button.Margin=new Thickness(2.5,0,2.5,0);quick.Children.Add(button);
            }
            actuationChoices=quick.Children.OfType<Button>().ToArray();
            var dead=KeyRange("下死区  DZ","dead",0,10,1,"触底后回弹的忽略距离。每格 0.01 mm。");
            dead.ToolTip="触底时忽略小幅回弹，每格 0.01 mm。";
            var controls=U.V(ap,U.Above(quick,9),U.Above(strokeHint,9),U.Above(scopeHint,4),U.Rule(12),dead,U.Above(deadHint,8));
            if(AutoTrigger)
            {
                controls.IsEnabled=false;
                controls.ToolTip="自适应 RT 会接管触发点和下死区。切换至自定义后可手动调整。";
                ToolTipService.SetShowOnDisabled(controls,true);
            }
            var columns=new Grid();
            foreach(int weight in new[]{35,30,35})
                columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(weight,GridUnitType.Star)});
            Put(columns,U.Right(TuningBlock(view),7),0);
            Put(columns,U.Space(TuningBlock(controls),7,0,7,0),0,1);
            Put(columns,U.Space(TuningBlock(RapidOptions()),7,0,0,0),0,2);
            RefreshSwitch();
            return columns;
        }
    }
}
