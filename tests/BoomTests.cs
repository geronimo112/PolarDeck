using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NT1Desk
{
    internal sealed class FakeBoom : IBoomControl
    {
        internal BoomSettings state=new BoomSettings{Endpoint=Guid.NewGuid(),Container=Guid.NewGuid(),
            Values=new[]{-60,100,55,40,200},On=new[]{true,false,false,false,false,false},Gains=BoomSettings.Curve(1)};
        internal int writes,backups,fail,reads;
        internal bool simultaneous;
        public BoomSettings Read(){reads++;return state.Copy();}
        void Wrote()
        {
            if(++writes==fail)
            {
                if(simultaneous)state.Values[4]=250;
                throw new IOException("injected missing acknowledgement");
            }
        }
        public void Switch(int index,bool on){state.On[index]=on;Wrote();}
        public void Level(int index,int value){state.Values[index]=value;Wrote();}
        public void Curve(int[] gains){state.Gains=(int[])gains.Clone();Wrote();}
        internal BoomSettings Call(BoomSettings before,BoomSettings next)
        {
            if(before==null)return Read();
            return BoomTransaction.Apply(this,before,next,s=>{
                if(!s.Same(state))throw new Exception("wrong capture backup");
                backups++;
            });
        }
    }

    internal sealed partial class Desk
    {
        void CheckCaptureTransactions()
        {
            var fake=new FakeBoom();
            var a=fake.Read();var b=a.Copy();
            AssertHub(b.Preset==1&&!b.On[5]&&a.Same(b),"read inactive microphone EQ");
            AssertHub(fake.Call(a,b).Same(a)&&fake.writes==0&&fake.backups==0,"read is never a write");
            for(int i=0;i<4;i++)
            {
                b.Gains=BoomSettings.Curve(i);
                AssertHub(b.Preset==i&&b.Gains.Length==10,"recognize mic EQ "+i);
                b.Gains[1]=12;
                AssertHub(b.Preset==-1&&BoomSettings.Curve(i)[1]!=12,"independent custom EQ");
            }
            using(var stream=new MemoryStream())
            {
                var writer=new BinaryWriter(stream);
                b.Send(writer);writer.Flush();stream.Position=0;
                AssertHub(BoomSettings.Receive(new BinaryReader(stream)).Same(b)&&stream.Position==stream.Length,"bounded microphone pipe");
            }
            for(int i=0;i<5;i++)
            {
                b=a.Copy();
                int n=i;
                foreach(int invalid in new[]{BoomSettings.Minimum[i]-1,BoomSettings.Maximum[i]+1})
                {
                    b.Values[n]=invalid;
                    bool rejected=false;
                    try{fake.Call(a,b);}catch(InvalidDataException){rejected=true;}
                    AssertHub(rejected&&fake.writes==0&&fake.backups==0,"reject invalid input effect "+n);
                }
            }
            for(int i=0;i<5;i++)
            {
                b=a.Copy();
                if(i==0)b.Container=Guid.NewGuid();
                if(i==1)b.Endpoint=Guid.NewGuid();
                if(i==2)b.Gains[6]=13;
                if(i==3)b.Gains=new int[9];
                if(i==4)b.Bypassed=true;
                bool rejected=false;
                try{fake.Call(a,b);}catch(Exception e){rejected=e is InvalidDataException||e is IOException;}
                AssertHub(rejected&&fake.writes==0,"capture identity and range "+i);
            }
            var wanted=a.Copy();wanted.Gains=BoomSettings.Curve(2);wanted.On[5]=true;wanted.Values[0]=-59;
            wanted.On[0]=false;wanted.Values[4]=205;
            fake.state.Values[4]=201;
            bool stale=false;
            try{fake.Call(a,wanted);}catch(IOException){stale=true;}
            AssertHub(stale&&fake.writes==0&&fake.backups==0,"capture stale edit rejected");
            fake.state=a.Copy();
            AssertHub(fake.Call(a,wanted).Same(wanted)&&fake.writes==5&&fake.backups==1,"only changed capture fields written");
            for(int step=1;step<=5;step++)
            {
                var broken=new FakeBoom{state=a.Copy(),fail=step};
                bool failed=false;
                try{broken.Call(a,wanted);}catch(IOException){failed=true;}
                AssertHub(failed&&broken.state.Same(a)&&broken.backups==1,"capture restore after step "+step);
            }
            var concurrent=new FakeBoom{state=a.Copy(),fail=2,simultaneous=true};
            try{concurrent.Call(a,wanted);}catch(IOException){}
            AssertHub(concurrent.state.Values[4]==250&&concurrent.state.Values[0]==a.Values[0]&&concurrent.state.On[0],
                "rollback never overwrites concurrent app settings");
            AssertHub(!BoomNative.Verified(new MemoryStream(new byte[32])),"reject unexpected local capture module");
        }

        void CheckCapturePage(SimShark wire)
        {
            CheckCaptureTransactions();
            var mock=new FakeBoom();
            var original=mock.Read();int playbackWrites=wire.writes;
            boomCall=mock.Call;
            SelectProductPage(Peripheral.Razer,2);
            PumpUntil(()=>!readingBoom);CheckHubLayout();
            AssertHub(boom!=null&&boomEdit.Same(original)&&!HubDirty&&mock.writes==0,"capture starts read-only");
            var fields=TooltipTests.Elements(productScroll).OfType<Rail>().ToArray();
            AssertHub(fields.Length==16&&fields.Count(x=>AutomationProperties.GetName(x).StartsWith("耳麦均衡器 "))==10,
                "six microphone adjustments and ten bands");
            var graph=TooltipTests.Elements(productScroll).OfType<EqPlot>().Single();
            AssertHub(graph.Gains.SequenceEqual(BoomSettings.Curve(1)),"inactive EQ shows stored gain curve");
            var clarity=fields.Single(r=>AutomationProperties.GetName(r)=="人声清晰度");
            clarity.Nudge(1);clarity.Nudge(1);FinishAdjustment();clarity.Nudge(1);
            PumpUntil(()=>!SavingChanges);
            AssertHub(boom.Values[2]==58&&mock.backups==2&&mock.writes==2&&!boom.On[2]&&wire.writes==playbackWrites,
                "background adjustments converge without enabling effect or calling HID");
            UndoProduct();PumpUntil(()=>!SavingChanges);
            AssertHub(boom.Values[2]==57&&boomEdit.Same(boom),"one step capture undo");
            var broadcast=TooltipTests.Elements(boomPanel).OfType<Button>().First(b=>b.Content as string=="广播");
            broadcast.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AssertHub(BoomDirty&&boomEdit.Preset==2&&!boomEdit.On[5],"select mic preset without changing toggle");
            var curve=TooltipTests.Elements(boomPanel).OfType<Rail>().First(r=>AutomationProperties.GetName(r)=="耳麦均衡器 125 Hz");
            curve.Nudge(1);FinishAdjustment();
            PumpUntil(()=>!SavingChanges);
            AssertHub(boom.Preset==-1&&boom.Gains[0]==5&&mock.state.Same(boom)&&wire.writes==playbackWrites,
                "custom microphone EQ has independent gain values");
            var toggle=TooltipTests.Elements(boomPanel).OfType<ToggleButton>().Single(r=>AutomationProperties.GetName(r)=="耳麦均衡器");
            toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var side=TooltipTests.Elements(boomPanel).OfType<Rail>().Single(r=>AutomationProperties.GetName(r)=="监听强度");
            side.Nudge(1);FinishAdjustment();
            PumpUntil(()=>!SavingChanges);
            AssertHub(boom.On[5]&&current["level"]==5&&current["side"]==0&&wire.writes==playbackWrites+1&&boom.Same(mock.state),
                "interleaved local and sidetone edits reach only their owners");
            CheckCaptureLibrary(mock,wire);
            mock.state.Values[0]=-57;
            EditBoom(s=>s.Values[1]=96);FinishAdjustment();
            PumpUntil(()=>!SavingChanges);
            AssertHub(boom.Values[0]==-57&&boom.Values[1]==100&&hubColor=="Orange","external capture changes cause a fresh read");
            EditBoom(s=>s.Values[1]=94);SelectProductPage(Peripheral.Razer,1);
            PumpUntil(()=>tab==1&&!SavingChanges);
            AssertHub(mock.state.Values[1]==94&&boom==null&&boomEdit==null,"switch tabs only after last capture edit");
            mock.state.Bypassed=true;
            SelectProductPage(Peripheral.Razer,2);PumpUntil(()=>!readingBoom);
            EditBoom(s=>s.Values[0]=-68);
            AssertHub(!HubDirty&&boomEdit.Values[0]==-57,"system enhancement bypass respected");
            SelectProductPage(Peripheral.Razer,1);
            boomCall=delegate{throw new IOException("missing component");};
            SelectProductPage(Peripheral.Razer,2);PumpUntil(()=>!readingBoom);LayoutAt(904,610);
            AssertHub(boom==null&&boomError!=null&&TooltipTests.Elements(productScroll).OfType<Rail>().Count()==1,
                "missing capture component leaves hardware monitoring available");
            SelectProductPage(Peripheral.Razer,1);
            Console.WriteLine("PASS isolated mic input, EQ, fresh reads, async edits, mixed HID updates, undo, stale writes, rollback and component absence");
        }
    }
}
