using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        void CheckModelViews()
        {
            var previousKnown=known;var previousAttached=attached;var previousFilter=galleryFilter;
            known=new KnownProducts();galleryFilter=null;
            var all=DeviceModel.All.Select(m=>new Attached{Kind=m.Kind,Model=m,Ready=true,Recognized=true,State="已连接"}).ToList();
            known.Observe(all);
            attached=all.Where(m=>m.Model==DeviceModel.Pro||m.Model==DeviceModel.Duck).ToList();
            active=null;DrawHub();LayoutAt(904,610);
            var elements=TooltipTests.Elements(hubHost).ToArray();
            AssertHub(elements.OfType<Image>().Select(x=>AutomationProperties.GetName(x)).Distinct().Count()==all.Count,"distinct catalog pictures");
            AssertHub(elements.OfType<Button>().Count(x=>x.Style==Application.Current.FindResource("ProductCard"))==2,"only actual devices clickable");
            var list=elements.OfType<ScrollViewer>().Single(s=>s.ScrollableHeight>0);
            list.ScrollToEnd();LayoutAt(904,610);
            AssertHub(list.VerticalOffset>0&&list.ScrollableWidth==0,"all of the history is reachable");
            galleryFilter=Peripheral.MelGeek;DrawHub();LayoutAt(904,610);
            var keyboardCards=TooltipTests.Elements(hubHost).OfType<Image>().ToArray();
            AssertHub(keyboardCards.Length==DeviceModel.Keyboards.Length,"history filter");
            var receiver=new Attached{Kind=Peripheral.Atk,State="等待鼠标唤醒"};
            var unknown=GalleryCell(receiver);
            AssertHub(!TooltipTests.Elements(unknown).OfType<Image>().Any()&&receiver.Name=="ATK 8K 接收器","unidentified receiver has no default mouse art");
            foreach(var model in DeviceModel.Keyboards)
            {
                active=Peripheral.MelGeek;tab=11;current=new Made68(new SimMade{Profile=model}).Read();edit=current.Copy();
                DrawHub();LayoutAt(904,610);
                AssertHub(TooltipTests.Elements(productHeader).OfType<TextBlock>().Any(t=>t.Text==model.Title),"keyboard name "+model.Id);
                AssertHub(TooltipTests.Elements(productScroll).OfType<Image>().Any(p=>AutomationProperties.GetName(p)==model.Title+" 产品图"),"keyboard image "+model.Id);
                AssertHub(!HubDirty,"keyboard read only "+model.Id);
            }
            foreach(var model in DeviceModel.Mice)
            foreach(bool direct in new[]{false,true})
            {
                active=Peripheral.Atk;chosenStage=-1;together=true;
                var mouse=new SimMouse{direct=direct,pid=model.Pid,mid=(byte)model.Mid,expected=model};
                current=new Duckbill(mouse).Read();edit=current.Copy();
                foreach(int page in model.DpiLight?new[]{0,2,3}:new[]{0,2})
                {
                    tab=page;DrawHub();LayoutAt(904,610);
                    var bar=TooltipTests.Elements(productHeader).ToArray();
                    var content=TooltipTests.Elements(productScroll).OfType<TextBlock>().Select(t=>t.Text).ToArray();
                    AssertHub(bar.OfType<TextBlock>().Any(t=>t.Text==model.Title),"mouse name "+model.Id);
                    AssertHub(bar.OfType<Button>().Any(b=>b.Content as string=="灯光")==model.DpiLight,"model lighting tab "+model.Id);
                    AssertHub(content.Contains("底部按键")== (page==2&&model.BottomButton),"correct number of buttons "+model.Id);
                    AssertHub(content.Contains("8K 无线接收器")==(!direct&&page==(model.DpiLight?3:0)),"receiver settings placement "+model.Id);
                    AssertHub(productScroll.ScrollableWidth==0&&productScroll.ViewportHeight>300&&mouse.writes==0&&!HubDirty,"model render read only "+model.Id);
                }
            }
            known=previousKnown;attached=previousAttached;galleryFilter=previousFilter;
            current=edit=null;active=null;tab=0;DrawHub();
            Console.WriteLine("PASS model-specific pages, scrollable history, cable and receiver settings and unknown receiver art");
        }
    }
}
