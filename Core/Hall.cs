using System.Security.Cryptography;
using SQLite;

namespace SnookerHouse.Core;

/// <summary>Every rule of the business. Screens call this and never touch the database.</summary>
public sealed partial class Hall : IDisposable
{
    const int Version = 1;
    static readonly Type[] Tables =
    [
        typeof(Board), typeof(Bill), typeof(BillLine), typeof(Payment), typeof(Customer), typeof(Item), typeof(StockMove),
        typeof(Expense), typeof(DayClose), typeof(DayCount), typeof(Staff), typeof(ChangeLog), typeof(Setting),
    ];

    readonly string path;
    readonly Func<DateTime> clock;
    SQLiteConnection db;

    public Hall(string path, Func<DateTime>? clock = null)
    {
        this.path = path;
        this.clock = clock ?? (() => DateTime.UtcNow);
        db = Open();
    }

    DateTime Now => clock();
    public Staff? Me { get; private set; }
    public bool IsAdmin => Me?.IsAdmin == true;

    public string BusinessName
    {
        get => db.Find<Setting>("name")?.Value ?? "One Four Seven";
        set { RequireAdmin(); Put("name", Need(value, "a business name")); }
    }

    SQLiteConnection Open()
    {
        var c = new SQLiteConnection(path);
        foreach (var t in Tables) c.CreateTable(t);
        if (c.ExecuteScalar<int>("PRAGMA user_version") == 0)
        {
            c.RunInTransaction(() => Seed(c));
            c.Execute($"PRAGMA user_version = {Version}");
        }
        return c;
    }

    // Dummy items and staff. Change them in Stock and Settings. Boards come from the setup screen.
    void Seed(SQLiteConnection c)
    {
        (string, string, int, int)[] items =
        [
            ("Coke 250ml", "Drinks", 60, 45), ("Water 1L", "Drinks", 30, 18), ("Red Bull", "Drinks", 180, 140),
            ("Milk tea", "Drinks", 30, 12), ("Wai Wai (cup)", "Snacks", 60, 40), ("Chips", "Snacks", 50, 38), ("Chalk", "Other", 25, 12),
        ];
        c.InsertAll(items.Select(i => new Item { Name = i.Item1, Category = i.Item2, Price = i.Item3, Cost = i.Item4, LowAt = 5, UpdatedAt = Now }));
        c.InsertAll(new[] { "Owner 1", "Owner 2", "Owner 3", "Staff 1" }.Select(n => new Staff { Name = n, IsAdmin = n != "Staff 1", UpdatedAt = Now }));
    }

    // ---- Staff and PINs ----

    public List<Staff> Staff() => db.Table<Staff>().Where(s => s.Active).ToList().OrderByDescending(s => s.IsAdmin).ThenBy(s => s.Name).ToList();

    /// <summary>True on a new device, when the first owner chooses their own PIN.</summary>
    public bool IsNew => db.Table<Staff>().Count(s => s.PinHash != "") == 0;

    public void Login(string staffId, string pin)
    {
        var s = db.Get<Staff>(staffId);
        if (IsNew)
        {
            if (!s.IsAdmin) throw new HallException("An owner must log in first and choose a PIN.");
            SetPin(s, pin);
        }
        if (s.PinHash == "") throw new HallException("No PIN yet. An owner can set it in Settings.");
        if (s.LockedUntil > Now) throw new HallException($"Too many tries. Wait {Math.Ceiling((s.LockedUntil - Now).TotalSeconds)} seconds.");
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(s.PinHash), Hash(pin, s.Salt)))
        {
            if (++s.WrongPins >= 5) (s.WrongPins, s.LockedUntil) = (0, Now.AddSeconds(30));
            db.Update(s); // not Save: logging in must not look like a newer version to other devices
            throw new HallException("Wrong PIN.");
        }
        s.WrongPins = 0;
        db.Update(s);
        Me = s;
    }

    public void Logout() => Me = null;

    /// <summary>Adds or changes a staff member. An empty PIN keeps the old one.</summary>
    public void SaveStaff(Staff s, string newPin = "")
    {
        RequireAdmin();
        s.Name = Need(s.Name, "a name");
        if (!(s.IsAdmin && s.Active) && !db.Table<Staff>().Any(o => o.Id != s.Id && o.IsAdmin && o.Active && o.PinHash != ""))
            throw new HallException("At least one admin with a PIN must stay.");
        if (newPin != "") SetPin(s, newPin);
        Save(s);
        Log($"Staff saved: {s.Name} ({(s.IsAdmin ? "admin" : "staff")}{(s.Active ? "" : ", removed")}{(newPin == "" ? "" : ", new PIN")})");
        if (s.Id == Me!.Id) Me = s.Active ? s : null;
    }

    public void RemoveStaff(string id)
    {
        if (id == RequireLogin().Id) throw new HallException("You can't remove yourself. Another admin can do it.");
        var s = db.Get<Staff>(id);
        s.Active = false;
        SaveStaff(s);
    }

    void SetPin(Staff s, string pin)
    {
        if (pin.Length != 4 || !pin.All(char.IsAsciiDigit)) throw new HallException("A PIN is 4 numbers.");
        s.Salt = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        s.PinHash = Convert.ToHexString(Hash(pin, s.Salt));
        (s.WrongPins, s.LockedUntil) = (0, default);
        Save(s);
    }

    static byte[] Hash(string pin, string salt) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, Convert.FromHexString(salt), 50_000, HashAlgorithmName.SHA256, 32);

    // ---- Boards ----

    public List<Board> Boards() => db.Table<Board>().Where(b => b.Active).OrderBy(b => b.Sort).ToList();

    /// <summary>True until the first owner says how many boards there are.</summary>
    public bool NeedsSetup => IsAdmin && Boards().Count == 0;

    public void SetUp(string businessName, params (Game Game, int Count, int Rate)[] boards) => db.RunInTransaction(() =>
    {
        RequireAdmin();
        if (!NeedsSetup) throw new HallException("The boards are already set up.");
        if (boards.Sum(b => b.Count) == 0) throw new HallException("Enter how many boards you have.");
        foreach (var (game, count, rate) in boards.Where(b => b.Count != 0))
        {
            if (count is < 0 or > 50) throw new HallException($"{game}: enter a number of boards from 0 to 50.");
            if (rate <= 0) throw new HallException($"{game}: enter the rate per frame.");
            for (var i = 1; i <= count; i++) SaveBoard(new Board { Name = $"{game} {i}", Game = game, Rate = rate });
        }
        BusinessName = businessName;
    });

    /// <summary>Changes the rate of every board of one game.</summary>
    public void SetRate(Game game, int rate) => db.RunInTransaction(() =>
    {
        foreach (var b in Boards().Where(b => b.Game == game && b.Rate != rate)) { b.Rate = rate; SaveBoard(b); }
    });

    public void RemoveBoard(string id)
    {
        var b = db.Get<Board>(id);
        b.Active = false;
        SaveBoard(b);
    }

    public void SaveBoard(Board b)
    {
        RequireAdmin();
        b.Name = Need(b.Name, "a board name");
        b.Nickname = (b.Nickname ?? "").Trim();
        if (b.Rate < 0) throw new HallException("The rate can't be below zero.");
        if (!b.Active && OpenBillOn(b.Id) != null) throw new HallException("This board has an open bill.");
        if (db.Find<Board>(b.Id) == null) b.Sort = db.Table<Board>().Count();
        Save(b);
        Log($"Board saved: {b.Title}, {b.Game}, Rs {b.Rate} per frame{(b.Active ? "" : ", removed")}");
    }

    // ---- Change log ----

    public List<ChangeLog> Changes(int take = 200) => db.Table<ChangeLog>().OrderByDescending(l => l.At).Take(take).ToList();

    void Log(string what) => Save(new ChangeLog { At = Now, By = Me?.Name ?? "", What = what });

    // ---- Helpers ----

    // Always later than before, even if the last change came from a device whose clock is a little ahead.
    void Save(Record r) { r.UpdatedAt = Later(r.UpdatedAt); db.InsertOrReplace(r); }
    DateTime Later(DateTime old) => Now > old ? Now : old.AddTicks(1);
    Staff RequireLogin() => Me ?? throw new HallException("Please log in.");
    void RequireAdmin() { if (!RequireLogin().IsAdmin) throw new HallException("Only an admin can do this."); }
    static string Need(string text, string what) => text.Trim() is { Length: > 0 } t ? t : throw new HallException($"Please enter {what}.");
    public void Dispose() => db.Dispose();

    public static string Many(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
}
