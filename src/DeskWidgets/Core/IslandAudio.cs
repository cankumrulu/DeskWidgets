using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System.Windows.Threading;
using Windows.Devices.Enumeration;

namespace DeskWidgets.Core;

// Core Audio callbacks may arrive on a system thread. Rebind and release only on the UI thread.
internal sealed class IslandAudio(Dispatcher dispatcher, Action<string,string,double?> send,
    bool volume, bool mic, bool output) : IMMNotificationClient, IDisposable
{
    private MMDeviceEnumerator? _devices;
    private MMDevice? _render, _capture;
    private AudioEndpointVolume? _speaker, _input;
    private bool _muted;
    private volatile bool _disposed;
    private int _generation;
    internal int Mask => (volume ? 1:0) | (mic ? 2:0) | (output ? 4:0);

    internal void Start()
    {
        try
        {
            _devices=new MMDeviceEnumerator();
            _devices.RegisterEndpointNotificationCallback(this);
            if (volume) Bind(false);
            if (mic) Bind(true);
        }
        catch (Exception) { Dispose(); }
    }

    private void Unbind(bool capture)
    {
        var endpoint=capture ? _input : _speaker;
        var device=capture ? _capture : _render;
        if (capture) { _input=null; _capture=null; }
        else { _speaker=null; _render=null; }
        if (endpoint != null)
        {
            if (capture) endpoint.OnVolumeNotification-=Input;
            else endpoint.OnVolumeNotification-=Output;
        }
        try { device?.Dispose(); } catch (System.Runtime.InteropServices.COMException) { }
    }

    private void Bind(bool capture)
    {
        Unbind(capture);
        if (_devices == null) return;
        try
        {
            if (capture)
            {
                _capture=_devices.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Communications);
                _input=_capture.AudioEndpointVolume;
                _muted=_input.Mute;
                _input.OnVolumeNotification+=Input;
            }
            else
            {
                _render=_devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                _speaker=_render.AudioEndpointVolume;
                _speaker.OnVolumeNotification+=Output;
            }
        }
        catch (Exception) { Unbind(capture); } // no default endpoint or privacy restriction
    }

    private void Post(Action action)
    {
        if (!_disposed && !dispatcher.HasShutdownStarted)
            dispatcher.BeginInvoke(new Action(()=>{ if (!_disposed) action(); }));
    }

    private void Input(AudioVolumeNotificationData data)
    {
        bool muted=data.Muted;
        Post(()=>{
            if (_muted==muted) return;
            _muted=muted;
            send("mic",L.T(muted?"Mikrofon kapalı":"Mikrofon açık"),null);
        });
    }

    private void Output(AudioVolumeNotificationData data)
    {
        int level=(int)Math.Round(data.MasterVolume*100);
        bool muted=data.Muted;
        Post(()=>send("volume",muted?L.T("Ses kapalı"):L.T("Ses")+"  "+level+"%",muted?0:level));
    }

    public void OnDefaultDeviceChanged(DataFlow flow,Role role,string id)
    {
        if (mic && flow==DataFlow.Capture && role==Role.Communications) Post(()=>Bind(true));
        if (flow!=DataFlow.Render || role!=Role.Multimedia) return;
        Post(()=>{
            if (volume) Bind(false);
            if (output) ShowOutput(++_generation);
        });
    }

    private async void ShowOutput(int generation)
    {
        try
        {
            var name=Tools.SystemControls.OutputDeviceName();
            if (string.IsNullOrWhiteSpace(name)) return;
            send("output",name,null);
            // Optional Bluetooth PnP property. Never guess a charge level or use a different device.
            const string battery="{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
            if (name.Contains('"')) return;
            var devices=await DeviceInformation.FindAllAsync($"System.ItemNameDisplay:=\"{name}\" AND System.Devices.Present:=System.StructuredQueryType.Boolean#True",
                new[]{battery},DeviceInformationKind.Device);
            if (_disposed || generation!=_generation) return;
            foreach (var device in devices)
                if (device.Name.Equals(name,StringComparison.OrdinalIgnoreCase) &&
                    device.Properties.TryGetValue(battery,out var value) && value is byte charge && charge<=100)
                {
                    send("output",charge+"%  ·  "+name,charge);
                    break;
                }
        }
        catch (Exception) { /* Windows may not expose accessory battery data. */ }
    }

    public void OnDeviceAdded(string id) { }
    public void OnDeviceRemoved(string id) { }
    public void OnDeviceStateChanged(string id,DeviceState state) { }
    public void OnPropertyValueChanged(string id,PropertyKey key) { }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed=true;
        try { _devices?.UnregisterEndpointNotificationCallback(this); }
        catch (System.Runtime.InteropServices.COMException) { }
        Unbind(true);
        Unbind(false);
        _devices?.Dispose();
        _devices=null;
    }
}
