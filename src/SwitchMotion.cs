using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Animation;

namespace NT1Desk
{
    // Settings are in hundredths of a millimetre. The live trigger byte is a
    // relative measurement. Project it onto the switch's reported stroke.
    internal sealed class SwitchMotion
    {
        internal readonly int Index,Max,Ap,Rp,Down,Up,Dead;
        internal readonly bool Rapid,Continuous,Adaptive;
        internal readonly string Key;
        internal int Depth,Anchor;
        internal bool Pressed,Armed,ResetAboveAp;
        internal int ResetAt{get{return Continuous?0:Ap;}}
        internal double RangeStart{get{return Rapid?Math.Min(1,ResetAt/(double)Max):1;}}
        internal SwitchMotion(DeviceSettings s,int i)
        {
            Index=i;Max=Math.Max(1,s["max"+i]);Key=Made68.KeyName(i);
            Ap=s["ap"+i];Rp=s["release"+i];Dead=s["dead"+i];
            Down=s["down"+i];Up=s["up"+i];Rapid=s["rt"+i]!=0;Continuous=Rapid&&s["cont"+i]!=0;
            Adaptive=Rapid&&s["adaptive"+i]!=0;
        }
        internal SwitchMotion Copy(){return (SwitchMotion)MemberwiseClone();}
        internal bool Matches(SwitchMotion other)
        {
            return other!=null&&Index==other.Index&&Max==other.Max&&Ap==other.Ap&&Rp==other.Rp&&Up==other.Up&&Down==other.Down&&
                Dead==other.Dead&&Rapid==other.Rapid&&Continuous==other.Continuous&&Adaptive==other.Adaptive;
        }
        internal bool SameFrame(SwitchMotion other)
        {
            return Matches(other)&&Depth==other.Depth&&Anchor==other.Anchor&&Pressed==other.Pressed&&Armed==other.Armed&&ResetAboveAp==other.ResetAboveAp;
        }
        internal int Next
        {
            get
            {
                if(!Rapid)return Pressed?Rp:Ap;
                if(!Armed)return Ap;
                if(Pressed)return Math.Max(ResetAt,Math.Min(Max-Dead,Anchor-Up));
                return Math.Min(Max,Anchor+Down);
            }
        }
        internal string State
        {
            get{return Pressed?"已触发":Armed?"已释放":ResetAboveAp?"已重置":Depth==0?"已松开":"未触发";}
        }
        internal string Hint
        {
            get
            {
                if(Adaptive&&Armed)return Pressed?"↑ 抬起释放  ·  自适应 RT":"↓ 再按触发  ·  自适应 RT";
                string point=(Next*.01).ToString("0.00",CultureInfo.InvariantCulture)+" mm";
                if(ResetAboveAp)return "↓ 需按回 AP "+point;
                if(Pressed)return "↑ 抬至 "+point+" 释放";
                return (Armed?"↓ 再按至 ":"↓ 按至 ")+point+" 触发";
            }
        }
        // RT measures from the most recent reversal, not from a fixed second AP.
        // CRT keeps that state above AP and re-arms only at the top of travel.
        internal void Advance(int depth)
        {
            int previous=Depth;
            Depth=Math.Max(0,Math.Min(Max,depth));
            if(Depth==0){Pressed=Armed=ResetAboveAp=false;Anchor=0;return;}
            if(!Rapid){Pressed=Pressed?Depth>Rp:Depth>=Ap;return;}
            if(!Continuous&&Depth<Ap){ResetAboveAp|=Armed;Pressed=Armed=false;Anchor=0;return;}
            if(!Armed)
            {
                if(Depth>=Ap){Pressed=Armed=true;ResetAboveAp=false;Anchor=Depth;}
                return;
            }
            if(Pressed)
            {
                Anchor=Math.Max(Depth,Anchor);
                if(Depth<previous&&Depth<=Next){Pressed=false;Anchor=Depth;}
            }
            else
            {
                Anchor=Math.Min(Depth,Anchor);
                if(Depth>previous&&Depth>=Next){Pressed=true;Anchor=Depth;}
            }
        }
    }

    internal sealed partial class SwitchView : KeyDial
    {
        internal SwitchMotion Motion;
        internal int Mode;
        // Only a setting change animates this normalized boundary. The stem,
        // measured position and activation state always use the real sample.
        internal static readonly DependencyProperty EdgeProperty=DependencyProperty.Register("RangeEdge",typeof(double),typeof(SwitchView),
            new FrameworkPropertyMetadata(1.0,FrameworkPropertyMetadataOptions.AffectsRender));
        internal double RangeEdge{get{return (double)GetValue(EdgeProperty);}}
        internal void AnimateEdge(double from)
        {
            if(Motion==null||!SystemParameters.ClientAreaAnimation||Math.Abs(from-Motion.RangeStart)<.0001)return;
            var slide=new DoubleAnimation(from,Motion.RangeStart,TimeSpan.FromMilliseconds(280)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            BeginAnimation(EdgeProperty,slide,HandoffBehavior.SnapshotAndReplace);
        }
        internal SwitchView()
        {
            Height=194;
            Orientation=System.Windows.Controls.Orientation.Vertical;
            AutomationProperties.SetName(this,"触发行程  AP");
        }
        internal void Show(SwitchMotion motion,int mode)
        {
            if(Motion==null||Motion.RangeStart!=motion.RangeStart||Motion.Continuous!=motion.Continuous||Motion.Rapid!=motion.Rapid)
            {
                BeginAnimation(EdgeProperty,null);
                SetValue(EdgeProperty,motion.RangeStart);
            }
            Motion=motion;Mode=mode;
            AutomationProperties.SetItemStatus(this,motion.Key+"   AP "+Number(motion.Ap)+" mm   RT "+
                (motion.Rapid?(motion.Adaptive?"自适应":"抬起 "+Number(motion.Up)+" mm  再按 "+Number(motion.Down)+" mm")+
                (motion.Continuous?"  CRT 开，完全松开重置":"  CRT 关，抬过 AP 重置"):"关闭")+
                "   下死区 "+Number(motion.Dead)+" mm   "+motion.State+"  "+Number(motion.Depth)+" mm");
            InvalidateVisual();
        }
        internal void Track(int level)
        {
            if(Motion==null)return;
            int depth=Made68.DepthHundredths(level,Motion.Max);
            if(Motion.Depth==depth)return;
            Motion.Advance(depth);
            InvalidateVisual();
        }
        static string Number(int value){return (value*.01).ToString("0.00",CultureInfo.InvariantCulture);}
    }
}
