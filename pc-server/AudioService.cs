using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace PcDeck;

public sealed record AudioSessionDto(string Key, string Name, int Level, bool Muted, string? Icon);
/// <summary>Kind: speakers | headphones | display | mic | other</summary>
public sealed record AudioDeviceDto(string Id, string Name, string Kind);
public sealed record MicDto(string Id, string Name, int Level, bool Muted);
public sealed record AudioState(
    string T, int Master, bool Muted, string Device, List<AudioSessionDto> Sessions,
    string DeviceId, List<AudioDeviceDto> Outputs, MicDto? Mic, List<AudioDeviceDto> Inputs);

/// <summary>Ses seviyesi, uygulama karıştırıcı, mikrofon ve varsayılan aygıt seçimi (Windows Core Audio).</summary>
public sealed class AudioService
{
    const string SystemKey = "__system";
    readonly object _lock = new();
    MMDeviceEnumerator? _en;

    MMDeviceEnumerator En => _en ??= new MMDeviceEnumerator();

    MMDevice Device() => En.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

    MMDevice? Mic()
    {
        try { return En.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console); }
        catch { return null; } // mikrofon yok
    }

    public AudioState GetState()
    {
        lock (_lock)
        {
            using var dev = Device();
            var vol = dev.AudioEndpointVolume;
            var map = new Dictionary<string, AudioSessionDto>();
            var mgr = dev.AudioSessionManager;
            mgr.RefreshSessions();
            var sessions = mgr.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                var s = sessions[i];
                try
                {
                    if (s.State == AudioSessionState.AudioSessionStateExpired) continue;
                    string key, name;
                    string? icon = null;
                    if (s.IsSystemSoundsSession)
                    {
                        key = SystemKey;
                        name = "Sistem sesleri";
                    }
                    else
                    {
                        var info = ProcInfo.Get((int)s.GetProcessID);
                        if (info == null) continue;
                        key = info.Exe;
                        name = info.Display;
                        icon = info.Path;
                    }
                    if (map.ContainsKey(key)) continue;
                    map[key] = new AudioSessionDto(key, name,
                        (int)Math.Round(s.SimpleAudioVolume.Volume * 100), s.SimpleAudioVolume.Mute, icon);
                }
                catch { }
            }
            var list = map.Values
                .OrderBy(x => x.Key == SystemKey ? 1 : 0)
                .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            MicDto? mic = null;
            using (var m = Mic())
            {
                if (m != null)
                {
                    var mv = m.AudioEndpointVolume;
                    mic = new MicDto(m.ID, m.FriendlyName, (int)Math.Round(mv.MasterVolumeLevelScalar * 100), mv.Mute);
                }
            }

            return new AudioState("audio_state",
                (int)Math.Round(vol.MasterVolumeLevelScalar * 100), vol.Mute, dev.FriendlyName, list,
                dev.ID, Devices(DataFlow.Render), mic, Devices(DataFlow.Capture));
        }
    }

    List<AudioDeviceDto> Devices(DataFlow flow)
    {
        var result = new List<AudioDeviceDto>();
        try
        {
            foreach (var d in En.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                using (d)
                {
                    try { result.Add(new AudioDeviceDto(d.ID, d.FriendlyName, Kind(d, flow))); }
                    catch { }
                }
            }
        }
        catch (Exception ex) { Log.Write("aygıtlar okunamadı: " + ex.Message); }
        return result.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static readonly PropertyKey FormFactorKey = new(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

    static string Kind(MMDevice d, DataFlow flow)
    {
        if (flow == DataFlow.Capture) return "mic";
        try
        {
            var v = d.Properties[FormFactorKey]?.Value;
            int ff = v is uint u ? (int)u : v is int i ? i : -1;
            return ff switch
            {
                1 => "speakers",
                3 or 5 => "headphones",
                9 => "display",
                _ => "other",
            };
        }
        catch { return "other"; }
    }

    public void SetMaster(int level)
    {
        lock (_lock)
        {
            using var dev = Device();
            dev.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(level, 0, 100) / 100f;
        }
    }

    public void SetMasterMute(bool mute)
    {
        lock (_lock)
        {
            using var dev = Device();
            dev.AudioEndpointVolume.Mute = mute;
        }
    }

    public void SetMic(int? level, bool? mute)
    {
        lock (_lock)
        {
            using var m = Mic();
            if (m == null) return;
            if (level != null) m.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(level.Value, 0, 100) / 100f;
            if (mute != null) m.AudioEndpointVolume.Mute = mute.Value;
        }
    }

    /// <summary>Aygıtı tüm roller için (çoklu ortam, iletişim, konsol) varsayılan yapar.</summary>
    public bool SetDefaultDevice(string id)
    {
        lock (_lock)
        {
            try
            {
                using (var d = En.GetDevice(id))
                {
                    if (d.State != DeviceState.Active) return false;
                }
                var pc = (IPolicyConfig)new PolicyConfigClient();
                try
                {
                    for (int role = 0; role < 3; role++) Marshal.ThrowExceptionForHR(pc.SetDefaultEndpoint(id, role));
                }
                finally { Marshal.ReleaseComObject(pc); }
                Log.Write("Varsayılan ses aygıtı değişti: " + id);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("aygıt değiştirilemedi: " + ex.Message);
                return false;
            }
        }
    }

    public void SetApp(string key, int? level, bool? mute)
    {
        lock (_lock)
        {
            using var dev = Device();
            var mgr = dev.AudioSessionManager;
            mgr.RefreshSessions();
            var sessions = mgr.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                var s = sessions[i];
                try
                {
                    string k = s.IsSystemSoundsSession ? SystemKey : ProcInfo.Get((int)s.GetProcessID)?.Exe ?? "";
                    if (k != key) continue;
                    if (level != null) s.SimpleAudioVolume.Volume = Math.Clamp(level.Value, 0, 100) / 100f;
                    if (mute != null) s.SimpleAudioVolume.Mute = mute.Value;
                }
                catch { }
            }
        }
    }

    // Windows'un varsayılan ses aygıtını değiştirmek için kullandığı (belgelenmemiş) COM arabirimi.
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    class PolicyConfigClient { }

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat();
        [PreserveSig] int GetDeviceFormat();
        [PreserveSig] int ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod();
        [PreserveSig] int SetProcessingPeriod();
        [PreserveSig] int GetShareMode();
        [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue();
        [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
        [PreserveSig] int SetEndpointVisibility();
    }
}
