using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static readonly int[] Movement={17,31,32,33};
        static readonly int[] Direction={56,65,66,67};
        readonly SortedSet<int> selectedKeys=new SortedSet<int>();
        readonly Button[] keyFaces=new Button[Made68.Count];
        readonly TextBlock[] legends=new TextBlock[Made68.Count],values=new TextBlock[Made68.Count];
        ContentControl keyControls;
        TextBlock selectionLabel;
        int sampleKey=17;
        void ResetKeySelection(){selectedKeys.Clear();selectedKeys.UnionWith(Movement);sampleKey=17;}
        void PickKeys(IEnumerable<int> indexes)
        {
            StopKeyAdjustment();
            int[] copy=indexes.ToArray();
            selectedKeys.Clear();selectedKeys.UnionWith(copy);
            if(copy.Length!=0)sampleKey=copy[0];
            UpdateCaps();BuildKeyEditor();
        }
        void PickKey(int i,bool many)
        {
            StopKeyAdjustment();
            if(!many)selectedKeys.Clear();
            if(!selectedKeys.Add(i)&&many)selectedKeys.Remove(i);
            sampleKey=selectedKeys.Contains(i)?i:selectedKeys.Count>0?selectedKeys.Min:17;
            UpdateCaps();BuildKeyEditor();
        }
        static double WidthUnit(int i){return MadeLayout.Units(i);}
        string KeyInfo(DeviceSettings s,int i,int page)
        {
            if(page==0)return (s["ap"+i]*.01).ToString("0.0");
            if(page==1)return s["rt"+i]==0?"关":s["adaptive"+i]==1?RapidPreference(s,i):(s["down"+i]*.01).ToString("0.00");
            if(page==2)return (s["dead"+i]*.01).ToString("0.00");
            if(page==5)return HexColor(s["rgb"+i]);
            if(page==9)return "#"+s.SwitchTypes[i];
            return CodeName(Made68.Binding(s,mappingLayer,i));
        }
        void UpdateCaps()
        {
            if(selectionLabel==null)return;
            selectionLabel.Text=selectedKeys.Count==0?"请选择按键":selectedKeys.Count==1?"已选 "+Made68.KeyName(selectedKeys.Min):
                "已选 "+selectedKeys.Count+" 个键";
            if(tab==5){if(lampBoard!=null)lampBoard.Refresh();return;}
            for(int i=0;i<Made68.Count;i++)
            {
                bool chosen=selectedKeys.Contains(i);
                string value=KeyInfo(edit,i,tab);
                bool changed=value!=KeyInfo(current,i,tab)||tab==1&&(edit["up"+i]!=current["up"+i]||
                    edit["down"+i]!=current["down"+i]||edit["cont"+i]!=current["cont"+i]);
                var b=keyFaces[i];
                b.Background=U.B(chosen?"Primary":changed?"BlueWash":"Surface");
                b.BorderBrush=U.B(chosen?"Clear":changed?"Blue":"Divider");
                legends[i].Foreground=U.B(chosen?"White":"Ink");values[i].Foreground=U.B(chosen?"White":changed?"Blue":"Dim");
                values[i].Text=value;
                AutomationProperties.SetItemStatus(b,chosen?"已选中":"");
                string detail=Made68.Names[i]+"  ·  触发 "+Millimetres(edit["ap"+i])+"\n快速触发 "+
                    (edit["rt"+i]==0?"关闭":(edit["adaptive"+i]==1?"自适应 · "+RapidPreference(edit,i):
                    "按下 "+Millimetres(edit["down"+i])+"，抬起 "+Millimetres(edit["up"+i]))+(edit["cont"+i]==1?" · 全程":""))+
                    "\n下死区 "+Millimetres(edit["dead"+i])+"\n背光 "+HexColor(edit["rgb"+i]);
                if(tab==3)detail=LayerTitles[mappingLayer]+"    "+Made68.KeyName(i)+"  →  "+BindingTitle(edit,Made68.Binding(edit,mappingLayer,i));
                if(tab==9)detail=Made68.KeyName(i)+"  ·  "+Made68.SwitchName(edit.SwitchTypes[i])+"\n总行程 "+Millimetres(edit["max"+i]);
                b.ToolTip=detail;AutomationProperties.SetHelpText(b,detail);
            }
        }
        FrameworkElement KeyMap()
        {
            var frame=new StackPanel();
            bool painting=false,adding=true;
            frame.LostMouseCapture+=delegate{painting=false;};
            frame.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(!painting)return;
                painting=false;if(Mouse.Captured==frame)Mouse.Capture(null);e.Handled=true;
            };
            int start=0;
            foreach(int count in new[]{15,15,14,14,10})
            {
                var line=new Grid();
                for(int c=0;c<count;c++)
                {
                    int i=start+c;
                    line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(WidthUnit(i),GridUnitType.Star)});
                    var label=legends[i]=U.Text(Made68.Names[i],13,"Ink",true);
                    var secondary=values[i]=U.Text("",tab<3?11.5:10.5,"Dim");
                    label.HorizontalAlignment=secondary.HorizontalAlignment=HorizontalAlignment.Center;
                    var b=keyFaces[i]=U.Btn(U.V(label,secondary),delegate{
                        PickKey(i,tab!=3&&(Keyboard.Modifiers&ModifierKeys.Control)!=0);
                    });
                    b.Margin=new Thickness(2.8,2.4,2.8,2.4);b.Padding=new Thickness(1,1,1,2);b.Height=tab<3?41:45;
                    b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    AutomationProperties.SetName(b,Made68.Names[i]+" 键");
                    b.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                        if(tab==3)return;
                        b.Focus();
                        if(!Mouse.Capture(frame,CaptureMode.SubTree))return;
                        painting=true;
                        PickKey(i,(Keyboard.Modifiers&ModifierKeys.Control)!=0);
                        adding=selectedKeys.Contains(i);e.Handled=true;
                    };
                    b.MouseEnter+=delegate{
                        if(!painting||Mouse.Captured!=frame||Mouse.LeftButton!=MouseButtonState.Pressed)return;
                        if(adding?selectedKeys.Add(i):selectedKeys.Remove(i)){
                            sampleKey=adding?i:selectedKeys.Count>0?selectedKeys.Min:17;UpdateCaps();BuildKeyEditor();
                        }
                    };
                    Put(line,b,0,c);
                }
                frame.Children.Add(line);start+=count;
            }
            return U.Box(frame,"Inset",15,8,8);
        }
        void KeysView(StackPanel body)
        {
            if(tab==4||tab==6||tab==12){Lighting(body);return;}
            if(tab==7){AxisPage(body);return;}
            if(tab==8){SuperPage(body);return;}
            if(tab==11){KeyboardDetails(body);return;}
            var groups=U.H(U.Right(Compact("W A S D",delegate{PickKeys(Movement);}),6),
                U.Right(Compact("方向键",delegate{PickKeys(Direction);}),6),
                U.Right(Compact("全选",delegate{PickKeys(Enumerable.Range(0,68));}),6),
                U.Right(Compact("反选",delegate{PickKeys(Enumerable.Range(0,68).Except(selectedKeys));}),6),
                Compact("清空",delegate{PickKeys(new int[0]);}));
            selectionLabel=U.Text("",14,"Ink",true);
            if(tab<3)selectionLabel.MinWidth=92;
            selectionLabel.ToolTip="拖动选取多个按键，或按住 Ctrl 加选、取消。";
            if(tab==3)
            {
                if(selectedKeys.Count>1){selectedKeys.Clear();selectedKeys.Add(sampleKey);}
                var layer=U.Segments(LayerTitles,mappingLayer,delegate(int n){mappingLayer=n;UpdateCaps();BuildKeyEditor();});
                layer.Width=342;
                body.Children.Add(U.Row(U.H(U.Right(selectionLabel,16),layer),U.Text("当前启用   ·   "+LayerTitles[edit["layer"]],13,"Muted")));
            }
            else body.Children.Add(U.Row(U.H(U.Right(selectionLabel,15),tab<3?TriggerSelector():tab==9?U.Text("按键下方为轴体编号",12,"Dim"):ColorDisplay()),groups));
            body.Children.Add(U.Above(tab==5?LightView(true):KeyMap(),tab<3?9:12));
            keyControls=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            body.Children.Add(U.Above(keyControls,KeyboardSection(tab)==0?14:19));
            UpdateCaps();BuildKeyEditor();
        }
        void SetSelected(string key,int n)
        {
            if((key=="ap"||key=="dead")&&AutoTrigger)return;
            foreach(int i in selectedKeys)
            {
                edit[key+i]=n;
                if(key=="ap")edit["release"+i]=Made68.Release(n);
                if(key=="down"&&edit["split"]==0)edit["up"+i]=n;
                if(key=="adaptive"&&n==0||key=="preference")edit["extreme"+i]=0;
            }
            if(tab<3){FollowTrigger(key);SyncTravel();}
            UpdateCaps();DeviceEdited();
        }
        FrameworkElement KeyFlag(string name,string id,string description,bool redraw)
        {
            int[] vals=selectedKeys.Select(i=>edit[id+i]).Distinct().ToArray();
            if(vals.Length>1)name+="  ·  部分开启";
            return SettingRow(name,description,U.Switch(name,vals.Length==1&&vals[0]!=0,delegate(bool on){
                SetSelected(id,on?1:0);if(redraw)BuildKeyEditor();
            }));
        }
        void BuildKeyEditor()
        {
            StopKeyAdjustment();actuationChoices=null;scopeHint=null;
            FilterTravelKeys();
            switchView=null;
            var controls=new StackPanel();
            keyControls.Content=controls;
            if(selectedKeys.Count==0)
            {
                controls.Children.Add(U.Paragraph("在键盘上选择要调整的按键，也可以使用上方的分组。"));return;
            }
            if(tab<3){controls.Children.Add(TriggerPanel());SyncTravel();return;}
            if(tab==5)ColorEditor(controls);
            if(tab==3)MappingControls(controls);
            if(tab==9)SwitchOptions(controls);
        }
    }
}
