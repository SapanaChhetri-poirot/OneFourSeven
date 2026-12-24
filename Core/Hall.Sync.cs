using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnookerHouse.Core;

/// <summary>Records to send to another device: all of them, or only what changed.</summary>
public record Snapshot(List<Board> Boards, List<Bill> Bills, List<BillLine> Lines, List<Payment> Payments, List<Customer> Customers, List<Item> Items,
    List<StockMove> Moves, List<Expense> Expenses, List<DayClose> Closes, List<DayCount> Counts, List<Staff> Staff, List<ChangeLog> Log, List<Setting> Settings)
{
    public bool IsEmpty() => Boards.Count + Bills.Count + Lines.Count + Payments.Count + Customers.Count + Items.Count + Moves.Count
        + Expenses.Count + Closes.Count + Counts.Count + Staff.Count + Log.Count + Settings.Count == 0;
}

/// <summary>Check holds what a person should look at.</summary>
public record Merged(List<string> Check, bool Changed);

// Written out by the compiler, so it also works in the smaller Android build.
[JsonSourceGenerationOptions(IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(Snapshot))]
[JsonSerializable(typeof(Hello))]
[JsonSerializable(typeof(Plan))]
[JsonSerializable(typeof(Answer))]
[JsonSerializable(typeof(Copy))]
[JsonSerializable(typeof(Live))]
[JsonSerializable(typeof(Announce))]
partial class Json : JsonSerializerContext;

// Two devices belong to the same hall when they have the same secret "hall" id. It is never sent.
public partial class Hall
{
    /// <summary>Raise when synced records change, so old and new apps don't mix.</summary>
    public const int SyncVersion = 1;

    /// <summary>Goes up when all the records are replaced or cleared. Connections made before that must end.</summary>
    public int Generation { get; private set; }

    string? Get(string key) => db.Find<Setting>(key)?.Value;
    void Put(string key, string value) => db.InsertOrReplace(new Setting { Key = key, Value = value, UpdatedAt = Later(db.Find<Setting>(key)?.UpdatedAt ?? default) });

    string GetOrMake(string key)
    {
        if (Get(key) is { Length: > 0 } old) return old;
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        Put(key, id);
        return id;
    }

    public string DeviceId => GetOrMake("me");
    string Letter => Get("letter") ?? ""; // the first device has none

    /// <summary>Null if this device has never synced.</summary>
    public (DateTime At, string With)? LastSync =>
        Get("synced")?.Split('|', 2) is [var at, var with] && long.TryParse(at, out var ticks) ? (new DateTime(ticks, DateTimeKind.Utc), with) : null;

    public void Synced(string with, DateTime? at = null) => Put("synced", $"{(at ?? Now).Ticks}|{with}");

    // Settings that belong to this device or are secret stay here. The rest are shared.
    const string DeviceKey = "device:";
    static bool IsShared(Setting s) => s.Key == "name" || s.Key.StartsWith(DeviceKey);

    /// <summary>Proves this device belongs to the hall, without sending the secret.</summary>
    public byte[] Proof(byte[] session, bool asking)
    {
        byte[] text = [.. session, (byte)(asking ? 1 : 0)];
        return HMACSHA256.HashData(Encoding.UTF8.GetBytes(GetOrMake("hall")), text);
    }

    // ---- The first copy ----

    /// <summary>Gives a new device everything. It joins this hall and gets its own letter for bill numbers.</summary>
    public Copy GiveCopy(string deviceId, string deviceName)
    {
        RequireAdmin();
        GetOrMake("hall");
        // The value is the letter, then the name. A device that joins again keeps its letter.
        var devices = db.Table<Setting>().ToList().Where(s => s.Key.StartsWith(DeviceKey)).ToDictionary(s => s.Key, s => s.Value[0]);
        if (!devices.TryGetValue(DeviceKey + deviceId, out var letter)) letter = (char)(devices.Values.Append('A').Max() + 1);
        if (letter > 'Z') throw new HallException("Too many devices have joined.");
        Put(DeviceKey + deviceId, letter + deviceName);
        Synced(deviceName);
        Log($"{deviceName} joined and copied everything");
        var file = path + ".copy";
        Backup(file);
        try { return new($"{letter}", File.ReadAllBytes(file)); }
        finally { File.Delete(file); }
    }

    /// <summary>Replaces everything here with another device's records. What was here is saved first.</summary>
    public void TakeCopy(Copy copy, string fromName)
    {
        if (!IsNew) RequireAdmin();
        var file = path + ".copy";
        File.WriteAllBytes(file, copy.Database);
        try { Replace(file); }
        finally { File.Delete(file); }
        Put("letter", copy.Letter);
        Synced(fromName);
    }

    // ---- What to send ----

    public Snapshot Snapshot()
    {
        List<T> All<T>() where T : new() => db.Table<T>().ToList();
        return new(All<Board>(), All<Bill>(), All<BillLine>(), All<Payment>(), All<Customer>(), All<Item>(), All<StockMove>(), All<Expense>(),
            All<DayClose>(), All<DayCount>(), All<Staff>(), All<ChangeLog>(), All<Setting>().Where(IsShared).ToList());
    }

    int watching = -1;

    /// <summary>Starts noting which records change, and returns the place in that list.</summary>
    public long Mark()
    {
        if (watching != Generation)
        {
            // Temporary: SQLite forgets all of this when the app closes.
            db.ExecuteScalar<string>("PRAGMA temp_store = MEMORY");
            db.Execute("CREATE TEMP TABLE IF NOT EXISTS Touched (Seq INTEGER PRIMARY KEY AUTOINCREMENT, Kind TEXT, Id TEXT, UNIQUE (Kind, Id))");
            foreach (var t in Tables)
                foreach (var how in new[] { "INSERT", "UPDATE" })
                    db.Execute($"CREATE TEMP TRIGGER IF NOT EXISTS {how}{t.Name} AFTER {how} ON main.{t.Name} BEGIN INSERT OR REPLACE INTO Touched (Kind, Id) VALUES ('{t.Name}', NEW.{(t == typeof(Setting) ? "Key" : "Id")}); END");
            watching = Generation;
        }
        return db.ExecuteScalar<long>("SELECT ifnull(max(Seq), 0) FROM Touched");
    }

    class Touch { public string Kind { get; set; } = ""; public string Id { get; set; } = ""; }

    /// <summary>What changed since a mark. Null if nothing did.</summary>
    public Snapshot? ChangesSince(long mark)
    {
        if (Mark() == mark) return null;
        var ids = db.Query<Touch>("SELECT Kind, Id FROM Touched WHERE Seq > ?", mark).ToLookup(t => t.Kind, t => t.Id);
        List<T> Changed<T>() where T : class, new() => ids[typeof(T).Name].Select(id => db.Find<T>(id)).OfType<T>().ToList();
        Snapshot s = new(Changed<Board>(), Changed<Bill>(), Changed<BillLine>(), Changed<Payment>(), Changed<Customer>(), Changed<Item>(), Changed<StockMove>(), Changed<Expense>(),
            Changed<DayClose>(), Changed<DayCount>(), Changed<Staff>(), Changed<ChangeLog>(), Changed<Setting>().Where(IsShared).ToList());
        return s.IsEmpty() ? null : s;
    }

    // ---- Joining the records ----

    /// <summary>
    /// Joins another device's records with these. Both devices end up the same, whoever goes first.
    /// Only writes what is different, so two connected devices don't send the same thing back and forth.
    /// </summary>
    public Merged Merge(Snapshot s, string fromName, bool backup = true)
    {
        if (backup) Backup(path + ".before-sync");
        var check = new List<string>();
        var changed = false;
        db.RunInTransaction(() =>
        {
            var before = new Dictionary<string, string?>(); // the bills this changes, and what was wrong with each
            void Write(object r)
            {
                var bill = r switch { Bill b => b.Id, BillLine l => l.BillId, Payment p => p.BillId, _ => null };
                if (bill != null && !before.ContainsKey(bill)) before[bill] = Trouble(bill);
                db.InsertOrReplace(r);
                changed = true;
            }
            void Join<T>(List<T> theirs, Func<T, T, T> best) where T : Record, new()
            {
                var mine = Finder<T>(theirs.Count);
                foreach (var t in theirs)
                    if (mine(t.Id) is not { } m) Write(t);
                    else if (Text(m) is var old && Text(t) != old && best(t, m) is var b && Text(b) != old) Write(b);
            }
            T Newest<T>(T t, T m) where T : Record => IsNewer(t, m) ? t : m;

            var knownLog = Finder<ChangeLog>(s.Log.Count);
            check.AddRange(s.Log.Where(l => l.Id.StartsWith(Twice) && knownLog(l.Id) == null).Select(l => $"{l.What}."));
            Join(s.Boards, Newest);
            Join(s.Customers, Newest);
            Join(s.Items, Newest);
            Join(s.Moves, Newest);
            Join(s.Log, Newest);
            Join(s.Closes, Newest);
            Join(s.Counts, Newest);
            Join(s.Staff, (t, m) =>
            {
                (t.WrongPins, t.LockedUntil) = (m.WrongPins, m.LockedUntil); // each device counts wrong PINs itself
                return Newest(t, m);
            });
            foreach (var t in s.Settings.Where(IsShared))
                if (db.Find<Setting>(t.Key) is not { } m || (t.UpdatedAt, t.Value).CompareTo((m.UpdatedAt, m.Value)) > 0) Write(t);

            var closedTwice = false;
            string? Closed(string? a, string? b)
            {
                if (a != null && b != null && a != b) closedTwice = true;
                return a == null ? b : b == null || string.CompareOrdinal(a, b) < 0 ? a : b;
            }

            Join(s.Lines, Newest); // each line is only ever changed by one device
            Join(s.Expenses, (t, m) => { t.DayCloseId = m.DayCloseId = Closed(t.DayCloseId, m.DayCloseId); return Newest(t, m); });
            Join(s.Payments, (t, m) =>
            {
                t.DayCloseId = m.DayCloseId = Closed(t.DayCloseId, m.DayCloseId);
                t.Void = m.Void = t.Void || m.Void;
                return Newest(t, m);
            });
            Join(s.Bills, (t, m) =>
            {
                var (close, best) = (Closed(t.DayCloseId, m.DayCloseId), IsBetter(t, m) ? t : m);
                if (t.Round == m.Round && (t.Status, m.Status) is (BillStatus.Paid, BillStatus.Cancelled) or (BillStatus.Cancelled, BillStatus.Paid))
                    check.Add($"Bill {t.Number} was cancelled on one device and paid on another. It counts as paid. Count its items in Stock again.");
                return CopyWith(best, close);
            });
            if (closedTwice) check.Add("The day was closed on two devices. Look at both in the export.");
            foreach (var id in before.Keys.ToList()) KeepOnePayment(id, check, Write);
            if (s.Staff.Count > 0) KeepAnAdmin();
            check.AddRange(before.Select(b => (Now: Trouble(b.Key), Before: b.Value)).Where(t => t.Now != null && t.Now != t.Before).Select(t => t.Now!).Distinct());
            Synced(fromName);
        });
        if (Me != null) Me = db.Find<Staff>(Me.Id) is { Active: true } me ? me : null; // someone may have been removed on the other device
        return new(check, changed);
    }

    // Reads the whole table only when there is a lot to compare.
    Func<string, T?> Finder<T>(int count) where T : Record, new()
    {
        if (count < 200) return id => db.Find<T>(id);
        var all = db.Table<T>().ToDictionary(r => r.Id);
        return id => all.GetValueOrDefault(id);
    }

    /// <summary>Leaves out records that are the same on both devices. Slow with years of records, so run it in the background.</summary>
    public static Snapshot Different(Snapshot theirs, Snapshot mine)
    {
        static List<T> Pick<T>(List<T> theirs, List<T> mine) where T : Record
        {
            var known = mine.ToDictionary(r => r.Id);
            return theirs.Where(t => !known.TryGetValue(t.Id, out var m) || Text(t) != Text(m)).ToList();
        }
        return new(Pick(theirs.Boards, mine.Boards), Pick(theirs.Bills, mine.Bills), Pick(theirs.Lines, mine.Lines), Pick(theirs.Payments, mine.Payments),
            Pick(theirs.Customers, mine.Customers), Pick(theirs.Items, mine.Items), Pick(theirs.Moves, mine.Moves), Pick(theirs.Expenses, mine.Expenses),
            Pick(theirs.Closes, mine.Closes), Pick(theirs.Counts, mine.Counts), Pick(theirs.Staff, mine.Staff), Pick(theirs.Log, mine.Log), theirs.Settings);
    }

    static string Text(Record r) => JsonSerializer.Serialize(r, r.GetType(), Json.Default);

    // The same answer on both devices, even for changes made at the very same moment.
    static bool IsNewer(Record t, Record m) => t.UpdatedAt != m.UpdatedAt ? t.UpdatedAt > m.UpdatedAt : string.CompareOrdinal(Text(t), Text(m)) > 0;

    static Bill CopyWith(Bill b, string? close)
    {
        if (b.DayCloseId == close) return b;
        var copy = JsonSerializer.Deserialize(JsonSerializer.SerializeToUtf8Bytes(b, Json.Default.Bill), Json.Default.Bill)!;
        copy.DayCloseId = close;
        return copy;
    }

    // A closed day is final. Then a bill opened again beats the old one, then paid beats cancelled beats open, then the newest.
    static bool IsBetter(Bill t, Bill m)
    {
        static (bool, int, int) Rank(Bill b) => (b.DayCloseId != null, b.Round, b.Status switch { BillStatus.Paid => 2, BillStatus.Cancelled => 1, _ => 0 });
        return Rank(t) != Rank(m) ? Rank(t).CompareTo(Rank(m)) > 0 : IsNewer(t, m);
    }

    // What a person should know about a bill after a sync.
    string? Trouble(string billId)
    {
        if (db.Find<Bill>(billId) is not { } b) return null;
        if (b.Status == BillStatus.Paid && Bill(billId).Unpaid is var unpaid and not 0)
            return $"Bill {b.Number} was changed after it was paid. {(unpaid > 0 ? $"Rs {unpaid} is still to pay" : $"Rs {-unpaid} too much was paid")}.";
        return b.Status == BillStatus.Open && b.BoardId != null && db.Table<Bill>().Count(o => o.BoardId == b.BoardId && o.Status == BillStatus.Open) is > 1 and var n
            ? $"{b.Place} was started on two devices, so it has {n} bills." : null;
    }

    const string Twice = "twice-";

    // Only the payment the bill points to counts, so two devices can't both be paid for one bill.
    void KeepOnePayment(string billId, List<string> check, Action<object> write)
    {
        if (db.Find<Bill>(billId) is not { } b) return;
        foreach (var p in db.Table<Payment>().Where(p => p.BillId == billId).ToList())
        {
            var counts = b.Status == BillStatus.Paid && b.PayKey == p.PayKey && !(p.PayKey == null && p.Void); // payments from version 1.3 have no key
            if (counts != p.Void) continue;
            p.Void = !counts;
            write(p);
            if (counts || b.Status != BillStatus.Paid) continue;
            var what = $"Bill {b.Number}: a second payment of Rs {p.Amount} by {p.Method}, taken by {p.By}, was not counted";
            if (db.Find<ChangeLog>(Twice + p.Id) != null) continue;
            check.Add($"{what}.");
            write(new ChangeLog { Id = Twice + p.Id, At = p.At, By = p.By, What = what, UpdatedAt = p.UpdatedAt }); // the same on both devices
        }
    }

    // Two devices may each remove the other's last admin.
    void KeepAnAdmin()
    {
        var staff = db.Table<Staff>().Where(s => s.PinHash != "").ToList();
        if (staff.Count == 0 || staff.Any(s => s.IsAdmin && s.Active)) return;
        var s = staff.OrderByDescending(s => s.UpdatedAt).ThenBy(s => s.Id).First();
        (s.IsAdmin, s.Active) = (true, true);
        db.Update(s);
    }
}
