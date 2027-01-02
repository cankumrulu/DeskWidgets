namespace DeskWidgets.Tools;

internal static partial class HidBattery
{
    private static DeviceBattery.Device? Centurion(string path,string name)
    {
        using var link=Channel(path);
        if (link==null) return null;
        return CenturionBattery(name,(bytes,accept)=>link.Exchange(bytes,accept,350));
    }

    // Discover the receiver bridge first, then the remote state-of-charge feature.
    internal static DeviceBattery.Device? CenturionBattery(string name,Func<byte[],Func<byte[],bool>,byte[]?> exchange)
    {
        byte bridge=0;
        long deadline=Environment.TickCount64+2400;
        byte[]? Query(byte feature,int function,params byte[] args)
        {
            if (Environment.TickCount64>=deadline) return null;
            var packet=new byte[64];
            int i=bridge==0?3:8;
            packet[0]=0x51;
            packet[1]=(byte)(i+args.Length);
            if (bridge!=0)
            {
                packet[3]=bridge;
                packet[4]=0x1A;
                packet[6]=(byte)(3+args.Length);
            }
            packet[i]=feature;
            packet[i+1]=(byte)(function*16+10);
            args.CopyTo(packet,i+2);
            var reply=exchange(packet,b=>b.Length==64 && b[0]==0x51 && b[1]>=i && b[1]<=62 &&
                b[i]==feature && (b[i+1]>>4)==function &&
                (bridge==0 ? b[4]==packet[4] : b[3]==bridge && b[4]==0x10 && b[7]==0));
            return reply==null?null:reply[(i+2)..(reply[1]+2)];
        }
        byte Find(int id)
        {
            if (Query(0,0,0,1) is not [>0 and var set,..] || Query(set,0) is not [var count,..]) return 0;
            for (byte i=0;i<Math.Min((int)count,64);i++)
            {
                var entry=Query(set,1,i);
                if (entry==null) break;
                if (entry.Length>=3 && (entry[1]*256+entry[2])==id) return i;
            }
            return 0;
        }
        bridge=Find(3);
        if (bridge==0) return null;
        var soc=Find(0x104);
        return soc>0 && Query(soc,0) is [<=100 and var percent,_,var state,..] ?
            new DeviceBattery.Device(name,percent){Source="Centurion",Charging=state is 1 or 2}:null;
    }
}
