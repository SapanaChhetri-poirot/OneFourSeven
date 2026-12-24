using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace SnookerHouse.Core;

public record Announce(string App, string Id, string Name, int Port, bool Reply);
public record Found(string Id, string Name, IPEndPoint Address, DateTime Seen);

/// <summary>Finds other devices on the same network, and takes their calls.</summary>
public sealed class Nearby : IDisposable
{
    public const int Port = 14714;
    const string AppName = "one-four-seven";

    readonly string id = Guid.NewGuid().ToString("N"), name;
    readonly TcpListener listener;
    readonly UdpClient udp;
    readonly CancellationTokenSource stop = new();
    readonly Dictionary<string, Found> found = [];
    readonly Action<TcpClient> onCall;
    readonly Action<string, Exception> onError;

    /// <summary>The port calls come in on. Normally the fixed one, unless another app has it.</summary>
    public int CallPort => ((IPEndPoint)listener.LocalEndpoint).Port;

    public Nearby(string name, Action<TcpClient> onCall, Action<string, Exception> onError)
    {
        (this.name, this.onCall, this.onError) = (name, onCall, onError);
        listener = new(IPAddress.Any, Port);
        try { listener.Start(); }
        catch (SocketException) { listener = new(IPAddress.Any, 0); listener.Start(); }
        udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
        _ = Task.Run(TakeCalls);
        _ = Task.Run(Listen);
    }

    /// <summary>Devices heard from in the last 10 seconds.</summary>
    public List<Found> Devices()
    {
        lock (found) return found.Values.Where(d => d.Seen > DateTime.UtcNow.AddSeconds(-10)).OrderBy(d => d.Name).ToList();
    }

    /// <summary>Asks "who is there?". Call it every few seconds while someone is looking.</summary>
    public void Look()
    {
        var hello = Message(false);
        foreach (var to in Broadcasts())
            try { udp.Send(hello, new IPEndPoint(to, Port)); }
            catch (SocketException) { } // a network card that is off
    }

    byte[] Message(bool reply) => JsonSerializer.SerializeToUtf8Bytes(new Announce(AppName, id, name, CallPort, reply), Json.Default.Announce);

    async Task Listen()
    {
        while (!stop.IsCancellationRequested)
            try
            {
                var got = await udp.ReceiveAsync(stop.Token);
                if (got.Buffer.Length > 1000) continue;
                Announce? a;
                try { a = JsonSerializer.Deserialize(got.Buffer, Json.Default.Announce); }
                catch (JsonException) { continue; } // some other app
                if (a is not { App: AppName } || a.Id == id || a.Port is <= 0 or > 65535) continue;
                lock (found) if (found.Count < 50 || found.ContainsKey(a.Id)) found[a.Id] = new(a.Id, a.Name.Length > 40 ? a.Name[..40] : a.Name, new(got.RemoteEndPoint.Address, a.Port), DateTime.UtcNow);
                // Answer straight back: a firewall on the asker lets an answer in.
                if (!a.Reply) await udp.SendAsync(Message(true), got.RemoteEndPoint, stop.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException e) { onError("Looking for devices", e); await Pause(); }
    }

    async Task TakeCalls()
    {
        while (!stop.IsCancellationRequested)
            try { onCall(await listener.AcceptTcpClientAsync(stop.Token)); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException e) { onError("Taking a call", e); await Pause(); }
    }

    async Task Pause() { try { await Task.Delay(2000, stop.Token); } catch (OperationCanceledException) { } }

    static IEnumerable<(IPAddress Address, IPAddress Mask)> Networks()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus is OperationalStatus.Up or OperationalStatus.Unknown && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(n => n.GetIPProperties()).OrderByDescending(HasRouter) // PCs often have unused virtual cards too
                .SelectMany(p => p.UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address)).Select(a => (a.Address, a.IPv4Mask)).ToList();
        }
        catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException or NotImplementedException) { return []; }
    }

    static bool HasRouter(IPInterfaceProperties p)
    {
        try { return p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)); }
        catch (PlatformNotSupportedException) { return false; }
    }

    static List<IPAddress> Broadcasts() => Networks().Select(n =>
    {
        byte[] address = n.Address.GetAddressBytes(), mask = n.Mask.GetAddressBytes();
        return new IPAddress(address.Select((b, i) => (byte)(b | ~mask[i])).ToArray());
    }).Append(IPAddress.Broadcast).Distinct().ToList();

    /// <summary>This device's own addresses, to type in on the other one if it isn't found.</summary>
    public List<string> MyAddresses() => Networks().Select(n => $"{n.Address}").Where(a => !a.StartsWith("169.254.")).Select(a => CallPort == Port ? a : $"{a}:{CallPort}").ToList();

    /// <summary>Reads "192.168.1.20" or "192.168.1.20:14714".</summary>
    public static IPEndPoint? ReadAddress(string text) =>
        IPEndPoint.TryParse(text.Trim(), out var e) && e.AddressFamily == AddressFamily.InterNetwork && text.Count(c => c == '.') == 3 ? new(e.Address, e.Port == 0 ? Port : e.Port) : null;

    public void Dispose() { stop.Cancel(); listener.Stop(); udp.Dispose(); }
}
