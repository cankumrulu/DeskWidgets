using DeskWidgets.Tools;

internal static class PeripheralTests
{
    public static void Run(Action<string,bool,string> check)
    {
        void Test(string title,bool pass)=>check("Pil: "+title,pass,"");
        var response=HidBattery.RazerRequest(0x1F);
        response[1]=2;
        response[10]=175;
        Test("Viper V3 Synapse 4",HidBattery.RazerPercent(response,true)==68);
        Test("Other Razer rounding",HidBattery.RazerPercent(response)==69);
        response[10]=176;
        Test("Viper V3 next level",HidBattery.RazerPercent(response,true)==69);
        response[10]=255;
        Test("Viper V3 full",HidBattery.RazerPercent(response,true)==100);
        response[10]=0;
        Test("Viper V3 sleeping",HidBattery.RazerPercent(response,true)==null);
        var viper=new DeviceBattery.Device("Viper",69){ Receiver="usb" };
        var when=DateTime.Now.AddMinutes(-5);
        var prior=new Dictionary<string,(DeviceBattery.Device,DateTime)>{{viper.Key,(viper,when)}};
        var readings=new List<DeviceBattery.Device>();
        PeripheralPower.RestoreSleeping(readings,["usb"],prior);
        Test("sleep",readings.Single().LastSeen==when && readings.Single().Percent==69);
        readings=[viper with {Percent=68}];
        PeripheralPower.RestoreSleeping(readings,["usb"],prior);
        Test("wake",readings.Single() is {Percent:68,LastSeen:null});
        readings.Clear();
        PeripheralPower.RestoreSleeping(readings,[],prior);
        Test("unplug",readings.Count==0 && prior.Count==0);
        Test("XInput wired", PeripheralPower.Xbox(0,1,3)==null);
        Test("XInput levels", PeripheralPower.Xbox(1,2,2)?.Label=="2/3" && PeripheralPower.Xbox(0,2,4)==null);
        Test("Nova 7",HidBattery.Nova(0x2202,[0,176,0,3,1])==75);
        Test("Nova offline",HidBattery.Nova(0x2202,[0,176,0,3,0])==null);
        Test("Nova 5",HidBattery.Nova(0x2232,[0,176,1,0,87])==87);
        Test("Nova 7 Gen 2",HidBattery.Nova(0x227E,[0,176,0,63,1])==63);
        DeviceBattery.Device? Packet(string path,int page,int usage,Func<byte[],byte[]> simulate)=>
            HidBattery.VendorReport(path,new HidBattery.Caps(usage,page,64,64,0),null,simulate);
        Test("HyperX Cloud II",Packet("vid_03f0&pid_0696",0xFF90,0x303,b=>{
            if (b[3]==2) b[7]=88; else b[4]=1; return b;
        }) is {Percent:88,Charging:true});
        Test("HyperX short",Packet("vid_03f0&pid_0696",0xFF90,0x303,_=>[6,255,187,2])==null);
        Test("Corsair Virtuoso",Packet("vid_1b1c&pid_0a64",0xFF42,1,b=>{
            byte[] r=new byte[64]; r[0]=1;r[1]=1;r[2]=2;
            BitConverter.GetBytes(b[3]==15?720:1).CopyTo(r,4);
            return r;
        }) is {Percent:72,Charging:true});
        Test("ASUS Azoth",Packet("vid_0b05&pid_1a85&mi_01",0xff00,1,b=>{b[6]=79;return b;})?.Percent==79);
        Test("MSI",Packet("vid_0db0&pid_9e22",0xff0d,0xb0,b=>{b[0]=15;b[1]=32;b[14]=0xD6;return b;}) is {Percent:86,Charging:true});
        Test("Redragon",Packet("vid_320f&pid_226f",0xff1c,0x92,b=>{b[8]=96;return b;})?.Percent==96);
        Test("Flydigi",Packet("vid_37d7&pid_2502",0xffa0,1,b=>{b[12]=8;return b;})?.Percent==80);
        Test("Jabra Link",Packet("vid_0b0e&pid_a700",0xff00,5,b=>{b[1]=0;b[2]=4;b[4]=0xc8;b[8]=76;return b;})?.Percent==76);
        Test("Unknown",Packet("vid_ffff&pid_1234",0xff00,1,_=>throw new Exception("Unexpected query"))==null);
        var mouse=HidBattery.MouseCommand(4);
        Test("ATK checksum",HidBattery.MouseReply(mouse,4) && !HidBattery.MouseReply(mouse,3));
        mouse[6]=99;
        Test("ATK damaged",!HidBattery.MouseReply(mouse,4));
        var pad=new byte[64];
        pad[0]=1;
        pad[53]=0x15;
        Test("DualSense USB",HidBattery.Controller("PS5",true,pad) is {Percent:55,Charging:true});
        pad[53]=0xF0;
        Test("Charging error",HidBattery.Controller("PS5",true,pad)==null);
        Test("Truncated",HidBattery.Controller("PS5",true,[1,0])==null);
        var pods=new byte[27];
        pods[0]=7;pods[1]=25;pods[2]=1;pods[5]=32;pods[6]=0x85;pods[7]=0x1F;
        Test("AirPods",EarbudBattery.Apple("Pods",pods) is [{Percent:50,Charging:true},{Percent:80}]);
        Test("Galaxy malformed",EarbudBattery.Samsung("Buds",[253,7,0,96,1,11,12,3,0,0,221]).Count==0);
        Test("History",PeripheralPower.Estimate(80,70,TimeSpan.FromHours(1))==25200 &&
            PeripheralPower.Estimate(80,78,TimeSpan.FromHours(1))==0);
        Test("Deduplication",PeripheralPower.Merge([new("Mouse",80){Slot="1"},new("Mouse",85){Slot="2"},
            new("Mouse",80){Source="Windows"}]).Count==2);
        byte[]? Simulate(byte[] request,Func<byte[],bool> accept)
        {
            bool bridge=request[3]==1 && request[4]==26;
            int i=bridge?8:3;
            var reply=(byte[])request.Clone();
            if (bridge) reply[4]=16;
            byte[] data=request[i] switch {
                0=>[2],2 when request[i+1]==10=>[2],
                2 when request[i+2]==0=>[0,0,0],
                2=>bridge?[1,1,4]:[1,0,3],
                1=>[81,0,2],_=>[]};
            reply[1]=(byte)(i+data.Length);
            data.CopyTo(reply,i+2);
            return accept(reply)?reply:null;
        }
        Test("Centurion bridge",HidBattery.CenturionBattery("G",Simulate) is {Percent:81,Charging:true});
    }
}
