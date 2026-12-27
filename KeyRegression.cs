using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AuroraLite {
    internal static class KeyRegression {
        static void Check(bool b,string reason){if(!b)throw new Exception("Key test: "+reason);}
        static void Rejected(Action act){try{act();}catch(InvalidDataException){return;}throw new Exception("Expected key validation failure");}
        static void Packet(byte[] p,string expected){
            Check(BitConverter.ToString(p)==expected,"packet "+BitConverter.ToString(p));
            var copy=new byte[64];p.CopyTo(copy,0);copy[1]=1;
            Check(p.SequenceEqual(KeyProtocol.Snapshot(KeyProtocol.Slot(p),p[0],copy)),"readback");
        }
        // Simulate the same 67 switches at different origins on a sparse 6 × 21 matrix.
        internal static void Layout(int offset){
            var keys=KeyboardModel.Build();
            var codes=new ushort[AuroraDevice.Slots];
            var styles=new ushort[codes.Length];
            int[] slots=new int[keys.Count];
            for(int i=0;i<keys.Count;i++){
                var k=keys[i];
                int slot=slots[i]=(23*i+7)%codes.Length;
                codes[slot]=k.Code==0?(ushort)0x5100:k.Code;
                styles[slot]=(ushort)((((int)(k.Y*4)+offset)<<11)|((int)(k.X*4)<<4)|1);
            }
            Check(KeyboardModel.Map(keys,codes,styles)==67,"mapped count");
            for(int i=0;i<keys.Count;i++)Check(keys[i].Slot==slots[i],"physical "+keys[i].Label);
            // An intentional remap should not change the physical test or steal another key.
            codes[slots[0]]=43;codes[slots[15]]=41;
            KeyboardModel.Map(keys,codes,styles);
            Check(keys[0].Slot==slots[0]&&keys[15].Slot==slots[15],"remapped Esc/Tab");
            Array.Clear(styles,0,styles.Length);codes[slots[0]]=41;
            KeyboardModel.Map(keys,codes,styles);
            Check(keys[0].Slot<0&&keys[15].Slot<0&&keys[1].Slot==slots[1],"ambiguous layout");
        }
        internal static void Test(){
            Layout(0);Layout(4);Layout(5);
            var a=KeyProtocol.Header(43,6,0);var b=KeyProtocol.Header(45,6,0);
            var blank=new[]{a,b};Packet(a,"06-02-02-01-00");
            for(int mode=0;mode<4;mode++){
                var pair=KeyProtocol.Pair(43,45,4,7,6,mode,50);
                Packet(pair[0],"06-02-02-01-06-02-03-04-00-07-00-32-00-0"+mode);
                Packet(pair[1],"06-02-02-03-06-02-01-07-00-04-00-32-00-0"+new[]{0,2,1,3}[mode]);
                KeyProtocol.CheckBinding(pair,6);
            }
            var rs=KeyProtocol.Pair(43,45,4,7,7,0,1);
            Packet(rs[0],"06-02-02-01-07-02-03-04-00-07-00-01-00");
            Packet(rs[1],"06-02-02-03-07-02-01-07-00-04-00-01-00");
            Rejected(()=>KeyProtocol.CheckBinding(new[]{rs[0],b},7));
            Rejected(()=>KeyProtocol.CheckBinding(new[]{rs[0]},1));
            Rejected(()=>KeyProtocol.Pair(43,43,4,7,6,1,10));
            Rejected(()=>KeyProtocol.Pair(43,45,4,7,7,0,51));
            Rejected(()=>KeyProtocol.Snapshot(43,6,new byte[]{6,1,2,1,7}));
            Rejected(()=>KeyProtocol.Snapshot(43,6,new byte[]{6,1,2,1,17}));
            Rejected(()=>KeyProtocol.Snapshot(43,6,new byte[]{6,1,2,3,0}));
            Packet(KeyProtocol.Single(43,1,new[]{4,7,0,0},new[]{500,3000},new[]{1,24,0,0},0),"06-02-02-01-01-04-00-07-00-00-00-00-00-01-18-00-00-F4-01-B8-0B");
            Packet(KeyProtocol.Single(43,2,new[]{4,5,6},new[]{500,1000,1500},null,0),"06-02-02-01-02-04-00-05-00-06-00-F4-01-E8-03-DC-05");
            Packet(KeyProtocol.Single(43,3,new[]{4,5},null,null,400),"06-02-02-01-03-04-00-05-00-90-01");
            Packet(KeyProtocol.Single(43,4,new[]{4},null,null,200),"06-02-02-01-04-04-00-C8-00");
            Packet(KeyProtocol.Single(43,5,new[]{4,5},null,null,20),"06-02-02-01-05-04-00-05-00-14-00");
            Rejected(()=>KeyProtocol.Single(43,2,new[]{4,5,6},new[]{500,400,1500},null,0));
            Rejected(()=>KeyProtocol.Single(43,1,new[]{4,0,0,0},new[]{500,1000},new[]{8,0,0,0},0));
            var src=KeyProtocol.Header(43,4,8);src[19]=32;src[20]=1;src[7]=42;src[21]=17;src[25]=11;
            AuroraDevice.SetU16(src,23,3200);
            var rt=KeyProtocol.Travel(src,true,0,500,20,30,50,60);
            Packet(rt,"04-02-02-01-01-00-00-2A-00-F4-01-14-00-1E-00-32-00-3C-00-20-00-11-00-80-0C-0B-00");
            var std=KeyProtocol.Travel(rt,false,1500,0,0,0,25,25);
            Check(std[4]==0&&std[11]==20&&src[20]==1,"inactive travel preservation");
            Rejected(()=>KeyProtocol.Travel(src,true,0,3300,20,30,0,0));
            Rejected(()=>KeyProtocol.Travel(src,true,0,200,20,30,250,0));
            var state=blank.ToArray();int writes=0;
            Func<Task<byte[][]>> read=()=>Task.FromResult(state.ToArray());
            Func<byte[],Task> set=p=>{writes++;state[p[3]==1?0:1]=p;return Task.FromResult(0);};
            KeyProtocol.Commit(blank,rs,read,set).GetAwaiter().GetResult();
            Check(writes==2&&KeyProtocol.Equal(state,rs),"double write");
            bool rejected=false;
            try{KeyProtocol.Commit(blank,rs,read,set).GetAwaiter().GetResult();}catch(IOException){rejected=true;}
            catch(InvalidDataException){rejected=true;}
            Check(rejected&&writes==2,"changed after reading");
            KeyProtocol.Commit(rs,blank,read,set).GetAwaiter().GetResult();
            for(int i=0;i<2;i++){
                bool failed=false;int calls=0;
                Func<byte[],Task> fail=p=>{if(++calls==2){if(i==0)throw new IOException("failed");return Task.FromResult(0);}return set(p);};
                try{KeyProtocol.Commit(blank,rs,read,fail).GetAwaiter().GetResult();}catch(IOException e){failed=e.Message.Contains("已验证");}
                Check(failed&&calls==4&&KeyProtocol.Equal(state,blank),"second write failure or bad readback");
            }
        }
    }
}
