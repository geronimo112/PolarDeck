using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        LampBoard lampBoard;
        bool paletteView=true;
        void SyncLights()
        {
            if(lampBoard!=null)lampBoard.Activate(HubLive&&IsVisible&&IsActive&&overlay==null&&
                active==Peripheral.MelGeek&&KeyboardSection(tab)==4&&edit!=null&&!hubMissing);
        }
        void PreviewLamp(KeyEventArgs e)
        {
            if(lampBoard==null||overlay!=null||e.IsRepeat||Keyboard.Modifiers!=ModifierKeys.None||
                e.OriginalSource is TextBox||!HubLive||!IsActive||active!=Peripheral.MelGeek)return;
            int code=MacroTape.FromKey(e.Key);
            if(code!=0&&code!=41)lampBoard.Hit(Array.IndexOf(Made68.Defaults,(byte)code));
        }
        FrameworkElement LightView(bool editor)
        {
            var lights=lampBoard=new LampBoard(()=>edit,selectedKeys,editor,delegate(int i,bool many,bool on){
                if(!many)selectedKeys.Clear();
                if(on)selectedKeys.Add(i);else selectedKeys.Remove(i);
                sampleKey=on?i:selectedKeys.Count==0?17:selectedKeys.Min;
                UpdateCaps();BuildKeyEditor();
            });
            lights.ShowColors=editor&&paletteView;
            if(editor)lights.ClearColor=delegate(int i){
                if(edit["rgb"+i]==0)return;
                edit["rgb"+i]=0;UpdateCaps();BuildKeyEditor();DeviceEdited();
            };
            var frame=new Viewbox{Child=lights,Stretch=System.Windows.Media.Stretch.Uniform,
                MaxHeight=editor?286:286,HorizontalAlignment=HorizontalAlignment.Center};
            return frame;
        }
        bool matchLightBar;
        static string LampTitle(DeviceSettings state,int page)
        {
            if(page==6)return Made68.BarNames[state["bar"]];
            var match=LightingTheme.Library.FirstOrDefault(t=>t.Matches(state));
            string mode=Made68.LightNames[state["mode"]];
            return match==null?mode:match.Name+"   ·   "+mode;
        }
        static string LampTip(DeviceSettings state,int page)
        {
            if(page==6)
                return state["bar"]==0?"灯箱已关闭，按键灯光保持独立。":"只调整透明灯箱，按键灯光保持独立。";
            int mode=state["mode"];
            if(mode==5||mode==6)return "在当前窗口按下实体键，查看对应轴位的灯光变化。";
            if(page==12)return "配色按实际轴位生成，写入后可离线使用。";
            if(mode==0)return "按键背光已关闭，灯箱保持独立。";
            if(mode==1)return "常亮显示每颗灯珠的颜色，可在「逐键配色」中修改。";
            if(mode==2||mode==4||mode>=8)return "此模式由键盘自动生成颜色。";
            return state["random"+mode]==1?"随机换色已开启，由键盘自动配色。":"使用当前的逐键配色。";
        }
        static void PaintLamp(DeviceSettings state,int page,int index,bool bar)
        {
            if(page==6)state["bar"]=index;
            else if(page==12)LightingTheme.Library[index].Apply(state,bar);
            else state["mode"]=index;
        }
        void Lighting(StackPanel body)
        {
            int page=tab,mode=edit["mode"];
            bool themes=page==12,box=page==6;
            var titles=box?Made68.BarNames:themes?LightingTheme.Library.Select(t=>t.Name).ToArray():
                Made68.LightNames.Concat(new[]{"自定义配色"}).ToArray();
            var stage=U.V();
            var status=U.Text("",12,"Muted",true);
            var title=U.Text("",17,"Ink",true);
            var hint=U.Paragraph("",12.5,"Dim");
            var board=LightView(false);
            var surface=lampBoard;
            Action<DeviceSettings> show=delegate(DeviceSettings sample){
                if(lampBoard!=surface)return;
                surface.Preview(sample);
                var state=sample??edit;
                title.Text=LampTitle(state,page);
                status.Text=sample==null?"当前设置":"悬停预览";
                status.Foreground=U.B(sample==null?"Muted":"Blue");
                hint.Text=LampTip(state,page);
            };
            show(null);
            var head=U.H(U.Right(title,11),status);
            var other=Compact(box?"按键灯效":"逐键配色",delegate{tab=box?4:5;DrawHub();});
            var view=U.Box(U.V(U.Row(head,other),U.Above(board,17),U.Above(hint,15)),"Inset",16,18,16);
            view.Background=U.Gradient(U.Dark?"#2A2C31":"#F5F6F9",U.Dark?"#242529":"#ECEDF2",87);
            stage.Children.Add(view);
            if(themes)LightThemeControls(stage);
            else if(box)BarControls(stage);
            else ModeControls(stage,mode);
            var gallery=new UniformGrid{Columns=2,Rows=6};
            for(int i=0;i<titles.Length;i++)
            {
                int id=i;bool custom=page==4&&i==11;
                bool picked=!custom&&(themes?LightingTheme.Library[id].Matches(edit):id==edit[box?"bar":"mode"]);
                var label=U.Text(titles[id],12.5,picked?"Blue":"Ink",picked);
                label.TextAlignment=TextAlignment.Center;
                var tile=U.V(LampSample.Draw(edit,page,id),U.Above(label,4));
                var btn=U.Btn(tile,delegate{
                    if(lampBoard!=surface)return;
                    show(null);
                    if(custom){tab=12;DrawHub();return;}
                    if(picked&&!themes)return;
                    PaintLamp(edit,page,id,matchLightBar);
                    DeviceEdited();DrawHub(true);
                },picked?"BlueWash":"Inset");
                btn.Height=71;btn.Padding=new Thickness(5,4,5,4);btn.Margin=new Thickness(4);
                if(picked)btn.BorderBrush=U.B("Blue");
                if(!custom)
                {
                    btn.MouseEnter+=delegate{
                        if(lampBoard!=surface||overlay!=null||picked&&!themes)return;
                        var sample=edit.Copy();PaintLamp(sample,page,id,matchLightBar);show(sample);
                    };
                    btn.MouseLeave+=delegate{show(null);};
                }
                AutomationProperties.SetName(btn,(themes?"灯光主题 ":box?"灯箱 ":"按键灯效 ")+titles[id]);
                AutomationProperties.SetItemStatus(btn,picked?"当前设置":"");
                gallery.Children.Add(btn);
            }
            var right=U.V(U.Space(U.Row(U.Text(themes?"灯光主题":box?"灯箱效果":"按键灯效",15,"Ink",true),
                U.Text("悬停预览，点击应用",12,"Dim")),5,0,5,8),gallery);
            right.Width=270;
            body.Children.Add(U.Row(U.Right(stage,19),right));
        }
        void ModeControls(StackPanel body,int mode)
        {
            bool press=mode==5||mode==6;
            if(mode==0)return;
            string brightness="light"+mode,speed="speed"+mode;
            var speedControl=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            int limit=-1;
            Action adjustSpeed=delegate{
                int max=Made68.LightSpeedMax(edit[brightness]);
                if(max==limit||mode==1)return;
                limit=max;
                if(limit==1)speedControl.Content=Heading("速度    1","提高亮度后，可调节速度。");
                else speedControl.Content=Adjust("速度",Math.Min(edit[speed],limit),1,limit,1,n=>n+" / "+limit,
                    delegate(int n){edit[speed]=n;DeviceEdited();},"速度上限随亮度变化。");
            };
            adjustSpeed();
            int minimum=mode==2||mode>=8?12:0;
            var level=Adjust("亮度",edit[brightness],minimum,60,1,n=>n+" / 60",delegate(int n){
                edit[brightness]=n;
                if(mode>1&&edit[speed]>Made68.LightSpeedMax(n))edit[speed]=Made68.LightSpeedMax(n);
                adjustSpeed();DeviceEdited();
            },"亮度超过 36 可能影响触发。");
            body.Children.Add(U.Above(mode==1?(FrameworkElement)level:U.Cols(26,level,speedControl),13));
            if(!edit.Has("random"+mode))return;
            var random=FlagSetting(press?"按下时随机换色":"随机颜色",null,"random"+mode);
            FrameworkElement direction=new Border();
            if(press)
            {
                string[] options=mode==5?new[]{"正向涟漪","反向涟漪"}:new[]{"按下渐亮","按下渐暗"};
                direction=Choice("效果",null,options,1-edit["rising"+mode],delegate(int n){
                    edit["rising"+mode]=1-n;DeviceEdited();
                },173);
            }
            body.Children.Add(U.Above(press?U.Cols(21,random,direction):random,13));
        }
        FrameworkElement ColorDisplay()
        {
            var option=U.Segments(new[]{"灯珠颜色","当前灯效"},paletteView?0:1,delegate(int n){
                paletteView=n==0;
                if(lampBoard!=null){lampBoard.ShowColors=paletteView;lampBoard.Refresh();}
            });
            option.Width=168;AutomationProperties.SetName(option,"逐键配色显示方式");return option;
        }
    }
}
