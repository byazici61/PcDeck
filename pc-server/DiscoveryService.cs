using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace PcDeck;

/// <summary>Telefonun ağdaki bilgisayarı bulması için UDP yayınlarına cevap verir.</summary>
public sealed class DiscoveryService
{
    readonly int _port, _discoveryPort;
    readonly CancellationTokenSource _cts = new();
    UdpClient? _udp;

    public DiscoveryService(int port, int discoveryPort)
    {
        _port = port;
        _discoveryPort = discoveryPort;
    }

    public void Start()
    {
        try
        {
            _udp = new UdpClient(new IPEndPoint(IPAddress.Any, _discoveryPort)) { EnableBroadcast = true };
            // ICMP "port unreachable" yüzünden ReceiveAsync'in hata vermesini engelle.
            const int SIO_UDP_CONNRESET = -1744830452;
            _udp.Client.IOControl(SIO_UDP_CONNRESET, new byte[] { 0 }, null);
            _ = Task.Run(Loop);
        }
        catch (Exception ex) { Log.Write("Keşif servisi başlatılamadı: " + ex.Message); }
    }

    async Task Loop()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var r = await _udp!.ReceiveAsync(_cts.Token);
                var text = Encoding.UTF8.GetString(r.Buffer);
                if (!text.StartsWith("PCDECK_DISCOVER")) continue;
                var reply = JsonSerializer.SerializeToUtf8Bytes(
                    new { t = "pcdeck", name = Environment.MachineName, port = _port }, DeckHub.Json);
                await _udp.SendAsync(reply, reply.Length, r.RemoteEndPoint);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Log.Write("Keşif: " + ex.Message);
                await Task.Delay(500);
            }
        }
    }

    public void Stop()
    {
        _cts.Cancel();
        _udp?.Dispose();
    }
}
