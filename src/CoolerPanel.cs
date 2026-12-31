using System;
using System.Globalization;
using System.Linq;

namespace NT1Desk
{
    // MS9132 is shared by coolers, case displays and unrelated hardware.
    // A profile always binds the exact SKU, dimensions and timing as one unit.
    // The radiator length and color are not in this record.
    internal sealed class CoolerPanel
    {
        internal readonly string Code,Prefix;
        internal readonly int Width,Height;
        internal readonly byte Vic;
        internal readonly bool Round;
        internal int Pixels{get{return Width*Height;}}
        internal int FrameSize{get{return 16+Pixels*2;}}
        internal string Size{get{return Width+" × "+Height;}}
        internal bool Tested{get{return this==Default;}}
        internal string Name{get{return "瓦尔基里 "+(Round?"圆屏":Width==Height?"方屏":"水冷屏")+" "+Code.Substring(4);}}
        internal static readonly CoolerPanel Default=new CoolerPanel("MCVKA03",320,240,148);
        internal static readonly CoolerPanel[] All={
            Default,
            new CoolerPanel("MCVKA01",480,480,143,true),
            new CoolerPanel("MCVKA05",480,480,143),
            new CoolerPanel("MCVKA12",480,480,143),
            new CoolerPanel("MCVKA02",240,320,147),
            new CoolerPanel("MCVKA08",240,320,147),
            new CoolerPanel("MCVKA09",240,320,147),
            new CoolerPanel("MCVKA07",480,272,159)
        };
        CoolerPanel(string code,int width,int height,byte vic,bool round=false)
        {
            Code=code;Width=width;Height=height;Vic=vic;Round=round;
            Prefix=code+width.ToString("D4",CultureInfo.InvariantCulture)+"*"+height.ToString("D4",CultureInfo.InvariantCulture)+"S";
        }
        internal static CoolerPanel Find(string code){return All.FirstOrDefault(p=>p.Code==code);}
        internal static CoolerPanel Match(string record)
        {
            if(record==null||record.Length!=26)return null;
            for(int i=17;i<26;i++)if(record[i]<'0'||record[i]>'9')return null;
            return All.FirstOrDefault(p=>record.StartsWith(p.Prefix,StringComparison.Ordinal));
        }
    }
}
