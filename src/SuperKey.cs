using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace NT1Desk
{
    internal sealed class Stroke
    {
        internal int Key,State,Delay;
        internal Stroke(int key,int state=0,int delay=0){Key=key;State=state;Delay=delay;}
    }
    // Only logical fields are stored in presets. The output opcode, packet
    // length, configuration and addresses come from the live device session.
    internal sealed class SuperKey
    {
        internal readonly int Family,Slot;
        internal string Name="";
        internal int Style,First,Second,Third,Min,Max,Repeat,Trigger,Interval;
        internal readonly List<Stroke> Steps=new List<Stroke>();
        internal static readonly string[] Styles={"组合替换","动作","锁键","","双效点击 MT","切换开关 TGL","多段触发 MPT"};
        internal static readonly string[] TriggerNames={"按下触发","延迟触发","松开触发","按住重复","再次按下停止"};
        internal string Id{get{return IdFor(Family,Slot);}}
        internal string Caption{get{return Family==0?"动态键程 DKS":Family==2?"宏 Macro":Style>=0&&Style<Styles.Length?Styles[Style]:"专用按键";}}
        internal int Capacity{get{return Family==0?8:Family==2?80:Style==5?1:Style==6?3:Style==4?2:6;}}
        internal SuperKey(int family,int slot)
        {
            Check(family>=0&&family<3&&slot>=0&&slot<(family==1?16:8),"超级键编号超出范围。");
            Family=family;Slot=slot;
        }
        internal static string IdFor(int family,int slot){return "DAM"[family]+slot.ToString(CultureInfo.InvariantCulture);}
        static void Check(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
        internal static SuperKey Empty(string id)
        {
            int n;
            if(id.Length<2||id.Length>3||!int.TryParse(id.Substring(1),NumberStyles.None,CultureInfo.InvariantCulture,out n))
                throw new InvalidDataException("超级键槽位格式错误。");
            var value=new SuperKey("DAM".IndexOf(id[0]),n);
            Check(value.Id==id,"超级键编号不匹配。");return value;
        }
        internal string Text()
        {
            var fields=new List<int>{Style,First,Second,Third,Min,Max,Repeat,Trigger,Interval};
            foreach(var step in Steps){fields.Add(step.Key);fields.Add(step.State);fields.Add(step.Delay);}
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(Name))+";"+
                String.Join(",",fields.Select(n=>n.ToString(CultureInfo.InvariantCulture)));
        }
        internal static SuperKey Parse(string id,string data)
        {
            var value=Empty(id);
            try
            {
                var parts=data.Split(';');
                Check(parts.Length==2&&parts[0].Length<=32,"超级键名称格式有误。");
                value.Name=new UTF8Encoding(false,true).GetString(Convert.FromBase64String(parts[0]));
                var a=parts[1].Split(',').Select(t=>int.Parse(t,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture)).ToArray();
                Check(a.Length>=9&&a.Length%3==0&&a.Length<=249,"超级键动作数据有误。");
                value.Style=a[0];value.First=a[1];value.Second=a[2];value.Third=a[3];
                value.Min=a[4];value.Max=a[5];value.Repeat=a[6];value.Trigger=a[7];value.Interval=a[8];
                for(int i=9;i<a.Length;i+=3)value.Steps.Add(new Stroke(a[i],a[i+1],a[i+2]));
                return value;
            }
            catch(Exception e){throw new InvalidDataException("超级键内容不完整。",e);}
        }
        internal void CheckForWrite()
        {
            Check(Encoding.UTF8.GetByteCount(Name)<=16&&!Name.Any(char.IsControl),"名称最长 16 个 UTF-8 字节，中文最多 5 个字。");
            Check(Steps.Count>0&&Steps.Count<=Capacity,"请检查动作数量。");
            Check(Steps.All(t=>Made68.ActionUsage(t.Key)),"请先补全输出键，保留设备专用键值。");
            if(Family==0)
            {
                Check(First>=10&&First<=400&&Second>=0&&Second<=400&&First%10==0&&Second%10==0,"两处触发位置应按 0.1 mm 设置。");
                Check(Style==0||Style==1,"请选择静态或动态延迟。");
                Check(Min>=0&&Min<=65535&&Max>=0&&Max<=65535&&(Style==0||Max>=Min),"请检查 DKS 延迟。");
                foreach(var step in Steps)
                {
                    Check((step.Key&65535)<256&&step.State>0&&step.State<=255,"请选择每个按键的触发阶段。");
                    bool down=false;
                    for(int point=0;point<4;point++)
                    {
                        int state=(step.State>>(point*2))&3;
                        if(state==0)continue;
                        if(state==3){Check(!down,"请先结束该动作的长按。");continue;}
                        Check((state==1)!=down,"按住与松开需要成对设置。");down=state==1;
                    }
                    Check(!down,"每个按住动作都需要有对应的松开动作。");
                }
            }
            else if(Family==1)
            {
                Check(new[]{0,2,4,5,6}.Contains(Style),"设备专用高级键不能直接修改。");
                if(Style==4||Style==5)Check(First>=100&&First<=1000&&Steps.Count==Capacity,"按住时间应为 100 到 1000 ms，请补全键值。");
                if(Style==6)Check(Steps.Count==3&&First>=10&&First<Second&&Second<Third&&Third<=330&&
                    First%10==0&&Second%10==0&&Third%10==0,"请依次设定三段触发行程。");
            }
            else
            {
                Check(Style>=0&&Style<=1&&Trigger>=0&&Trigger<5&&Repeat>=1&&Repeat<=65535&&Interval>=0&&Interval<=65535,
                    "请检查宏的触发与重复设置。");
                Check(Min>=0&&Min<=65535&&Max>=Min&&Max<=65535,"请检查宏的随机延迟范围。");
                var held=new HashSet<int>();
                foreach(var step in Steps)
                {
                    Check(step.Delay>=0&&step.Delay<=65535&&(step.State==1||step.State==2),"宏动作或延迟不在支持范围。");
                    Check(step.State==1?held.Add(step.Key):held.Remove(step.Key),"请检查宏中的重复按下或多余的松开动作。");
                }
                Check(held.Count==0,"保存前请补齐宏中的松开动作。");
            }
        }
    }
}
