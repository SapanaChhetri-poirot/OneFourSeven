using System.Globalization;
using System.IO.Compression;
using System.Text;
using SQLite;

namespace SnookerHouse.Core;

public partial class Hall
{
    /// <summary>Writes every record to a zip of CSV files, which Excel can open.</summary>
    public void Export(string zipPath)
    {
        RequireAdmin();
        using var zip = new ZipArchive(File.Create(zipPath), ZipArchiveMode.Create);
        void Add<T>(string name, IEnumerable<T> rows, params (string Head, Func<T, object?> Value)[] columns)
        {
            using var w = new StreamWriter(zip.CreateEntry($"{name}.csv").Open(), new UTF8Encoding(true)); // Excel needs the BOM
            w.WriteLine(string.Join(',', columns.Select(c => c.Head)));
            foreach (var row in rows) w.WriteLine(string.Join(',', columns.Select(c => Csv(c.Value(row)))));
        }
        var customers = db.Table<Customer>().ToDictionary(c => c.Id, c => c.Name);
        var bills = db.Table<Bill>().OrderBy(b => b.OpenedAt).ToList().Select(b => Bill(b.Id)).ToList();
        var numbers = bills.ToDictionary(b => b.Bill.Id, b => b.Bill.Number);
        var items = db.Table<Item>().ToDictionary(i => i.Id, i => i.Name);
        string? Name(string? id) => id == null ? null : customers.GetValueOrDefault(id);

        Add("Bills", bills, ("Bill", b => b.Bill.Number), ("Board", b => b.Bill.Place), ("Start", b => b.Bill.OpenedAt), ("End", b => b.Bill.ClosedAt),
            ("Players", b => b.Bill.Players), ("Frames", b => b.Frames), ("Customer", b => b.Customer?.Name), ("Subtotal", b => b.Subtotal),
            ("Discount", b => b.Bill.Discount), ("Discount reason", b => b.Bill.DiscountReason), ("Total", b => b.Total),
            ("Status", b => b.Bill.Status), ("Opened by", b => b.Bill.OpenedBy), ("Closed by", b => b.Bill.ClosedBy));
        Add("Bill lines", bills.SelectMany(b => b.Lines), ("Bill", l => numbers[l.BillId]), ("Name", l => l.Name), ("Quantity", l => l.Qty), ("Rate", l => l.Price), ("Amount", l => l.Amount));
        Add("Payments", db.Table<Payment>().OrderBy(p => p.At), ("Time", p => p.At), ("Bill", p => p.BillId == null ? "Udharo paid back" : numbers[p.BillId]),
            ("Customer", p => Name(p.CustomerId)), ("Method", p => p.Method), ("Amount", p => p.Amount), ("Cancelled", p => p.Void ? "Yes" : ""), ("By", p => p.By));
        Add("Customers", Customers(), ("Name", c => c.Name), ("Phone", c => c.Phone), ("Regular", c => c.IsRegular ? "Yes" : ""), ("Visits", c => c.Visits), ("Last visit", c => c.LastVisit), ("Spent", c => c.Spent), ("Owes", c => c.Owes));
        Add("Stock", Items(), ("Item", i => i.Item.Name), ("Category", i => i.Item.Category), ("In stock", i => i.Stock), ("Cost", i => i.Item.Cost), ("Price", i => i.Item.Price));
        Add("Stock history", db.Table<StockMove>().OrderBy(m => m.At), ("Time", m => m.At), ("Item", m => items.GetValueOrDefault(m.ItemId)), ("Change", m => m.Qty), ("Rate", m => m.Cost), ("Reason", m => m.Reason), ("By", m => m.By));
        Add("Expenses", db.Table<Expense>().OrderBy(e => e.At), ("Time", e => e.At), ("Type", e => e.Category), ("Note", e => e.Note), ("Method", e => e.Method), ("Amount", e => e.Amount), ("By", e => e.By));
        var closes = db.Table<DayClose>().ToDictionary(d => d.Id);
        Add("Day closes", db.Table<DayCount>().ToList().OrderBy(c => closes[c.DayCloseId].At), ("Closed", c => closes[c.DayCloseId].At), ("By", c => closes[c.DayCloseId].By), ("Method", c => c.Method),
            ("Expected", c => c.Expected), ("Counted", c => c.Counted), ("Difference", c => c.Counted - c.Expected), ("Note", c => closes[c.DayCloseId].Note));
        Add("Change log", db.Table<ChangeLog>().OrderBy(l => l.At), ("Time", l => l.At), ("By", l => l.By), ("What", l => l.What));
    }

    static string Csv(object? value)
    {
        var s = value switch { null => "", DateTime d => d.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), _ => $"{value}" };
        if (value is string && s.Length > 0 && "=+-@".Contains(s[0])) s = "'" + s; // Stops Excel running typed text as a formula.
        return s.AsSpan().IndexOfAny(",\"\r\n") < 0 ? s : $"\"{s.Replace("\"", "\"\"")}\"";
    }

    /// <summary>Copies the whole database to one file.</summary>
    public void Backup(string file)
    {
        File.Delete(file);
        db.Execute("VACUUM INTO ?", file);
    }

    /// <summary>Replaces everything with a backup. The current data is saved first, next to the database.</summary>
    public void Restore(string file)
    {
        RequireAdmin();
        Replace(file);
    }

    // Everything comes from the file, but this device stays itself.
    void Replace(string file)
    {
        var (device, letter) = (DeviceId, Letter);
        try
        {
            using var c = new SQLiteConnection(file, SQLiteOpenFlags.ReadOnly);
            if (c.ExecuteScalar<int>("PRAGMA user_version") != Version || c.ExecuteScalar<string>("PRAGMA quick_check") != "ok" || c.Table<Staff>().Count() == 0) throw new HallException("");
        }
        catch (Exception e) when (e is SQLiteException or HallException) { throw new HallException("This file isn't a One Four Seven backup."); }
        Backup(path + ".before-restore");
        db.Dispose();
        try { File.Copy(file, path, true); }
        finally { db = Open(); Me = null; Generation++; }
        Put("me", device);
        Put("letter", letter);
    }

    /// <summary>Removes trial records before real use. Boards, items, staff and settings stay.</summary>
    public void ClearRecords()
    {
        RequireAdmin();
        Backup(path + ".before-clear");
        db.RunInTransaction(() =>
        {
            foreach (var t in new[] { typeof(Bill), typeof(BillLine), typeof(Payment), typeof(Customer), typeof(StockMove), typeof(Expense), typeof(DayClose), typeof(DayCount), typeof(ChangeLog) })
                db.DeleteAll(db.GetMapping(t));
            db.Execute("DELETE FROM Setting WHERE Key IN ('hall', 'letter', 'synced') OR Key LIKE 'device:%'"); // or a sync would bring them back
            Log("All records cleared");
        });
        Generation++;
    }
}
