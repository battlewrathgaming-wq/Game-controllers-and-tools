using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Ipega {
    internal sealed class TriggerField {
        public int Current {get;private set;}
        public int Peak {get;private set;}
        public int Intermediate {get;private set;}
        public TriggerField(){Reset();}
        public void Reset(){Intermediate=Current=Peak=-1;}
        public void ClearPeak(){Peak=Current;Intermediate=Current>0 && Current<255?Current:-1;}
        public bool Feed(uint value){
            if(value>255 || Current==(int)value)return false;
            Current=(int)value;
            Peak=Math.Max(Peak,Current);
            if(Current>0 && Current<255)Intermediate=Current;
            return true;
        }
    }

    // Only register Generic Desktop / Game Pad, never keyboard or mouse.
    // No output reports, feature requests or device writes.
    internal sealed class Extras : IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct Registration {public ushort page,usage;public uint flags;public IntPtr target;}
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(ref Registration device,uint count,uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h,uint cmd,IntPtr data,ref uint size,uint header);
        [DllImport("user32.dll",EntryPoint="GetRawInputDeviceInfoW",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint Name(IntPtr device,uint cmd,StringBuilder data,ref uint size);
        [DllImport("user32.dll",EntryPoint="GetRawInputDeviceInfoW",ExactSpelling=true)]
        static extern uint Info(IntPtr device,uint cmd,IntPtr data,ref uint size);
        [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type,ushort page,ushort link,ushort usage,out uint value,IntPtr ppd,IntPtr report,uint size);
        readonly IntPtr buffer=Marshal.AllocHGlobal(4096);
        IntPtr source,ppd,ignored;
        public readonly TriggerField Accelerator=new TriggerField(),Brake=new TriggerField();
        public bool Registered;
        public void Listen(IntPtr h){
            Registration reg=new Registration{page=1,usage=5,flags=0x2100,target=h};
            Registered=RegisterRawInputDevices(ref reg,1,(uint)Marshal.SizeOf(typeof(Registration)));
        }
        public void Reset(){
            source=ignored=IntPtr.Zero;
            if(ppd!=IntPtr.Zero){Marshal.FreeHGlobal(ppd);ppd=IntPtr.Zero;}
            Accelerator.Reset();Brake.Reset();
        }
        public void Dispose(){Reset();Marshal.FreeHGlobal(buffer);}
        public static bool Match(string path){
            return path.IndexOf("vid&00021949_pid&0402",StringComparison.OrdinalIgnoreCase)>=0 &&
                   path.IndexOf("&col04",StringComparison.OrdinalIgnoreCase)>=0;
        }
        bool Open(IntPtr handle){
            if(handle==IntPtr.Zero || handle==ignored)return false;
            if(handle==source && ppd!=IntPtr.Zero)return true;
            uint len=1024;var path=new StringBuilder((int)len);
            if(Name(handle,0x20000007,path,ref len)==uint.MaxValue || !Match(path.ToString())){
                ignored=handle;return false;
            }
            Reset();uint n=0;
            if(Info(handle,0x20000005,IntPtr.Zero,ref n)==uint.MaxValue || n==0 || n>65536)return false;
            ppd=Marshal.AllocHGlobal((int)n);
            if(Info(handle,0x20000005,ppd,ref n)==uint.MaxValue){Reset();return false;}
            source=handle;return true;
        }
        public bool Receive(IntPtr raw){
            const int head=24; // build targets x64
            uint n=4096;
            uint len=GetRawInputData(raw,0x10000003,buffer,ref n,head);
            if(len>4096 || len<head+8 || Marshal.ReadInt32(buffer)!=2)return false;
            int size=Marshal.ReadInt32(buffer,head),count=Marshal.ReadInt32(buffer,head+4);
            if(size!=11 || count<=0 || count>(len-head-8)/size || !Open(Marshal.ReadIntPtr(buffer,8)))return false;
            bool changed=false;
            for(int i=0;i<count;i++){
                var report=IntPtr.Add(buffer,head+8+i*size);
                if(Marshal.ReadByte(report)!=7)continue;
                uint a,b;
                if(HidP_GetUsageValue(0,2,0,0xc4,out a,ppd,report,(uint)size)==0x110000)
                    changed |= Accelerator.Feed(a);
                if(HidP_GetUsageValue(0,2,0,0xc5,out b,ppd,report,(uint)size)==0x110000)
                    changed |= Brake.Feed(b);
            }
            return changed;
        }
    }
}
