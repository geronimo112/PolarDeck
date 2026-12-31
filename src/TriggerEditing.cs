using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        KeyDial adjustingKey;
        int previousLabels;
        Button[] actuationChoices;
        TextBlock scopeHint;

        void RefreshDepthCaption()
        {
            if(switchView==null||switchView.Motion==null||travelCaption==null)return;
            var m=switchView.Motion;
            string measured=(m.Depth>0?"≈ ":"")+Millimetres(m.Depth);
            string caption=adjustingKey==null?measured+"    ·    "+m.Hint:
                "实按 "+measured+"    ·    "+(adjustingKey==switchView?"AP":adjustingKey.Field=="dead"?"DZ":"RT")+
                " 预览 "+Millimetres(adjustingKey.Showing);
            if(travelCaption.Text!=caption)travelCaption.Text=caption;
        }
        void StopKeyAdjustment()
        {
            if(adjustingKey!=null)adjustingKey.CancelGesture();
        }
        bool DuringKeyAdjustment(KeyEventArgs e)
        {
            if(adjustingKey==null||!adjustingKey.Sliding)return false;
            if(e.Key==Key.Escape)StopKeyAdjustment();
            else if(e.Key==Key.Q&&Keyboard.Modifiers==ModifierKeys.Control){StopKeyAdjustment();return false;}
            e.Handled=true;return true;
        }
        void MarkActuation(int chosen)
        {
            if(actuationChoices==null)return;
            foreach(var choice in actuationChoices)
            {
                bool selected=(int)choice.Tag==chosen;
                choice.Background=U.B(selected?"Primary":"Control");
                choice.Foreground=U.B(selected?"White":"Ink");
                AutomationProperties.SetItemStatus(choice,selected?"当前行程":"");
            }
        }
        void TriggerHints()
        {
            if(switchView==null||switchView.Motion==null||edit==null||selectedKeys.Count==0)return;
            var m=switchView.Motion;
            bool mixed=selectedKeys.Any(i=>edit["release"+i]!=m.Rp);
            strokeHint.Text=mixed?"各键释放点 RP 不同":"普通释放点 RP   "+Millimetres(m.Rp);
            deadHint.Text=selectedKeys.Any(i=>edit["dead"+i]!=m.Dead)?"各键的触底保护距离不同":
                m.Dead==0?"未开启触底保护":"触底后忽略 "+Millimetres(m.Dead)+" 的回弹";
            MarkActuation(selectedKeys.Any(i=>edit["ap"+i]!=m.Ap)?-1:m.Ap);
            if(scopeHint!=null)
            {
                scopeHint.Text=AutoTrigger?"自适应 RT 正在控制触发点和死区":
                    switchView.Limit<330?"所选按键上限 "+Millimetres(switchView.Limit):"竖向拖动 AP，或点击数值输入";
            }
            if(adjustingKey!=null)ShowTravelPreview(adjustingKey);
        }
        void ShowTravelPreview(KeyDial dial)
        {
            int val=dial.Showing;
            bool linked=edit["split"]==0;
            if(dial.Field=="ap")
            {
                strokeHint.Text="普通释放点 RP   "+Millimetres(Made68.Release(val));
                MarkActuation(val);
            }
            if(dial.Field=="dead")
            {
                switchView.DeadPreview=val;
                deadHint.Text=val==0?"未开启触底保护":"触底后忽略 "+Millimetres(val)+" 的回弹";
            }
            if(dial.Field=="down")switchView.DownPreview=val;
            if(dial.Field=="up"||dial.Field=="down"&&linked)switchView.UpPreview=val;
            string label=(val*.01).ToString(dial.Field=="ap"?"0.0":"0.00",
                System.Globalization.CultureInfo.InvariantCulture);
            foreach(int i in selectedKeys)values[i].Text=label;
            RefreshDepthCaption();switchView.InvalidateVisual();
            if(hubStatus!=null&&!hubWriting)
            {
                string group=selectedKeys.Count==1?Made68.KeyName(selectedKeys.Min):selectedKeys.Count+" 个键";
                hubStatus.Text=group+"  ·  "+AutomationProperties.GetName(dial)+"  "+Millimetres(val)+"     松开保存到板载，Esc 取消";
                hubStatus.Foreground=U.B("Blue");
                hubStatus.ToolTip=hubStatus.Text;
            }
        }
        void PreviewKeyDial(KeyDial dial,int? stop)
        {
            if(!stop.HasValue)
            {
                if(adjustingKey!=dial)return;
                adjustingKey=null;
                if(switchView==null||current==null||edit==null||active!=Peripheral.MelGeek||tab>2||selectedKeys.Count==0)return;
                tab=previousLabels;
                if(keyLabels!=null)keyLabels(tab);
                switchView.UpPreview=switchView.DownPreview=switchView.DeadPreview=null;
                switchView.Mode=tab;
                TriggerHints();RefreshDepthCaption();UpdateCaps();switchView.InvalidateVisual();UpdateHubFooter();
                return;
            }
            int page=dial.Field=="ap"?0:dial.Field=="dead"?2:1;
            if(adjustingKey==null)
            {
                adjustingKey=dial;previousLabels=tab;
                if(tab!=page){tab=page;if(keyLabels!=null)keyLabels(page);UpdateCaps();}
            }
            ShowTravelPreview(dial);
        }

        FrameworkElement KeyRange(string name,string key,int min,int max,int step,string hint)
        {
            var owner=switchView;
            int[] keys=selectedKeys.ToArray();
            int initial=edit[key+keys[0]];
            bool joined=key=="down"&&edit["split"]==0;
            bool multiple=keys.Any(i=>edit[key+i]!=initial||joined&&edit["up"+i]!=initial);
            bool ap=key=="ap",dead=key=="dead";
            KeyDial rail=ap?(KeyDial)owner:new TravelDistance(key,joined);
            rail.Locked=(ap||dead)&&AutoTrigger;
            rail.Focusable=!rail.Locked;
            rail.Available=delegate{
                if(switchView!=owner||active!=Peripheral.MelGeek||current==null||edit==null||tab>2||
                   hubReading||BlockControls||closing||overlay!=null||!keys.SequenceEqual(selectedKeys))return false;
                return ap||dead?!AutoTrigger:keys.Any(i=>edit["rt"+i]!=0)&&SharedRapid("adaptive")==0;
            };
            var pill=Compact("",delegate{},true);
            bool separate=!ap&&!dead&&!joined;
            pill.MinWidth=77;pill.MinHeight=pill.Height=separate?26:28;pill.Padding=new Thickness(8,2,8,2);
            string color=ap||joined?"Blue":dead||key=="up"?"Orange":"Green";
            pill.Background=U.B(color+"Wash");pill.Foreground=U.B(color);
            if(rail.Locked||!ap&&!dead&&!keys.Any(i=>edit["rt"+i]!=0))
            {
                pill.Background=U.B("Control");pill.Foreground=U.B("Dim");pill.Opacity=1;
            }
            AutomationProperties.SetName(rail,name);AutomationProperties.SetName(pill,"输入"+name);
            AutomationProperties.SetHelpText(rail,hint??"拖动调节。按 Esc 取消，方向键微调。");
            rail.DisplayNumber=delegate(int value,bool mixed){
                string label=mixed?"多值":Millimetres(value);
                pill.Content=label;
                if(!ap)AutomationProperties.SetItemStatus(rail,label);
            };
            rail.PreviewStop=delegate(int? n){PreviewKeyDial(rail,n);};
            rail.SaveStop=delegate(int n){SetSelected(key,n);};
            rail.End=FinishAdjustment;
            rail.EnterNumber=delegate{
                var stops=Enumerable.Range(0,1+(rail.Limit-min)/step).Select(i=>min+i*step).ToArray();
                int initialValue=ap&&owner.Motion!=null?Math.Min(rail.Limit,owner.Motion.Ap):rail.Original;
                EnterSetting(name,initialValue,stops,100,Millimetres,delegate(int index){rail.Apply(stops[index],true);});
            };
            rail.AttachNumber(pill);
            rail.BindStops(key,min,max,step,initial,multiple);
            var title=U.Row(U.Right(U.Text(name,14,"Ink",true),8),pill);
            if(ap||dead)title.MinHeight=30;
            if(ap)return title;
            var block=U.V(title,U.Above(rail,separate?3:4));
            if(dead)
            {
                var middle=U.Text("0.05",11,"Dim");middle.HorizontalAlignment=HorizontalAlignment.Center;
                var high=U.Text("0.10 mm",11,"Dim");high.HorizontalAlignment=HorizontalAlignment.Right;
                block.Children.Add(U.Cols(0,U.Text("0",11,"Dim"),middle,high));
            }
            return block;
        }
    }
}
