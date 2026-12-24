namespace SnookerHouse.Core;

// Filled by the SQL below, so it needs plain properties.
public class CustomerRow
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public bool IsRegular { get; set; }
    public int Visits { get; set; }
    public int RecentVisits { get; set; } // last 30 days
    public DateTime? LastVisit { get; set; }
    public int Spent { get; set; }
    public int Owes { get; set; }
    /// <summary>Comes at least weekly but isn't marked as a regular yet.</summary>
    public bool ComesOften => !IsRegular && RecentVisits >= 4;
}

public partial class Hall
{
    /// <summary>Customers, most frequent in the last 30 days first.</summary>
    public List<CustomerRow> Customers(string search = "") => db.Query<CustomerRow>("""
        SELECT c.Id, c.Name, c.Phone, c.IsRegular,
            count(b.Id) AS Visits, ifnull(sum(b.ClosedAt >= ?), 0) AS RecentVisits, max(b.ClosedAt) AS LastVisit,
            ifnull(sum((SELECT sum(Qty * Price) FROM BillLine WHERE BillId = b.Id) - b.Discount), 0) AS Spent,
            ifnull((SELECT sum(CASE WHEN Method = ? THEN Amount ELSE -Amount END) FROM Payment WHERE CustomerId = c.Id AND Void = 0), 0) AS Owes
        FROM Customer c LEFT JOIN Bill b ON b.CustomerId = c.Id AND b.Status = ?
        WHERE c.Name LIKE ? OR c.Phone LIKE ?
        GROUP BY c.Id ORDER BY RecentVisits DESC, Visits DESC, c.Name
        """, Now.AddDays(-30), Method.Udharo, BillStatus.Paid, $"%{search.Trim()}%", $"%{search.Trim()}%");

    public Customer Customer(string id) => db.Get<Customer>(id);
    public CustomerRow CustomerRow(string id) => Customers().First(c => c.Id == id);

    public List<BillView> CustomerBills(string id) => db.Table<Bill>().Where(b => b.CustomerId == id && b.Status == BillStatus.Paid)
        .OrderByDescending(b => b.ClosedAt).Take(30).ToList().Select(b => Bill(b.Id)).ToList();

    public void SaveCustomer(Customer c)
    {
        RequireLogin();
        c.Name = Need(c.Name, "a name");
        if (c.IsRegular != (db.Find<Customer>(c.Id)?.IsRegular ?? false))
        {
            RequireAdmin(); // Being a regular allows udharo.
            Log($"{c.Name} is {(c.IsRegular ? "now" : "no longer")} a regular");
        }
        Save(c);
    }

    /// <summary>Records udharo being paid back.</summary>
    public void ReceiveUdharo(string customerId, Method method, int amount) => db.RunInTransaction(() =>
    {
        var me = RequireLogin();
        var owes = CustomerRow(customerId).Owes;
        if (method == Method.Udharo) throw new HallException("Choose how they paid.");
        if (amount <= 0 || amount > owes) throw new HallException($"Enter an amount from 1 to {owes}.");
        Save(new Payment { CustomerId = customerId, Method = method, Amount = amount, At = Now, By = me.Name });
    });
}
