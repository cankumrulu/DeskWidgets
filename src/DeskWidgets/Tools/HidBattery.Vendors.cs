using Microsoft.Win32.SafeHandles;
using Device=DeskWidgets.Tools.DeviceBattery.Device;

namespace DeskWidgets.Tools;

// Protocol references and supported transports are recorded in BATTERY.md.
// Do not probe unknown devices with arbitrary output reports.
internal static partial class HidBattery
{
    private static int Code(string path,string key)
    {
        int i=path.IndexOf(key,StringComparison.OrdinalIgnoreCase);
        return i>=0 && path.Length>=i+key.Length+4 && int.TryParse(path.AsSpan(i+key.Length,4),
            System.Globalization.NumberStyles.HexNumber,null,out int value)?value:-1;
    }

    internal static async Task<string> Diagnostics()
    {
        var paths=(await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(HidInterfaces)).Select(i=>i.Id).ToArray();
        return await Task.Run(()=>{
            var lines=new SortedSet<string>();
            foreach (var path in paths)
            {
                int vid=Code(path,"vid_"),pid=Code(path,"pid_");
                if (vid<0 || pid<0) continue;
                using var h=Open(path,0,0);
                if (h.IsInvalid || !HidD_GetPreparsedData(h,out var data)) continue;
                try
                {
                    var c=new ushort[32];
                    if (HidP_GetCaps(data,c)==Success)
                        lines.Add($"VID {vid:X4} PID {pid:X4}  Page {c[1]:X4} Usage {c[0]:X4}  IN {c[2]} OUT {c[3]} FEATURE {c[4]}");
                }
                finally { HidD_FreePreparsedData(data); }
            }
            return string.Join(Environment.NewLine,lines);
        });
    }

    internal static int? Nova(int pid,byte[] r)
    {
        if (r.Length<5 || r[0]!=0) return null;
        if (pid is 0x2232 or 0x2253) return r[2]!=2 && r[4] is >0 and <=100?r[4]:null;
        if (r[4]==0) return null;
        if (pid is 0x2202 or 0x2206 or 0x220A or 0x223A or 0x227A or 0x22A4)
            return r[3]<=4?r[3]*25:null;
        return r[3]<=100?r[3]:null;
    }

    internal static byte[] MouseCommand(byte command)
    {
        var data=new byte[17];
        data[0]=8;
        data[1]=command;
        data[16]=(byte)(0x55-8-command);
        return data;
    }

    internal static bool MouseReply(byte[] r,byte command) =>
        r.Length==17 && r[0]==8 && r[1]==command && (r.Sum(b=>(int)b)&255)==0x55;

    internal static Device? Controller(string name,bool ps5,byte[] r)
    {
        if (r.Length==0) return null;
        int index=(ps5,r[0]) switch { (true,1)=>53,(true,0x31)=>54,(false,1)=>30,(false,0x11)=>32,_=>-1 };
        if (index<0 || index>=r.Length) return null;
        int state=r[index]>>4,level=r[index]&15;
        if (ps5 && state>2 || !ps5 && level>11) return null;
        bool charging=ps5?state==1:(state&1)!=0 && level<10;
        int percent=ps5 && state==2?100:Math.Min(100,level*10+5);
        return new Device(name,percent){Charging=charging,Approximate=true};
    }

    private static Device? PassivePad(string path,string name,int vid,int pid,int length)
    {
        using var h=Open(path,0x80000000,0x40000000);
        if (h.IsInvalid) return null;
        using var stream=new FileStream(h,FileAccess.Read,0,true);
        using var timeout=new CancellationTokenSource(250);
        var report=new byte[length];
        try
        {
            int count=stream.ReadAsync(report.AsMemory(),timeout.Token).AsTask().GetAwaiter().GetResult();
            if (count!=length) return null;
            if (vid==0x054C) return Controller(name,pid is 0x0CE6 or 0x0DF2,report);
            if (report[0] is not (1 or 4) || (report[14]&127)>100) return null;
            return new Device(name,report[14]&127){Charging=(report[14]&128)!=0};
        }
        catch (OperationCanceledException) { return null; }
    }

    private static Device? Vendor(string path,SafeFileHandle info,Caps c) => VendorReport(path,c,info,null);

    internal static Device? VendorReport(string path,Caps c,SafeFileHandle? info,Func<byte[],byte[]?>? transport)
    {
        int vid=Code(path,"vid_"),pid=Code(path,"pid_");
        Device? Level(int? level,bool charging=false,bool approx=false) => level is >=0 and <=100
            ? new Device(info==null?"Demo":ProductName(info),level.Value){Charging=charging,Approximate=approx}:null;
        byte[]? Ask(byte[] bytes,Func<byte[],bool> valid)
        {
            if (c.Output<bytes.Length || c.Output>512 || c.Input is <5 or >512) return null;
            Array.Resize(ref bytes,c.Output);
            if (transport!=null) return transport(bytes) is {} reply && reply.Length==c.Input && valid(reply)?reply:null;
            using var link=Channel(path);
            return link?.Exchange(bytes,valid,500,c.Input);
        }

        if (vid==0x0B05 && c is {Page:>=0xFF00,Output:>=12,Input:>=12})
        {
            bool mouse=CodeInterface(path,"00") && pid is 0x1A1A or 0x1A18 or 0x197F or 0x197D or 0x1A72 or 0x1A70 or 0x1B0C;
            bool keyboard=CodeInterface(path,"01") && pid is 0x1A85 or 0x1A83 or 0x1C10 or 0x1B3F or 0x1CEF or 0x1C25 or 0x1C24 or 0x193E or 0x193C or 0x1AAE or 0x1B78;
            bool receiver=CodeInterface(path,"02") && path.Contains("col02",StringComparison.OrdinalIgnoreCase)
                && pid is 0x1A85 or 0x1B42 or 0x1CF1 or 0x1B06 or 0x1AB0 or 0x1B7A;
            if (mouse || keyboard || receiver)
            {
                byte sub=(byte)(mouse?7:1);
                var r=Ask([(byte)(receiver?2:0),18,sub],b=>b[1]==18 && b[2]==sub);
                if (r!=null)
                {
                    int field=mouse?5:pid is 0x193E or 0x193C or 0x1B06?11:6;
                    return Level(r[field],mouse?r[10]!=0:r[9]==1);
                }
            }
        }
        if (vid==0x0DB0 && c.Input>=15 &&
            (pid==0x9E22 && c is {Page:0xFF0D,Usage:0xB0} || pid is 0x0D3C or 0x0D3B && c is {Page:0xFF00,Usage:1}))
        {
            var r=Ask([0,15,32],b=>b[0]==15 && b[1]==32);
            if (r!=null) return Level(r[14]&127,(r[14]&128)!=0);
        }
        if (vid==0x320F && pid==0x226F && c is {Page:0xFF1C,Usage:0x92,Input:>=10,Output:>=32})
        {
            byte seq=(byte)Random.Shared.Next(1,256);
            var r=Ask([4,seq,0,26,2],b=>b[0]==4 && b[1]==seq && b[2]==0 && b[3]==26 && b[5]==0 && b[6]==0);
            if (r!=null) return Level(r[8],r[9] is 1 or 2);
        }
        if (info!=null && vid==0x046D && c is {Page:0xFFA0,Input:64,Output:64})
            return Centurion(path,ProductName(info));
        if (info!=null && c is {Page:1,Usage:4 or 5,Input:>=15 and <=128} &&
            (vid==0x054C && pid is 0x0CE6 or 0x0DF2 or 0x05C4 or 0x09CC ||
             vid==0x2DC8 && pid is 0x6000 or 0x6001 or 0x6012))
            return PassivePad(path,ProductName(info),vid,pid,c.Input);

        if (vid==0x1038 && c is {Page:0xFFC0,Usage:1} &&
            pid is 0x2232 or 0x2253 or 0x2202 or 0x2206 or 0x220A or 0x223A or 0x227A or 0x22A4
                or 0x22A1 or 0x227E or 0x2258 or 0x229E or 0x22AD or 0x22A5 or 0x22A9 or 0x22A7 or 0x2298)
        {
            var r=Ask([0,0xB0],b=>Nova(pid,b)!=null);
            return r==null?null:Level(Nova(pid,r),approx:pid is 0x2202 or 0x2206 or 0x220A or 0x223A or 0x227A or 0x22A4);
        }
        if (vid==0x03F0 && pid is 0x0696 or 0x018B && c is {Page:0xFF90,Usage:0x303,Input:>=8})
        {
            byte[]? Cloud(byte cmd)=>Ask([6,255,187,cmd,0],r=>r[0]==6 && r[1]==255 && r[2]==187 && r[3]==cmd);
            if (Cloud(2) is {} answer) return Level(answer[7],Cloud(3)?[4]==1);
        }
        if (vid==0x1B1C && pid is 0x0A64 or 0x0A62 or 0x0A3E or 0x0A3D && c is {Page:0xFF42,Usage:1,Input:>=8})
        {
            byte target=(byte)(pid is 0x0A64 or 0x0A3E?9:8);
            var r=Ask([2,target,2,15],b=>b[0]==1 && b[1]==target-8 && b[2]==2 && b[3]==0);
            if (r!=null && BitConverter.ToUInt32(r,4) is <=1000 and var raw)
            {
                var status=Ask([2,target,2,16],b=>b[0]==1 && b[1]==target-8 && b[2]==2 && b[3]==0);
                return Level((int)(raw/10),status!=null && BitConverter.ToUInt32(status,4)==1);
            }
        }
        if (vid is 0x373B or 0x3554 && c is {Page:0xFF02,Usage:2,Input:17,Output:17})
        {
            if (Ask(MouseCommand(3),b=>MouseReply(b,3))?[6]!=1) return null;
            if (Ask(MouseCommand(4),b=>MouseReply(b,4)) is {} r) return Level(r[6],r[7]==1);
        }
        if (info!=null && vid==0x258A && c.Feature==65 && pid is 0x2022 or 0x2011 or 0x2023 or 0x2012 or 0x2024 or 0x2013 or 0x2025 or 0x2014 or 0x2033 or 0x2034 or 0x2036 or 0x201A)
        {
            var data=new byte[65];
            data[3]=data[4]=2;
            data[6]=0x83;
            if (HidD_SetFeature(info,data,65) && HidD_GetFeature(info,data,65) && data[6]==0x83 && data[1]==0xA1)
                return Level(data[8],data[7]==1);
        }
        if (info!=null && vid==0x0ECB && c.Feature is >=2 and <=256 &&
            (pid==0x206B && CodeInterface(path,"03") || pid is 0x205C or 0x2115 or 0x2069 or 0x2088 or 0x203E or 0x203C && CodeInterface(path,"05")))
        {
            int? Feature(byte id)
            {
                var r=new byte[c.Feature];
                r[0]=id;
                return HidD_GetFeature(info,r,r.Length) && r[0]==id?r[1]:null;
            }
            if (Feature(0x68)==1) return Level(Feature(0x49));
        }
        if (vid==0x0B0E && c is {Page:0xFF00,Usage:1 or 5,Input:>=64,Output:>=64}
            && pid is 0xA700 or 0xA701 or 0xA702 or 0xA703 or 0xA704 or 0xA705 or 0xA706 or 0xAE60 or 0xAE62 or 0xAE63)
        {
            var r=Ask([5,4,0,0x23,0x46,0x12,2],b=>b[0]==5 && b[1]==0 && b[2]==4 && b[3]==0x23 &&
                (b[4]&192)==192 && (b[4]&63)>=8 && b[5]==0x12 && b[6]==2);
            if (r!=null) return Level(r[8],(r[7]&1)!=0);
        }
        if (vid==0x37D7 && pid is 0x2501 or 0x2502 or 0x2401 && c is {Page:0xFFA0,Input:>=32})
        {
            var r=Ask([(byte)(pid==0x2501?3:0),0x5A,0xA5,1,2],b=>b[1]==0x5A && b[2]==0xA5 && b[3]==1);
            if (r==null || r[12]>>4>2) return null;
            return Level(r[12]>>4==2?100:(r[12]&15)*(pid==0x2502 || r[6] is 149 or 150 or 152?10:20),r[12]>>4==1,true);
        }
        return null;
    }

    private static bool CodeInterface(string path,string id)=>path.Contains("&mi_"+id,StringComparison.OrdinalIgnoreCase);
}
