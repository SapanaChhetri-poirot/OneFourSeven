using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using SnookerHouse.Core;
using Xunit;

namespace SnookerHouse.Tests;

/// <summary>Two devices of one hall. A is the PC, B the phone that copied everything from it.</summary>
public abstract class TwoDevices : IDisposable
{
    protected readonly string folder = Directory.CreateTempSubdirectory("sync").FullName;
    protected DateTime now = new DateTime(2026, 12, 23, 18, 0, 0, DateTimeKind.Local).ToUniversalTime();
    protected readonly Hall a, b;

    protected TwoDevices()
    {
        a = New("a");
        a.Login(a.Staff()[0].Id, "1111");
        a.SetUp("Test Hall", (Game.Snooker, 4, 100), (Game.Pool, 3, 60));
        b = New("b");
    }

    protected Hall New(string name) => new(Path.Combine(folder, $"{name}.db"), () => now);

    protected void Join(Hall from, Hall to)
    {
        to.TakeCopy(from.GiveCopy(to.DeviceId, "Phone"), "PC");
        to.Login(to.Staff()[0].Id, "1111");
    }

    // Both send what they had before either merges, as in the app.
    protected (List<string> A, List<string> B) Sync()
    {
        var (fromA, fromB) = (a.Snapshot(), b.Snapshot());
        var result = (a.Merge(fromB, "Phone").Check, b.Merge(fromA, "PC").Check);
        Same();
        return result;
    }

    protected void Same()
    {
        Assert.Equal(Dump(a), Dump(b));
        Assert.False(a.Merge(b.Snapshot(), "Phone").Changed); // nothing left to do, so connected devices go quiet
        Assert.False(b.Merge(a.Snapshot(), "PC").Changed);
    }

    static string Dump(Hall h)
    {
        var s = h.Snapshot();
        IEnumerable<object> rows = [.. s.Boards, .. s.Bills, .. s.Lines, .. s.Payments, .. s.Customers, .. s.Items, .. s.Moves, .. s.Expenses, .. s.Closes, .. s.Counts,
            .. s.Staff.Select(p => { (p.WrongPins, p.LockedUntil) = (0, default); return p; }), .. s.Log, .. s.Settings];
        return string.Join("\n", rows.Select(r => $"{r.GetType().Name} {string.Join(" ", r.GetType().GetProperties().Select(p => p.GetValue(r) is DateTime d ? d.Ticks : p.GetValue(r)))}").Order());
    }

    protected static string Id(Hall h, string board) => h.Boards().First(x => x.Name == board).Id;
    protected static string Item(Hall h) => h.Items().First(i => i.Item.Name == "Coke 250ml").Item.Id;
    protected static int Stock(Hall h) => h.Items().First(i => i.Item.Name == "Coke 250ml").Stock;
    protected static void Fails(string part, Action act) => Assert.Contains(part, Assert.Throws<HallException>(act).Message);
    public void Dispose() { a.Dispose(); b.Dispose(); Directory.Delete(folder, true); }
}

public class MergeTests : TwoDevices
{
    public MergeTests() => Join(a, b);

    [Fact] public void ACopyIsTheSameButStaysItsOwnDevice()
    {
        Sync();
        Assert.NotEqual(a.DeviceId, b.DeviceId);
        Assert.Equal(("Phone", "PC"), (a.LastSync!.Value.With, b.LastSync!.Value.With));
        var (x, y) = (a.StartBill(null), b.StartBill(null));
        Assert.EndsWith("-001", a.Bill(x).Bill.Number);
        Assert.EndsWith("-B001", b.Bill(y).Bill.Number);
        using var c = New("c");
        Join(a, c);
        Assert.EndsWith("-C001", c.Bill(c.StartBill(null)).Bill.Number);
        Join(a, b); // joining again keeps the letter
        Assert.EndsWith("-B001", b.Bill(b.StartBill(null)).Bill.Number);
        Sync();
    }

    [Fact] public void FramesAndItemsFromBothAreAdded()
    {
        var id = a.StartBill(Id(a, "Snooker 1"));
        a.AddItem(id, Item(a));
        Sync();
        a.AddFrame(id); a.AddItem(id, Item(a));
        b.AddFrame(id); b.AddFrame(id); b.AddItem(id, Item(b));
        b.ChangeLine(b.Bill(id).Lines.First(l => l.ItemId != null), -1);
        Assert.Empty(Sync().A);
        Assert.Equal((4, 2, 4 * 100 + 2 * 60), (b.Bill(id).Frames, b.Bill(id).Lines.First(l => l.ItemId != null).Qty, b.Bill(id).Total));
        Assert.Equal(-2, Stock(a));
        // Either device can take off what the other one added.
        for (var i = 0; i < 4; i++) a.ChangeLine(a.Bill(id).Lines.First(l => l.IsFrame), -1);
        Sync();
        Assert.Equal(0, b.Bill(id).Frames);
    }

    [Fact] public void OnlyOnePaymentCounts()
    {
        var id = a.StartBill(Id(a, "Snooker 1"));
        Sync();
        a.Pay(id, 0, "", (Method.Cash, 100));
        now = now.AddMinutes(1);
        b.Pay(id, 0, "", (Method.eSewa, 100));
        var check = Sync();
        Assert.Contains("second payment of Rs 100 by Cash", Assert.Single(check.A));
        Assert.Equal(check.A, check.B);
        Assert.Equal((Method.eSewa, 100), (Assert.Single(a.Bill(id).Payments).Method, a.TodayTakings().Collected));
        Assert.Empty(Sync().A); // told once
    }

    [Fact] public void AFrameAddedAfterPaymentIsShownAsUnpaid()
    {
        var id = a.StartBill(Id(a, "Snooker 1"));
        Sync();
        a.Pay(id, 0, "", (Method.Cash, 100));
        now = now.AddMinutes(1);
        b.AddFrame(id);
        b.SetPlayers(id, 4); // newer than the payment, but paid stays paid
        Assert.Contains("Rs 100 is still to pay", Assert.Single(Sync().B));
        Assert.Equal((BillStatus.Paid, 100), (b.Bill(id).Bill.Status, b.Bill(id).Unpaid));
        a.Reopen(id, "one more frame");
        a.Pay(id, 0, "", (Method.Cash, 200));
        Assert.Empty(Sync().B);
        Assert.Equal((0, 200), (b.Bill(id).Unpaid, b.TodayTakings().Collected));
    }

    [Fact] public void ABoardStartedTwiceKeepsBothBills()
    {
        var (x, y) = (a.StartBill(Id(a, "Snooker 1")), b.StartBill(Id(b, "Snooker 1")));
        Assert.Contains("2 bills", Assert.Single(Sync().A));
        Assert.Equal(new[] { x, y }.Order(), a.Floor().Where(t => t.Bill != null).Select(t => t.Bill!.Id).Order());
        b.ChangeLine(b.Bill(y).Lines[0], -1);
        b.Cancel(y, "");
        Sync();
        Assert.Equal(x, Assert.Single(a.Floor(), t => t.Bill != null).Bill!.Id);
    }

    [Fact] public void TheNewestChangeWins()
    {
        a.SetRate(Game.Pool, 70);
        now = now.AddMinutes(1);
        b.SetRate(Game.Pool, 80);
        b.BusinessName = "New name";
        b.RemoveStaff(b.Staff().First(s => s.Name == "Staff 1").Id);
        Sync();
        Assert.Equal((80, "New name", 3), (a.Boards().Last().Rate, a.BusinessName, a.Staff().Count));
    }

    [Fact] public void AChangeMadeAfterSeeingAnotherWinsEvenIfTheClockIsBehind()
    {
        var id = a.StartBill(Id(a, "Snooker 1"));
        now = now.AddMinutes(1);
        a.SetPlayers(id, 3);
        Sync();
        now = now.AddMinutes(-1);
        b.SetPlayers(id, 5);
        Sync();
        Assert.Equal(5, a.Bill(id).Bill.Players);
    }

    [Fact] public void ReopeningAndCancellingReachTheOtherDevice()
    {
        var (x, y) = (a.StartBill(null), a.StartBill(null));
        foreach (var id in new[] { x, y }) { a.AddItem(id, Item(a)); a.Pay(id, 0, "", (Method.Cash, 60)); }
        Sync();
        a.Reopen(x, "mistake");
        a.Cancel(y, "mistake");
        Sync();
        Assert.Equal((BillStatus.Open, BillStatus.Cancelled, 0, -1), (b.Bill(x).Bill.Status, b.Bill(y).Bill.Status, b.TodayTakings().Collected, Stock(b)));
    }

    [Fact] public void PaidBeatsCancelledAndBothAreTold()
    {
        var id = a.StartBill(null);
        a.AddItem(id, Item(a));
        Sync();
        b.Pay(id, 0, "", (Method.Cash, 60));
        now = now.AddMinutes(1);
        a.Cancel(id, "left");
        var check = Sync();
        Assert.Contains("counts as paid", Assert.Single(check.A));
        Assert.Contains("counts as paid", Assert.Single(check.B));
        Assert.Equal((BillStatus.Paid, 60), (a.Bill(id).Bill.Status, a.TodayTakings().Collected));
    }

    [Fact] public void CancellingOnBothPutsStockBackOnce()
    {
        var id = a.StartBill(null);
        a.AddItem(id, Item(a));
        Sync();
        a.Cancel(id, "x");
        b.Cancel(id, "x");
        Sync();
        Assert.Equal(0, Stock(a));
    }

    [Fact] public void AClosedDayStaysClosed()
    {
        var id = a.StartBill(Id(a, "Snooker 1"));
        a.Pay(id, 0, "", (Method.Cash, 100));
        Sync();
        a.CloseDay(0, new Dictionary<Method, int> { [Method.Cash] = 100 }, "");
        b.Reopen(id, "late");
        b.AddExpense("Cleaning", "", Method.Cash, 20);
        Sync();
        Assert.Equal((BillStatus.Paid, 0, 0), (b.Bill(id).Bill.Status, b.Bill(id).Unpaid, b.Today().Bills));
        Assert.Equal(20, Assert.Single(a.Today().Expenses).Amount); // for the next close
        Fails("final", () => b.Reopen(id, "late"));
    }

    [Fact] public void ClosingOnBothIsPointedOut()
    {
        a.Pay(a.StartBill(Id(a, "Snooker 1")), 0, "", (Method.Cash, 100));
        Sync();
        var count = new Dictionary<Method, int> { [Method.Cash] = 100 };
        a.CloseDay(0, count, "");
        b.CloseDay(0, count, "");
        Assert.Contains(Sync().A, c => c.Contains("closed on two devices"));
    }

    [Fact] public void OneAdminAlwaysStaysAndARemovedPersonIsLoggedOut()
    {
        a.SaveStaff(a.Staff().First(s => s.Name == "Owner 2"), "2222");
        Sync();
        b.Login(b.Staff().First(s => s.Name == "Owner 2").Id, "2222");
        a.RemoveStaff(a.Staff().First(s => s.Name == "Owner 2").Id);
        now = now.AddMinutes(1);
        b.RemoveStaff(b.Staff().First(s => s.Name == "Owner 1").Id);
        Sync();
        Assert.Null(b.Me);
        Assert.NotNull(a.Me); // removed last, so Owner 1 is the one who stays
        Assert.Single(a.Staff(), s => s.IsAdmin && s.PinHash != "");
    }

    [Fact] public void WrongPinsStayOnTheirOwnDevice()
    {
        var id = a.Staff()[0].Id;
        for (var i = 0; i < 5; i++) Fails("Wrong", () => a.Login(id, "0000"));
        Sync();
        b.Login(id, "1111");
        Fails("Wait", () => a.Login(id, "1111"));
    }

    [Fact] public void OnlyChangesAreSent()
    {
        var mark = a.Mark();
        Assert.Null(a.ChangesSince(mark));
        var id = a.StartBill(Id(a, "Snooker 1"));
        var s = a.ChangesSince(mark)!;
        Assert.Equal((1, 1, 0, 0), (s.Bills.Count, s.Lines.Count, s.Boards.Count, s.Settings.Count));
        b.Merge(s, "PC", false);
        mark = a.Mark();
        a.Pay(id, 0, "", (Method.Cash, 100));
        a.CloseDay(0, new Dictionary<Method, int> { [Method.Cash] = 100 }, ""); // changes rows without Save
        b.Merge(a.ChangesSince(mark)!, "PC", false);
        Same();
        Assert.Equal(0, b.Today().Bills);
    }

    [Fact] public void ClearingLeavesTheHall()
    {
        a.StartBill(Id(a, "Snooker 1"));
        Sync();
        byte[] session = [1, 2, 3];
        Assert.Equal(a.Proof(session, true), b.Proof(session, true));
        Assert.NotEqual(a.Proof(session, true), a.Proof(session, false));
        a.ClearRecords();
        Assert.NotEqual(a.Proof(session, true), b.Proof(session, true));
        Assert.Null(a.LastSync);
    }

}

public class RandomTests : TwoDevices
{
    public RandomTests() => Join(a, b);

    [Fact] public void RandomWorkOnThreeDevicesEndsTheSame()
    {
        using var c = New("c");
        Join(a, c);
        Hall[] halls = [a, b, c];
        var r = new Random(147);
        for (var i = 0; i < 400; i++)
        {
            var h = halls[r.Next(3)];
            now = now.AddSeconds(r.Next(3) * 20);
            var open = h.Floor().Where(t => t.Bill != null).Select(t => t.Bill!.Id).ToList();
            var bill = open.Count > 0 ? open[r.Next(open.Count)] : null;
            var paid = h.Bills().Where(x => x.Bill.Status == BillStatus.Paid).Select(x => x.Bill.Id).FirstOrDefault();
            try
            {
                switch (r.Next(12))
                {
                    case 0 or 1: h.StartBill(h.Boards()[r.Next(7)].Id); break;
                    case 2 or 3 when bill != null: h.AddFrame(bill); break;
                    case 4 or 5 when bill != null: h.AddItem(bill, h.Items()[r.Next(7)].Item.Id); break;
                    case 6 when bill != null && h.Bill(bill).Lines is [var l, ..]: h.ChangeLine(l, -1); break;
                    case 7 when bill != null: h.Pay(bill, 0, "", (Method.Cash, h.Bill(bill).Total)); break;
                    case 8 when bill != null: h.Cancel(bill, "x"); break;
                    case 9 when paid != null: h.Reopen(paid, "x"); break;
                    case 10 when bill != null: h.MoveBill(bill, h.Boards()[r.Next(7)].Id); break;
                    case 11: Pair(halls[r.Next(3)], halls[r.Next(3)]); break;
                }
            }
            catch (HallException) { }
        }
        for (var i = 0; i < 3; i++) { Pair(a, b); Pair(b, c); Pair(a, c); }
        Same();
        Assert.Equal(a.Snapshot().Bills.Count, c.Snapshot().Bills.Count);
        Assert.False(c.Merge(a.Snapshot(), "PC").Changed);
        // The money always belongs to a paid bill.
        Assert.All(a.Bills(take: 1000), x => Assert.Equal(x.Bill.Status == BillStatus.Paid, x.Payments.Count > 0));

        static void Pair(Hall x, Hall y)
        {
            if (x == y) return;
            var (fx, fy) = (x.Snapshot(), y.Snapshot());
            x.Merge(fy, "Y", false);
            y.Merge(fx, "X", false);
        }
    }
}

/// <summary>Real connections over this computer's own network.</summary>
public class LinkTests : TwoDevices
{
    class Person(bool yes = true, bool? gives = true) : ISyncUi
    {
        public string Code = "";
        public int Asked;
        public Task<bool?> ChooseGiver(string peer) => Task.FromResult(gives);
        public Task<bool> Allow(string peer, string code, string what) { Code = code; Asked++; return Task.FromResult(yes); }
    }

    static async Task<(SyncLink Asker, SyncLink Other)> Call()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var other = Task.Run(async () => await SyncLink.Accept(await listener.AcceptTcpClientAsync(), "PC"));
        var asker = await SyncLink.Connect((IPEndPoint)listener.LocalEndpoint, "Phone");
        return (asker, await other);
    }

    static async Task<string> Message(Task<string> run) { try { return await run; } catch (HallException e) { return e.Message; } }

    static async Task<(string Asker, string Other)> Run(Hall asks, Hall other, Person p, Person q, Rules? rules = null, bool again = false)
    {
        var (x, y) = await Call();
        using (x) using (y)
        {
            var (one, two) = (Message(x.Run(asks, p, new(true), again)), Message(y.Run(other, q, rules ?? new(true))));
            return (await one, await two);
        }
    }

    [Fact] public async Task ANewPhoneCopiesThenSyncs()
    {
        var id = a.StartBill(Id(a, "Snooker 1"));
        Person p = new(), q = new();
        var said = await Run(b, a, p, q);
        Assert.Equal(("This device now has everything from PC. Log in with the PIN you use there.", "Phone now has everything."), said);
        Assert.Matches("^[0-9]{3}\u00A0[0-9]{3}$", p.Code);
        Assert.Equal(p.Code, q.Code);
        b.Login(b.Staff()[0].Id, "1111");
        b.AddFrame(id);
        a.AddFrame(id);
        q = new();
        Assert.Equal(("Synced with PC.", "Synced with Phone."), await Run(b, a, new(), q));
        Assert.Equal((1, ""), (q.Asked, q.Code));
        Assert.Equal((3, 3), (a.Bill(id).Frames, b.Bill(id).Frames));
        Same();
    }

    [Fact] public async Task RefusalsChangeNothing()
    {
        Assert.Contains("on this device too", (await Run(b, a, new(), new(), new(false))).Asker);
        Assert.Equal(("PC said no.", "Stopped. Nothing was changed."), await Run(b, a, new(), new(yes: false)));
        Assert.True(b.IsNew);
        a.Logout();
        Assert.Contains("an owner must be logged in", (await Run(b, a, new(), new())).Asker);
        a.Login(a.Staff()[0].Id, "1111");
        Join(a, b);
        a.Logout();
        Assert.Contains("Log in on this device first", (await Run(b, a, new(), new())).Asker);
        Assert.Contains("busy", (await Run(b, a, new(), new(), new(true, "It is busy."))).Asker);
        // A lost connection comes back without asking, but only if the other side remembers it.
        var q = new Person();
        Assert.Contains("Tap Sync", (await Run(b, a, new(), q, new(true), again: true)).Asker);
        Assert.Equal("Connected to PC.", (await Run(b, a, new(), q, new(true, "", id => id == b.DeviceId), again: true)).Asker);
        Assert.Equal(0, q.Asked);
        a.Login(a.Staff()[0].Id, "1111");
        a.ClearRecords();
        Assert.Contains("Tap Sync", (await Run(b, a, new(), q, new(true, "", _ => true), again: true)).Asker);
    }

    [Fact] public async Task TwoHallsCanChooseWhoseRecordsStay()
    {
        b.Login(b.Staff()[0].Id, "5555");
        b.SetUp("Old hall", (Game.Pool, 1, 60));
        await Run(b, a, new(gives: false), new());
        Assert.Equal((7, "Test Hall"), (b.Boards().Count, b.BusinessName));
        Assert.True(File.Exists(Path.Combine(folder, "b.db.before-restore")));
    }

    [Fact] public async Task ATamperedMessageIsRefused()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var middle = new TcpListener(IPAddress.Loopback, 0);
        middle.Start();
        var other = Task.Run(async () => { using var y = await SyncLink.Accept(await listener.AcceptTcpClientAsync(), "PC"); await y.Run(a, new Person(), new(true)); });
        _ = Task.Run(async () =>
        {
            using var left = await middle.AcceptTcpClientAsync();
            using var right = new TcpClient();
            await right.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
            _ = right.GetStream().CopyToAsync(left.GetStream());
            var (buffer, passed) = (new byte[4096], 0);
            while (await left.GetStream().ReadAsync(buffer) is > 0 and var n)
            {
                if (passed > 150) buffer[n - 1] ^= 1; // after the keys
                passed += n;
                await right.GetStream().WriteAsync(buffer.AsMemory(0, n));
            }
        });
        using var x = await SyncLink.Connect((IPEndPoint)middle.LocalEndpoint, "Phone");
        var asker = x.Run(b, new Person(), new(true));
        await Assert.ThrowsAnyAsync<Exception>(() => other);
        x.Dispose();
        await Assert.ThrowsAnyAsync<Exception>(() => asker);
        Assert.True(b.IsNew);
    }

    [Fact] public void ConnectedDevicesShareChangesUntilOneLeaves() => OneThread.Run(async () =>
    {
        Join(a, b);
        var (x, y) = await Call();
        var (leave, check, seen) = (false, new List<string>(), 0);
        var one = x.StayConnected(b, b.Mark(), m => { check.AddRange(m.Check); if (m.Changed) seen++; }, () => leave);
        var two = y.StayConnected(a, a.Mark(), _ => { }, () => false);
        var id = a.StartBill(Id(a, "Snooker 1"));
        await Until(() => b.Floor().Any(t => t.Bill != null));
        b.AddFrame(id);
        await Until(() => a.Bill(id).Frames == 2);
        // At the same moment, before either hears of it.
        a.Pay(id, 0, "", (Method.Cash, 200));
        b.Pay(id, 0, "", (Method.eSewa, 200));
        await Until(() => a.Bill(id).Payments.Count == 1 && b.Bill(id).Payments.Count == 1 && a.Bill(id).Payments[0].Id == b.Bill(id).Payments[0].Id);
        b.Logout(); // still up to date on the login screen
        a.Pay(a.StartBill(Id(a, "Pool 1")), 0, "", (Method.Cash, 60));
        await Until(() => b.Bills().Count == 2);
        await Task.Delay(2500); // long enough for any echo to stop
        var quiet = seen;
        await Task.Delay(2500);
        Assert.Equal(quiet, seen);
        Assert.Single(check);
        leave = true;
        await Task.WhenAll(one, two).WaitAsync(TimeSpan.FromSeconds(5));
        Same();
        x.Dispose(); y.Dispose();
    });

    [Fact] public void ALostConnectionPicksUpWhereItStopped() => OneThread.Run(async () =>
    {
        Join(a, b);
        var (x, y) = await Call();
        var one = x.StayConnected(b, b.Mark(), _ => { }, () => false);
        var two = y.StayConnected(a, a.Mark(), _ => { }, () => false);
        var id = a.StartBill(Id(a, "Snooker 1"));
        await Until(() => b.Floor().Any(t => t.Bill != null));
        a.AddFrame(id);
        b.AddFrame(id);
        x.Dispose(); // the Wi-Fi drops
        await Assert.ThrowsAnyAsync<Exception>(() => one.WaitAsync(TimeSpan.FromSeconds(5)));
        await Assert.ThrowsAnyAsync<Exception>(() => two.WaitAsync(TimeSpan.FromSeconds(5)));
        b.AddFrame(id);
        var (x2, y2) = await Call();
        var leave = false;
        one = x2.StayConnected(b, x.Sure, _ => { }, () => leave);
        two = y2.StayConnected(a, y.Sure, _ => { }, () => false);
        await Until(() => a.Bill(id).Frames == 4 && b.Bill(id).Frames == 4);
        leave = true;
        await Task.WhenAll(one, two).WaitAsync(TimeSpan.FromSeconds(5));
        x2.Dispose(); y.Dispose(); y2.Dispose();
    });

    static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 100; i++) { if (done()) return; await Task.Delay(100); }
        Assert.Fail("Still waiting after 10 seconds.");
    }

    // Runs everything on one thread, as the app does.
    class OneThread : SynchronizationContext
    {
        readonly BlockingCollection<Action> work = [];
        public override void Post(SendOrPostCallback d, object? state) { if (!work.IsAddingCompleted) work.Add(() => d(state)); }
        public static void Run(Func<Task> test)
        {
            var (me, old) = (new OneThread(), Current);
            SetSynchronizationContext(me);
            try
            {
                var task = test();
                task.ContinueWith(_ => me.work.CompleteAdding(), TaskScheduler.Default);
                foreach (var w in me.work.GetConsumingEnumerable()) w();
                task.GetAwaiter().GetResult();
            }
            finally { SetSynchronizationContext(old); }
        }
    }
}

public class NearbyTests
{
    [Fact] public void AddressesAreRead()
    {
        Assert.Equal("192.168.1.20:14714", $"{Nearby.ReadAddress(" 192.168.1.20 ")}");
        Assert.Equal("192.168.1.20:5000", $"{Nearby.ReadAddress("192.168.1.20:5000")}");
        foreach (var bad in new[] { "", "5", "hello", "192.168.1", "192.168.1.900", "::1" }) Assert.Null(Nearby.ReadAddress(bad));
    }

    [Fact] public void TheErrorLogStaysSmallAndShowsTheNewestFirst()
    {
        var file = Path.GetTempFileName();
        var log = new ErrorLog(file);
        for (var i = 0; i < 300; i++) log.Add($"Step {i}", new string('x', 2000));
        Assert.True(new FileInfo(file).Length < 210_000);
        Assert.Contains("Step 299", log.Read()[0]);
        log.Clear();
        Assert.Empty(log.Read());
    }
}
