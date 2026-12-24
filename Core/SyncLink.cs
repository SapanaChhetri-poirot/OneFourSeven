using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SnookerHouse.Core;

public record Hello(string DeviceId, byte[] Proof, DateTime Clock, int Version, bool IsNew, bool Again);
public record Plan(bool AskerGives);
public record Answer(bool Yes, string Reason = "");
public record Copy(string Letter, byte[] Database);
/// <summary>Sent while connected. Got is how many of these have arrived and been saved.</summary>
public record Live(Snapshot? Changes, long Got, bool Bye);

/// <summary>The questions a sync asks people. The screens show them.</summary>
public interface ISyncUi
{
    /// <summary>On the asking device, the first time. True: this device has the right records. Null: stop.</summary>
    Task<bool?> ChooseGiver(string peer);
    /// <summary>Code is empty for a device already known.</summary>
    Task<bool> Allow(string peer, string code, string whatHappens);
}

/// <summary>What the answering device takes. Busy is a reason to refuse. MayReturn is for devices that were just connected.</summary>
public record Rules(bool TakesNew, string Busy = "", Func<string, bool>? MayReturn = null);

/// <summary>
/// An encrypted connection between two devices on the same network.
/// Both make a one-time key pair. The asker first sends a fingerprint of its key, so nobody in between can pick a key that gives the same code.
/// </summary>
public sealed class SyncLink : IDisposable
{
    const int Small = 8 * 1024, Large = 128 * 1024 * 1024;
    static readonly TimeSpan Quick = TimeSpan.FromSeconds(15), People = TimeSpan.FromMinutes(3);

    readonly TcpClient tcp;
    readonly NetworkStream stream;
    readonly bool asking;
    AesGcm? send, receive;
    long sent, received;

    public string Peer { get; private set; } = "";
    /// <summary>Six numbers that are the same on both devices only if nobody is in between.</summary>
    public string Code { get; private set; } = "";
    byte[] session = [];
    /// <summary>The other device's id. Known once Run has started.</summary>
    public string PeerId { get; private set; } = "";
    /// <summary>When the other device was last heard.</summary>
    public DateTime Heard { get; private set; } = DateTime.UtcNow;
    /// <summary>This only picked up a lost connection, so the full sync was left out.</summary>
    public bool Again { get; private set; }
    /// <summary>The other device has every change up to this mark.</summary>
    public long Sure { get; private set; }

    SyncLink(TcpClient tcp, bool asking) => (this.tcp, stream, this.asking) = (tcp, tcp.GetStream(), asking);

    public static async Task<SyncLink> Connect(IPEndPoint to, string myName, CancellationToken stop = default)
    {
        var tcp = new TcpClient(to.AddressFamily);
        try
        {
            using var limit = Limit(stop, TimeSpan.FromSeconds(8));
            await tcp.ConnectAsync(to, limit.Token);
            var link = new SyncLink(tcp, true);
            await link.Greet(myName, stop);
            return link;
        }
        catch { tcp.Dispose(); throw; }
    }

    public static async Task<SyncLink> Accept(TcpClient tcp, string myName, CancellationToken stop = default)
    {
        try
        {
            var link = new SyncLink(tcp, false);
            await link.Greet(myName, stop);
            return link;
        }
        catch { tcp.Dispose(); throw; }
    }

    async Task Greet(string myName, CancellationToken stop)
    {
        using var limit = Limit(stop, Quick);
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] mine = key.ExportSubjectPublicKeyInfo(), name = Encoding.UTF8.GetBytes(myName.Length > 40 ? myName[..40] : myName), theirs, peer;
        byte[] askerKey, askerName, otherKey, otherName;
        if (asking)
        {
            await Write(SHA256.HashData(mine), limit.Token);
            await Write(name, limit.Token);
            theirs = await Read(Small, limit.Token);
            peer = await Read(Small, limit.Token);
            await Write(mine, limit.Token);
            (askerKey, askerName, otherKey, otherName) = (mine, name, theirs, peer);
        }
        else
        {
            var promise = await Read(Small, limit.Token);
            peer = await Read(Small, limit.Token);
            await Write(mine, limit.Token);
            await Write(name, limit.Token);
            theirs = await Read(Small, limit.Token);
            if (!CryptographicOperations.FixedTimeEquals(promise, SHA256.HashData(theirs))) throw new CryptographicException("The key doesn't match its fingerprint.");
            (askerKey, askerName, otherKey, otherName) = (theirs, peer, mine, name);
        }
        Peer = Clean(Encoding.UTF8.GetString(peer));
        session = SHA256.HashData([.. SHA256.HashData(askerKey), .. SHA256.HashData(askerName), .. SHA256.HashData(otherKey), .. SHA256.HashData(otherName)]);
        using var other = ECDiffieHellman.Create();
        other.ImportSubjectPublicKeyInfo(theirs, out _);
        var secret = key.DeriveKeyFromHash(other.PublicKey, HashAlgorithmName.SHA256);
        byte[] Make(string use, int size) => HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, size, session, Encoding.UTF8.GetBytes(use));
        var (a, b) = (new AesGcm(Make("asker", 32), 16), new AesGcm(Make("other", 32), 16));
        (send, receive) = asking ? (a, b) : (b, a);
        Code = $"{BinaryPrimitives.ReadUInt32BigEndian(Make("code", 4)) % 1_000_000:000\u00A0000}"; // never split over two lines
    }

    static string Clean(string name) => new string(name.Where(c => !char.IsControl(c)).Take(40).ToArray()).Trim() is { Length: > 0 } n ? n : "Another device";

    /// <summary>Runs a whole sync. Returns the message to show at the end. With again, only picks up a connection that was lost.</summary>
    public async Task<string> Run(Hall hall, ISyncUi ui, Rules rules, bool again = false, Action<string>? step = null, CancellationToken stop = default)
    {
        await Send(new Hello(hall.DeviceId, hall.Proof(session, asking), DateTime.UtcNow, Hall.SyncVersion, hall.IsNew, again), Json.Default.Hello, stop);
        var them = await Receive(Json.Default.Hello, Small, Quick, stop);
        PeerId = them.DeviceId;
        if (them.Version != Hall.SyncVersion) throw new HallException("The two devices have different versions of the app. Update both first.");
        var gap = (them.Clock - DateTime.UtcNow).Duration();
        if (gap > TimeSpan.FromMinutes(2)) throw new HallException($"The clocks on the two devices are {Hall.Many((int)gap.TotalMinutes, "minute")} apart. Turn on automatic date and time on both.");
        if (them.DeviceId == hall.DeviceId) throw new HallException("This is the same device.");
        if (them.IsNew && hall.IsNew) throw new HallException("Both devices are new. Set up one of them first.");
        var known = CryptographicOperations.FixedTimeEquals(them.Proof, hall.Proof(session, !asking));
        if (again || them.Again)
        {
            await Agree(new(asking || (known && rules.MayReturn?.Invoke(them.DeviceId) == true), "Tap Sync to connect again."), stop);
            if (!known) throw new HallException("The records were replaced. Tap Sync to connect again.");
            Again = true;
            return $"Connected to {Peer}.";
        }
        // The first copy always asks an owner on both devices. After that, anyone logged in may sync.
        return known ? await SyncKnown(hall, ui, rules, step, stop) : await FirstCopy(hall, them, ui, rules, step, stop);
    }

    async Task<string> SyncKnown(Hall hall, ISyncUi ui, Rules rules, Action<string>? step, CancellationToken stop)
    {
        step?.Invoke($"Waiting for {Peer} to allow it…");
        var refuse = rules.Busy != "" ? rules.Busy : hall.Me == null ? "Log in on this device first." : null;
        await Agree(refuse != null ? new(false, refuse) : new(asking || await ui.Allow(Peer, "", "Both devices will have the same records. They stay connected until one of them stops or closes the app.")), stop);
        step?.Invoke("Syncing…");
        await Task.Delay(50, stop); // so the screen can show it
        Sure = hall.Mark();
        var all = hall.Snapshot();
        var sending = Task.Run(() => SendBytes(Pack(JsonSerializer.SerializeToUtf8Bytes(all, Json.Default.Snapshot)), stop), stop); // both send at once, so neither waits for the other
        var got = await ReceiveBytes(Large, People, stop);
        var theirs = await Task.Run(() => Hall.Different(JsonSerializer.Deserialize(Unpack(got), Json.Default.Snapshot)!, all), stop);
        await sending;
        var check = hall.Merge(theirs, Peer).Check;
        await Finish(stop);
        return $"Synced with {Peer}.{ToCheck(check)}";
    }

    public static string ToCheck(List<string> check) => check.Count == 0 ? "" : $" Please check:\n\n{string.Join("\n", check.Select(c => $"• {c}"))}";

    async Task<string> FirstCopy(Hall hall, Hello them, ISyncUi ui, Rules rules, Action<string>? step, CancellationToken stop)
    {
        var refuse = rules.Busy != "" ? rules.Busy : !rules.TakesNew ? "Open More, then Sync with another device, on this device too."
            : !hall.IsNew && !hall.IsAdmin ? "The first time, an owner must be logged in on both devices." : null;
        bool gives;
        if (asking)
        {
            var choice = refuse != null || hall.IsNew ? false : them.IsNew ? true : await ui.ChooseGiver(Peer);
            gives = choice ?? throw new HallException(Nothing);
            await Send(new Plan(gives), Json.Default.Plan, stop);
        }
        else gives = !(await Receive(Json.Default.Plan, Small, People, stop)).AskerGives;
        if (gives && hall.IsNew) refuse = "This device has no records to give.";
        step?.Invoke($"Compare the code on {Peer}: {Code}");
        var what = gives ? $"{Peer} will get a copy of everything on this device." : hall.IsNew ? $"This device will get a copy of everything on {Peer}." : $"Everything on this device will be replaced by the records on {Peer}. A safety copy is kept.";
        await Agree(refuse != null ? new(false, refuse) : new(await ui.Allow(Peer, Code, what)), stop);
        step?.Invoke("Copying…");
        if (gives)
        {
            Sure = hall.Mark();
            await SendBytes(Pack(JsonSerializer.SerializeToUtf8Bytes(hall.GiveCopy(them.DeviceId, Peer), Json.Default.Copy)), stop);
            await Finish(stop);
            return $"{Peer} now has everything.";
        }
        hall.TakeCopy(JsonSerializer.Deserialize(Unpack(await ReceiveBytes(Large, People, stop)), Json.Default.Copy)!, Peer);
        Sure = hall.Mark();
        await Finish(stop);
        return $"This device now has everything from {Peer}. Log in with the PIN you use there.";
    }

    /// <summary>
    /// Keeps both devices the same until one says bye or the connection is lost, which throws.
    /// Checks for changes every second, and sends an empty message every 10 seconds to show it is still there.
    /// </summary>
    public async Task StayConnected(Hall hall, long from, Action<Merged> merged, Func<bool> leave, CancellationToken stop = default)
    {
        var generation = hall.Generation;
        var (mark, got, out_, last) = (from, 0L, 0L, DateTime.MinValue);
        var waiting = new Queue<(long Number, long Mark)>(); // sent, but not yet known to have arrived
        Sure = from;
        Task<Live> Next() => Receive(Json.Default.Live, Large, TimeSpan.FromSeconds(45), stop);
        var reading = Next();
        try
        {
            while (true)
            {
                var bye = leave() || hall.Generation != generation;
                if (!bye)
                {
                    var now = hall.Mark();
                    var changes = hall.ChangesSince(mark);
                    mark = now;
                    if (changes != null || DateTime.UtcNow - last > TimeSpan.FromSeconds(10))
                    {
                        await Send(new Live(changes, got, false), Json.Default.Live, stop);
                        waiting.Enqueue((++out_, now));
                        last = DateTime.UtcNow;
                    }
                }
                else { await Send(new Live(null, got, true), Json.Default.Live, stop); return; }

                await Task.WhenAny(reading, Task.Delay(1000, stop));
                if (!reading.IsCompleted) continue;
                var message = await reading;
                Heard = DateTime.UtcNow;
                if (message.Bye) return;
                if (hall.Generation != generation) continue; // replaced while waiting, so don't mix
                if (message.Changes != null) merged(hall.Merge(message.Changes, Peer, false));
                got++;
                while (waiting.TryPeek(out var w) && w.Number <= message.Got) Sure = waiting.Dequeue().Mark;
                reading = Next();
            }
        }
        finally { _ = reading.ContinueWith(t => t.Exception, TaskScheduler.Default); }
    }

    const string Nothing = "Stopped. Nothing was changed.";

    // Both must say yes.
    async Task Agree(Answer mine, CancellationToken stop)
    {
        await Send(mine, Json.Default.Answer, stop);
        if (!mine.Yes)
        {
            // Hanging up with something unread could lose the answer on its way.
            try { await ReceiveBytes(Small, TimeSpan.FromSeconds(2), stop); }
            catch (Exception e) when (e is IOException or OperationCanceledException) { }
            throw new HallException(mine.Reason == "" ? Nothing : mine.Reason);
        }
        var theirs = await Receive(Json.Default.Answer, Small, People, stop);
        if (!theirs.Yes) throw new HallException(theirs.Reason == "" ? $"{Peer} said no." : $"{Peer} says: {theirs.Reason}");
    }

    // Tells the other side it is saved here, and waits to hear the same.
    async Task Finish(CancellationToken stop)
    {
        try
        {
            await Send(new Answer(true), Json.Default.Answer, stop);
            await Receive(Json.Default.Answer, Small, TimeSpan.FromMinutes(1), stop);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException)
        {
            throw new HallException($"Saved here, but {Peer} may not have finished. Sync again to be sure.");
        }
    }

    // ---- Messages: a length, then the encrypted text ----

    Task Send<T>(T message, JsonTypeInfo<T> type, CancellationToken stop) => SendBytes(JsonSerializer.SerializeToUtf8Bytes(message, type), stop);

    async Task<T> Receive<T>(JsonTypeInfo<T> type, int max, TimeSpan wait, CancellationToken stop) =>
        JsonSerializer.Deserialize(await ReceiveBytes(max, wait, stop), type) ?? throw new IOException("Empty message.");

    async Task SendBytes(byte[] plain, CancellationToken stop)
    {
        var box = new byte[plain.Length + 16];
        send!.Encrypt(Nonce(sent++), plain, box.AsSpan(0, plain.Length), box.AsSpan(plain.Length));
        using var limit = Limit(stop, People);
        await Write(box, limit.Token);
    }

    async Task<byte[]> ReceiveBytes(int max, TimeSpan wait, CancellationToken stop)
    {
        using var limit = Limit(stop, wait);
        var box = await Read(max, limit.Token);
        if (box.Length < 16) throw new IOException("The message is too short.");
        var plain = new byte[box.Length - 16];
        receive!.Decrypt(Nonce(received++), box.AsSpan(0, plain.Length), box.AsSpan(plain.Length), plain);
        return plain;
    }

    static byte[] Nonce(long n)
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteInt64BigEndian(bytes.AsSpan(4), n);
        return bytes;
    }

    async Task Write(byte[] data, CancellationToken stop)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        await stream.WriteAsync(length, stop);
        await stream.WriteAsync(data, stop);
    }

    async Task<byte[]> Read(int max, CancellationToken stop)
    {
        var length = new byte[4];
        await stream.ReadExactlyAsync(length, stop);
        var size = BinaryPrimitives.ReadInt32BigEndian(length);
        if (size < 0 || size > max) throw new IOException($"A message of {size} bytes is not allowed.");
        var data = new byte[size];
        await stream.ReadExactlyAsync(data, stop);
        return data;
    }

    static byte[] Pack(byte[] data)
    {
        using var to = new MemoryStream();
        using (var zip = new GZipStream(to, CompressionLevel.Fastest)) zip.Write(data);
        return to.ToArray();
    }

    static byte[] Unpack(byte[] data)
    {
        using var to = new MemoryStream();
        using (var zip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress)) zip.CopyTo(to);
        return to.ToArray();
    }

    static CancellationTokenSource Limit(CancellationToken stop, TimeSpan time)
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(time);
        return limit;
    }

    public void Dispose() { tcp.Dispose(); send?.Dispose(); receive?.Dispose(); }
}
