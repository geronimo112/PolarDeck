using System;
using System.Runtime.InteropServices;

namespace NT1Desk
{
    internal sealed class CoolerStats
    {
        internal int Cpu=-1,Ram=-1,Gpu=-1,Degrees=-1;
    }

    // Run on the renderer thread, only for the hardware dashboard. No helper
    // process, polling service, ring-0 monitor or motherboard register access.
    internal sealed class CoolerSensors : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryStatus
        {
            public uint length,load;
            public ulong total,free,page,pageFree,virtualTotal,virtualFree,extended;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Utilization{public uint core,memory;}
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int nvmlInit_v2();
        [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
        [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int nvmlDeviceGetTemperature(IntPtr device,int sensor,out uint temperature);
        [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out Utilization usage);
        [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int nvmlShutdown();
        bool initialized;
        IntPtr gpu;
        long lastIdle,lastTotal;
        internal CoolerSensors()
        {
            long kernel,user;
            if(GetSystemTimes(out lastIdle,out kernel,out user))lastTotal=kernel+user;
            try
            {
                initialized=nvmlInit_v2()==0;
                if(initialized&&nvmlDeviceGetHandleByIndex_v2(0,out gpu)!=0)gpu=IntPtr.Zero;
            }
            catch(DllNotFoundException){}
            catch(BadImageFormatException){}
            catch(EntryPointNotFoundException){}
        }
        internal static int Percent(long idle,long total)
        {
            if(total<=0||idle<0||idle>total)return -1;
            return (int)Math.Round(100.0*(total-idle)/total);
        }
        internal CoolerStats Read()
        {
            var s=new CoolerStats();
            long idle,kernel,user;
            if(GetSystemTimes(out idle,out kernel,out user))
            {
                if(lastTotal>0)s.Cpu=Percent(idle-lastIdle,kernel+user-lastTotal);
                lastIdle=idle;lastTotal=kernel+user;
            }
            var memory=new MemoryStatus();memory.length=(uint)Marshal.SizeOf(memory);
            if(GlobalMemoryStatusEx(ref memory)&&memory.load<=100)s.Ram=(int)memory.load;
            if(gpu!=IntPtr.Zero)try
            {
                uint temp;Utilization usage;
                if(nvmlDeviceGetTemperature(gpu,0,out temp)==0&&temp<=125)s.Degrees=(int)temp;
                if(nvmlDeviceGetUtilizationRates(gpu,out usage)==0&&usage.core<=100)s.Gpu=(int)usage.core;
            }
            catch(EntryPointNotFoundException){gpu=IntPtr.Zero;}
            return s;
        }
        public void Dispose()
        {
            if(!initialized)return;
            initialized=false;gpu=IntPtr.Zero;
            try{nvmlShutdown();}catch(EntryPointNotFoundException){}
        }
    }
}
