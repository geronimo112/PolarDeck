using System;
using System.Globalization;

namespace NT1Desk
{
    internal static class CoolerTheme
    {
        internal static readonly string[] Clocks={"山岚","星轨","翻页","留白","日历","光环"};
        internal static readonly string[] Meters={"概览","双表盘","矩阵","趋势","频谱","聚焦"};
        internal static readonly string[] Fonts={"现代","机械","等宽","衬线","纤细","厚黑"};
        internal static readonly string[] Families={"Segoe UI Semibold","Bahnschrift","Consolas","Georgia","Segoe UI Light","Arial Black"};
        internal static readonly string[] Colors={"冰川蓝","珊瑚橙","月光白","薄荷绿","紫藤","玫瑰粉","琥珀金","青瓷"};
        internal static readonly int[] Accent={0x60eaff,0xffba78,0xecf0ff,0x74f6b0,0xc2abff,0xff92bf,0xffdf75,0x78f1e3};
        internal static readonly int[] Horizon={0x195ef8,0xe33e69,0x69728d,0x0ba18a,0x6950ee,0xd33e9e,0xf07b2b,0x147499};
        internal static readonly int[] Ground={0x07122c,0x260e21,0x15171f,0x052823,0x191036,0x2b1024,0x2d190b,0x04202c};
        internal const int Custom=8;
        internal static int ColorOf(CoolerScene scene){return scene.Palette==Custom?scene.CustomColor:Accent[scene.Palette];}
        internal static string[] Styles(CoolerMode mode){return mode==CoolerMode.Clock?Clocks:Meters;}
        internal static string Clock(DateTime time,bool twelve,bool seconds)
        {
            return time.ToString((twelve?"hh":"HH")+(seconds?":mm:ss":":mm"),CultureInfo.InvariantCulture);
        }
    }
}
