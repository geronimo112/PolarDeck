using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        void MultiSwitchChecks()
        {
            var original=edit.Copy();
            foreach(int key in Movement)
            {
                edit["rt"+key]=1;edit["cont"+key]=0;edit["adaptive"+key]=0;
                edit["ap"+key]=100;edit["down"+key]=10;edit["up"+key]=10;
            }
            ResetKeySelection();tab=1;DrawHub();LayoutAt(1076,804);
            AssertHub(switchView!=null&&selectedKeys.Count==4&&switchView.Motion.Index==17,"multi-select has one live diagram");
            var sensor=new MagneticFeed(false);
            sensor.Select(Movement,edit);
            Action<byte[]> draw=bytes=>{
                AssertHub(sensor.Receive(Made68.Report(8,9,bytes)),"valid movement frame");
                PaintSelectedMotion(sensor);
            };
            var before=edit.Copy();
            draw(new byte[]{17,45,1,0,31,0,0,0,32,1,0,0,33,1,0,0,55,45,0,0});
            AssertHub(sampleKey==17&&switchView.Motion.Pressed&&switchView.Motion.Depth==edit["max17"]&&levels[55]==0,"follow W and ignore Shift");
            draw(new byte[]{31,16,0,0,17,45,0,0});
            AssertHub(sampleKey==31&&switchView.Motion.Index==31&&switchView.Motion.Pressed&&
                switchView.Motion.Depth==Made68.DepthHundredths(16,edit["max31"])&&switchSignature.Text.EndsWith("A")&&
                travelCaption.Text.Contains("mm"),"shallower A press replaces held W");
            draw(new byte[]{17,45,0,0,31,8,0,0});
            AssertHub(!switchView.Motion.Pressed&&!switchView.Motion.Armed&&switchView.Motion.ResetAboveAp&&
                switchView.Motion.Next==100&&travelCaption.Text.Contains("AP"),"ordinary RT resets after crossing AP");
            draw(new byte[]{17,45,0,0,31,0,0,0});
            AssertHub(sampleKey==17&&switchView.Motion.Depth>0,"releasing A returns diagram to held W");
            draw(new byte[]{32,36,0,0,32,0,0,0,17,45,0,0});
            AssertHub(sampleKey==32&&switchView.Motion.Pressed&&levels[32]==36,"very short S tap has a real peak frame");
            PaintSelectedMotion(sensor);
            AssertHub(sampleKey==17&&levels[32]==0,"tap never loops");
            draw(new byte[]{17,0,0,0,33,25,0,0});
            AssertHub(sampleKey==33&&switchView.Motion.Pressed,"D selected");
            draw(new byte[]{33,0,0,0});
            var resting=switchView.Motion;
            PaintSelectedMotion(sensor);
            AssertHub(!resting.Pressed&&resting.Depth==0&&Object.ReferenceEquals(resting,switchView.Motion)&&
                edit.Same(before),"resting frames are stable and never change settings");
            AssertHub(switchView.RangeEdge>0,"RT scale starts at AP");
            RapidToggle("cont",true);
            AssertHub((double)switchView.GetAnimationBaseValue(SwitchView.EdgeProperty)==0&&switchView.Motion.Depth==0&&
                Movement.All(i=>edit["cont"+i]==1),"CRT selection moves scale only");
            sensor.Select(Movement,edit);
            draw(new byte[]{31,32,0,0});draw(new byte[]{31,8,0,0});
            var crt=switchView.Motion;
            AssertHub(crt.Continuous&&crt.Armed&&!crt.Pressed&&!crt.ResetAboveAp&&crt.Next<crt.Ap&&travelCaption.Text.Contains("再按"),"CRT release keeps the next point above AP");
            draw(new byte[]{31,11,0,0});
            AssertHub(switchView.Motion.Pressed&&switchView.Motion.Depth<100,"CRT retriggers above AP");
            draw(new byte[]{31,0,0,0});
            AssertHub(!switchView.Motion.Armed&&switchView.Motion.Depth==0,"CRT resets at zero");
            PickKey(17,false);PickKey(31,true);
            sensor.Select(selectedKeys.ToArray(),edit);
            draw(new byte[]{17,25,0,0,31,0,0,0,33,45,0,0});
            AssertHub(sampleKey==17&&levels[33]==0,"Ctrl selection receives real movement");
            PickKey(17,true);sensor.Select(selectedKeys.ToArray(),edit);
            draw(new byte[]{17,45,0,0,31,13,0,0});
            AssertHub(sampleKey==31&&switchView.Motion.Index==31&&levels[17]==0,"removed key never drives the diagram");
            PickKeys(Enumerable.Range(0,Made68.Count));sensor.Select(selectedKeys.ToArray(),edit);
            AssertHub(selectedKeys.Count==68&&switchView!=null,"all-key selection keeps diagram visible");
            for(byte key=0;key<Made68.Count;key++)
            {
                draw(new byte[]{key,45,0,0});
                AssertHub(sampleKey==key&&switchView.Motion.Index==key&&switchView.Motion.Depth==edit["max"+key],"all selected positions follow actual key "+key);
                draw(new byte[]{key,0,0,0});
            }
            PickKeys(new int[0]);PaintSelectedMotion(sensor);
            AssertHub(switchView==null,"empty selection clears live diagram");
            sensor.Forget();edit=original;ResetKeySelection();tab=0;DrawHub();
        }
        void PlaybackCurveChecks()
        {
            foreach(int preset in BlackShark.Presets)
            {
                var wire=new SimShark();
                wire.state[19]=(byte)preset;
                int[] bank=Enumerable.Range(0,10).Select(i=>i-5).ToArray();
                wire.bands=bank.Select(v=>unchecked((byte)v)).ToArray();
                var data=new BlackShark(wire).Read();
                var drawn=ActiveBands(data);
                int[] expected=preset==7?new[]{-3,-3,-4,0,5,5,4,1,0,-1}:preset==8?new[]{2,2,1,1,2,3,3,3,1,0}:
                    preset==9?new[]{4,4,3,0,-3,-1,3,5,2,1}:bank;
                AssertHub(drawn.SequenceEqual(expected)&&wire.writes==0,"playback curve "+preset);
                drawn[0]=12;
                AssertHub(ActiveBands(data.Copy()).SequenceEqual(expected),"isolated gain array "+preset);
                current=data;edit=data.Copy();tab=1;DrawHub();LayoutAt(904,610);
                var plot=TooltipTests.Elements(productScroll).OfType<EqPlot>().Single();
                AssertHub(plot.Gains.SequenceEqual(expected)&&plot.ActualWidth>0,"displayed gains "+preset);
                if(BlackShark.Fixed(preset))
                {
                    edit["preset"]=BlackShark.Custom;DrawHub();LayoutAt(904,610);
                    AssertHub(ActiveBands(edit)==null&&!TooltipTests.Elements(productScroll).OfType<EqPlot>().Any(),"no sentinel data while loading custom");
                    edit["preset"]=250;DrawHub();LayoutAt(904,610);
                    plot=TooltipTests.Elements(productScroll).OfType<EqPlot>().Single();
                    AssertHub(ActiveBands(edit)==null&&plot.Gains.SequenceEqual(BlackShark.ReferenceCurve(250))&&
                        TooltipTests.Elements(productScroll).OfType<Rail>().All(r=>!r.IsEnabled),"readonly pending esports preview");
                }
                else if(preset!=BlackShark.Custom)
                {
                    edit["preset"]=preset==250?251:250;
                    AssertHub(ActiveBands(edit)==null,"no stale esports curve reused");
                    wire.bands=new byte[10];
                    AssertHub(ActiveBands(new BlackShark(wire).Read()).All(n=>n==0),"legitimate flat bank stays flat");
                }
                AssertHub(wire.writes==0,"navigating playback EQ sends no settings");
            }
        }
    }
}
