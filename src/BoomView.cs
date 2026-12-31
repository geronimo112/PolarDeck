using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        StackPanel boomPanel;
        static readonly string[] BoomHints={
            "低于门限的声音会被压低。调得越高，越不容易收进轻声。",
            "减少键盘声、风扇声等背景噪声。",
            "提升说话声的辨识度。",
            "减小说话时忽大忽小的音量差异。",
            "减弱截止频率以下的低频风声和震动。",
            "在耳机里听到自己的声音。建议从较低的监听音量开始。"
        };
        FrameworkElement BoomTile(int index)
        {
            bool side=index==5;
            string label=side?"麦克风监听":BoomSettings.Labels[index];
            bool enabled=side?edit["side"]!=0:boomEdit.On[index];
            int min=side?0:BoomSettings.Minimum[index],max=side?15:BoomSettings.Maximum[index];
            string suffix=side?" / 15":index==BoomSettings.Gate?" dB":index==BoomSettings.Highpass?" Hz":"%";
            var level=Adjust(side?"监听强度":label,side?edit["level"]:boomEdit.Values[index],min,max,1,n=>n+suffix,delegate(int n){
                if(side){edit["level"]=n;DeviceEdited();}
                else EditBoom(s=>s.Values[index]=n);
            },inline:true);
            Action<bool> display=on=>{level.Opacity=on?1:.78;};
            display(enabled);
            var toggle=U.Switch(label,enabled,delegate(bool on){
                if(side){edit["side"]=on?1:0;DeviceEdited();}
                else EditBoom(s=>s.On[index]=on);
                display(on);
            });
            var title=U.Text(label,14,"Ink",true);
            title.ToolTip=toggle.ToolTip=BoomHints[index];
            AutomationProperties.SetHelpText(toggle,BoomHints[index]);
            var card=U.Box(U.V(U.Row(title,toggle),U.Above(level,8)),"Inset",13,15,11);
            if(!side&&boomEdit.Bypassed){card.IsEnabled=false;card.Opacity=.65;}
            return card;
        }
        FrameworkElement BoomModuleAction()
        {
            var action=U.Btn("耳麦控制组件",BoomModuleDialog,"Clear","Blue","查看本机组件或保留控制文件副本");
            action.Padding=new Thickness(8,1,2,1);action.FontSize=12.5;action.MinHeight=26;
            return action;
        }
        void FillBoomPanel()
        {
            boomPanel.Children.Clear();
            var panel=boomPanel;
            if(boomEdit==null)
            {
                bool loading=boomError==null;
                var details=U.V(Heading(loading?"正在读取耳麦输入设置…":"耳麦音效暂不可用",
                    loading?"正在核对 BlackShark V2 Pro 的输入端点。":boomError),
                    loading?null:U.Above(U.Paragraph("监听、Windows 耳麦音量和静音仍可使用。",12.5,"Dim"),5));
                details.VerticalAlignment=VerticalAlignment.Center;
                panel.Children.Add(U.Cols(20,BoomTile(5),details));
                if(!loading)panel.Children.Add(U.Above(BoomModuleAction(),9));
                return;
            }
            if(boomEdit.Bypassed)panel.Children.Add(U.Space(U.Paragraph("Windows 已关闭此耳麦的音频增强。重新开启后按 F5 读取。",13,"Orange"),0,0,0,10));
            panel.Children.Add(U.Cols(12,BoomTile(0),BoomTile(1),BoomTile(2)));
            panel.Children.Add(U.Above(U.Cols(12,BoomTile(3),BoomTile(4),BoomTile(5)),12));

            bool enabled=boomEdit.On[BoomSettings.Equalizer];
            int preset=boomEdit.Preset;
            var label=U.Text(preset<0?"自定义":BoomSettings.Names[preset],12.5,"Blue",true);
            var toggle=U.Switch("耳麦均衡器",enabled,delegate(bool on){
                EditBoom(s=>s.On[BoomSettings.Equalizer]=on,true);
            });
            var left=U.H(U.Right(U.Text("耳麦均衡器",16,"Ink",true),13),U.Right(toggle,13),label);
            Action<int> select;
            var options=U.Segments(BoomSettings.Names,preset,delegate(int n){
                EditBoom(s=>s.Gains=BoomSettings.Curve(n),true);
            },out select);
            options.Width=376;
            AutomationProperties.SetName(options,"耳麦 EQ 预设");
            var curve=CurveControls(boomEdit.Gains,delegate(int[] values){
                EditBoom(s=>s.Gains=(int[])values.Clone());
                int mode=boomEdit.Preset;select(mode);
                label.Text=mode<0?"自定义":BoomSettings.Names[mode];
            },"耳麦均衡器",BoomSettings.Bands,144);
            var eq=U.V(U.Row(left,options),U.Above(curve,11));
            eq.IsEnabled=!boomEdit.Bypassed;
            panel.Children.Add(U.Above(eq,18));
            var note=enabled?"拖动圆点调节增益，双击归零。":"均衡器已关闭，打开后曲线才生效。";
            panel.Children.Add(U.Above(U.Row(U.Paragraph(note+"  各项关闭时也能先调数值，建议先调低监听强度。",12.5,"Dim"),BoomModuleAction()),8));
        }
        void BoomView(StackPanel body)
        {
            boomPanel=new StackPanel();
            body.Children.Add(U.Above(boomPanel,3));
            LoadBoom();FillBoomPanel();
        }
    }
}
