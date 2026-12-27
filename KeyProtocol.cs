using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;

namespace AuroraLite {
    // All positions are identified by the connected keyboard's matrix, never by UI order.
    internal static class KeyProtocol {
        public static readonly string[] Names={"未绑定","动态键程 DKS","多段触发 MPT","双效点击 MT","按键锁定 TGL","松开触发 END","方向优先 SOCD","深度急停 RS","快速触发 RT"};
        static readonly int[] Lengths={5,21,17,11,9,11,14,13};
        public static readonly int[] Bits={1,2,4,24,32,64,128};
        public static int Slot(byte[] p){return p[2]*AuroraDevice.Cols+p[3];}
        static void Require(bool b,string error){if(!b)throw new InvalidDataException(error);}
        public static byte[] Header(int slot,int type,int mode){
            Require(slot>=0&&slot<AuroraDevice.Slots&&mode>=0&&mode<=8&&(mode==8)==(type==4),"键位或模式无效。");
            var b=new byte[type==4?27:Lengths[mode]];
            b[0]=(byte)type;b[1]=2;b[2]=(byte)(slot/AuroraDevice.Cols);b[3]=(byte)(slot%AuroraDevice.Cols);b[4]=(byte)(mode==8?0:mode);
            return b;
        }
        // Canonical write-form snapshot of a read reply. Never copy trailing report bytes.
        public static byte[] Snapshot(int slot,int type,byte[] reply){
            Require(reply!=null&&reply.Length>=5&&reply[0]==type&&reply[1]==1&&reply[3]<AuroraDevice.Cols&&Slot(reply)==slot,"设备返回了其他按键的数据。");
            int mode=reply[4];
            Require(type==4?mode<=1:mode<Lengths.Length,"设备返回未知按键模式，已停止。");
            var p=Header(slot,type,type==4?8:mode);
            Require(reply.Length>=p.Length,"设备应答不完整。");
            Array.Copy(reply,4,p,4,p.Length-4);
            if(type==4)p[20]=0;
            return p;
        }
        static void Put(byte[] p,int i,int x){AuroraDevice.SetU16(p,i,x);}
        static int Get(byte[] p,int i){return AuroraDevice.U16(p,i);}
        static void Key(int x){Require(x>=4&&x<=231,"请选择有效输出键。");}
        public static byte[][] Pair(int a,int b,int ca,int cb,int mode,int rule,int delay){
            Require(a!=b&&ca!=cb,"两个按键不能相同。");Key(ca);Key(cb);
            Require((mode==6||mode==7)&&rule>=0&&rule<=3&&delay>=0&&delay<=50,"急停模式无效或延迟超出 0–50 ms。");
            var x=Header(a,6,mode);var y=Header(b,6,mode);
            x[5]=y[2];x[6]=y[3];y[5]=x[2];y[6]=x[3];
            Put(x,7,ca);Put(x,9,cb);Put(y,7,cb);Put(y,9,ca);
            Put(x,11,delay);Put(y,11,delay);
            if(mode==6){x[13]=(byte)rule;y[13]=(byte)(rule==1?2:rule==2?1:rule);}
            return new[]{x,y};
        }
        public static byte[] Single(int slot,int mode,int[] keys,int[] strokes,int[] masks,int delay){
            Require(mode>=1&&mode<=5,"单键模式无效。");
            var p=Header(slot,6,mode);
            int count=new[]{0,4,3,2,1,2}[mode];
            Require(keys.Length==count&&keys.Any(k=>k!=0),"请选择输出键。");
            for(int i=0;i<count;i++){
                if(mode==1){
                    int mask=masks[i];
                    Require(mask>=0&&mask<=255&&((mask&24)==0||(mask&24)==24)&&(mask==0)==(keys[i]==0),"动态键程的输出键与触发阶段需成对选择。");
                    p[13+i]=(byte)mask;
                }
                if(mode!=1||keys[i]!=0)Key(keys[i]);
                Put(p,5+2*i,keys[i]);
            }
            if(mode<=2){
                Require(strokes.Length==(mode==1?2:3),"行程数不匹配。");
                for(int i=0;i<strokes.Length;i++){
                    Require(strokes[i]>(i==0?0:strokes[i-1])&&strokes[i]<=3400,"行程应从浅到深递增，最高 3.400 mm。");
                    Put(p,(mode==1?17:11)+2*i,strokes[i]);
                }
            }else{
                Require(delay>=0&&delay<=(mode==5?50:1000),"时间超出范围。");
                Put(p,5+2*count,delay);
            }
            return p;
        }
        public static byte[] Travel(byte[] source,bool rt,int normal,int first,int down,int up,int start,int end){
            var p=(byte[])source.Clone();
            Require(p.Length==27&&p[0]==4&&p[4]<=1,"请重新读取按键。");
            int max=Get(p,23); if(max==0||max>3400)max=3400;
            Require(start>=0&&end>=0&&start<=1000&&end<=1000&&start+end<max,"起始和触底死区各为 0–1 mm，不能占满行程。");
            int threshold=rt?first:normal;
            Require(threshold>=1&&threshold<=max-end&&threshold>=start,"触发点应位于有效键程内。");
            p[4]=(byte)(rt?1:0);p[20]=0;
            if(rt){
                Require(down>=1&&up>=1&&Math.Max(down,up)<=max-start-end,"RT 行程超出可用范围。");
                Put(p,9,first);Put(p,11,down);Put(p,13,up);
            }else Put(p,5,normal);
            Put(p,15,start);Put(p,17,end);return p;
        }
        public static void CheckBinding(byte[][] old,int mode){
            if(mode==8)return;
            if(old.All(x=>x[4]==0))return;
            if(old.Length==1){
                Require(old[0][4]==mode,"该键已有其他高级绑定，请先在对应模式中处理。");return;
            }
            var a=old[0];var b=old[1];
            Require(a[4]>=6&&a[4]==b[4]&&a[5]==b[2]&&a[6]==b[3]&&b[5]==a[2]&&b[6]==a[3]
                &&Get(a,7)==Get(b,9)&&Get(a,9)==Get(b,7)&&Get(a,11)==Get(b,11)
                &&(a[4]==7||(a[13]<=3&&b[13]==(a[13]==1?2:a[13]==2?1:a[13]))),
                "已有其他绑定或两端不一致，请先读取原配对。未改动。");
        }
        public static bool Equal(byte[][] a,byte[][] b){
            return a.Length==b.Length&&a.Zip(b,(x,y)=>x.SequenceEqual(y)).All(s=>s);
        }
        public static async Task Commit(byte[][] before,byte[][] after,Func<Task<byte[][]>> read,Func<byte[],Task> write){
            Require(before.Length==after.Length&&before.Length>=1&&before.Length<=2&&before.Zip(after,(x,y)=>x.Take(4).SequenceEqual(y.Take(4))).All(s=>s),"目标键位已变化。");
            Require(Equal(before,await read()),"设备参数已变化，请重新读取后再应用。");
            Exception failure=null;
            try{
                foreach(var p in after)await write(p);
                Require(Equal(after,await read()),"设备回读不一致。");
            }catch(Exception e){failure=e;}
            if(failure!=null){
                bool restored=false;
                try{
                    var current=await read();
                    if(!Equal(current,before)){
                        foreach(var x in before)await write(x);
                        current=await read();
                    }
                    restored=Equal(current,before);
                }catch{}
                throw new IOException(failure.Message+(restored?" 已验证原设置未变或已恢复。":" 无法确认恢复，请重连并检查涉及的所有按键。"),failure);
            }
        }
    }
    internal sealed partial class AuroraDevice {
        internal async Task<byte[]> ReadSetting(int slot,int type){
            var header=KeyProtocol.Header(slot,type,type==4?8:0).Take(4).ToArray();header[1]=1;
            return KeyProtocol.Snapshot(slot,type,await Query(header,5));
        }
        internal async Task WriteSetting(byte[] p){
            if(p==null||p.Length<5||(p[0]!=4&&p[0]!=6)||p[1]!=2||p[3]>=Cols||KeyProtocol.Slot(p)>=Slots
                ||(p[0]==4&&(p.Length!=27||p[4]>1||p[20]!=0))||(p[0]==6&&p.Length!=KeyProtocol.Header(KeyProtocol.Slot(p),6,p[4]).Length))
                throw new InvalidDataException("按键报文无效。");
            await Query(p,5,4);
        }
    }
}

