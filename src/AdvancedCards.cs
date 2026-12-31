using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static readonly string[] AdvancedIcons={"chord","lockKey","timeKey","toggleKey","depthKey"};
        static void ConfigureStyle(SuperKey item,int style)
        {
            item.Style=style;
            item.First=style==6?60:style>=4?200:0;
            item.Second=style==6?150:0;item.Third=style==6?250:0;
            if(item.Steps.Count>item.Capacity)item.Steps.RemoveRange(item.Capacity,item.Steps.Count-item.Capacity);
        }
        static FrameworkElement AdvancedCards(Action<int> create,bool available)
        {
            string[] hints={"同时输出多个键","锁定指定按键","轻点和长按","点按保持或释放","三段按压深度"};
            string[] fills=U.Dark?new[]{"#352E56","#482B3F","#253F57","#20443C","#4C392A"}:
                new[]{"#ECE6FE","#FFE4F0","#DEEEFF","#D5F5EA","#FFEDD9"};
            string[] inks=U.Dark?new[]{"#B8A6FF","#FF94C5","#86BBFF","#72E5BE","#FBC08A"}:
                new[]{"#7141D3","#BC2873","#0B69CB","#008164","#A6570F"};
            var tiles=new FrameworkElement[AdvancedTypes.Length];
            for(int i=0;i<tiles.Length;i++)
            {
                int style=AdvancedTypes[i];
                var icon=U.Tile(AdvancedIcons[i],inks[i],fills[i],37);
                var caption=U.Text(SuperKey.Styles[style],14,"Ink",true);
                var hint=U.Text(hints[i],12,"Muted");
                var top=U.Row(icon,U.Icon("plus","Dim",14));
                var content=U.V(top,U.Above(caption,17),U.Above(hint,5));
                var button=U.Btn(content,delegate{create(style);},"Inset");
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                button.Padding=new Thickness(15,14,15,15);
                button.IsEnabled=available;button.ToolTip="新建"+SuperKey.Styles[style];
                AutomationProperties.SetName(button,(string)button.ToolTip);
                tiles[i]=button;
            }
            return U.Cols(10,tiles);
        }
        void AddProgram(SuperKey slot,int style,bool record=false)
        {
            if(slot==null||!CanSelectBoard)return;
            var key=new SuperKey(slot.Family,slot.Slot);
            string number=(key.Slot+1).ToString();
            if(key.Family==0){key.Name="DKS "+number;key.First=50;key.Second=Made68.DynamicDks(edit)?300:40;key.Max=5;}
            else if(key.Family==2){key.Name="宏 "+number;key.Min=30;key.Max=40;key.Repeat=key.Interval=1;}
            else
            {
                ConfigureStyle(key,style);
                string[] names={"组合","锁键","MT","TGL","MPT"};
                key.Name=names[Array.IndexOf(AdvancedTypes,style)]+" "+number;
            }
            ProgramEditor(key,false,record);
        }
    }
}
