namespace SnookerHouse.Core;

public record MethodTotal(Method Method, int In, int Out);
public record DayView(List<MethodTotal> Methods, List<Expense> Expenses, int UdharoGiven, int Bills, int Frames, int OpenBills);

public partial class Hall
{
    public static readonly string[] ExpenseTypes = [StockExpense, "Rent", "Electricity", "Salary", "Cleaning", "Repairs", "Other"];

    public void AddExpense(string category, string note, Method method, int amount)
    {
        var me = RequireLogin();
        if (amount <= 0) throw new HallException("Enter an amount.");
        if (method == Method.Udharo) throw new HallException("Choose how it was paid.");
        Save(new Expense { Category = category, Note = note.Trim(), Method = method, Amount = amount, At = Now, By = me.Name });
    }

    /// <summary>Everything since the last time the day was closed.</summary>
    public DayView Today()
    {
        var payments = db.Table<Payment>().Where(p => p.DayCloseId == null && !p.Void).ToList();
        var expenses = db.Table<Expense>().Where(e => e.DayCloseId == null).ToList();
        var bills = db.Table<Bill>().Where(b => b.DayCloseId == null && b.Status == BillStatus.Paid).ToList();
        return new(
            Enum.GetValues<Method>().Where(m => m != Method.Udharo).Select(m => new MethodTotal(m,
                payments.Where(p => p.Method == m).Sum(p => p.Amount), expenses.Where(e => e.Method == m).Sum(e => e.Amount))).ToList(),
            expenses, payments.Where(p => p.Method == Method.Udharo).Sum(p => p.Amount), bills.Count, bills.Sum(b => Bill(b.Id).Frames),
            db.Table<Bill>().Count(b => b.Status == BillStatus.Open));
    }

    /// <summary>Compares what was counted with what should be there, then makes the day final.</summary>
    public void CloseDay(int startCash, IReadOnlyDictionary<Method, int> counted, string note) => db.RunInTransaction(() =>
    {
        var me = RequireLogin();
        var today = Today();
        if (today.OpenBills > 0) throw new HallException($"{Many(today.OpenBills, "bill")} still open. Finish them first.");
        var close = new DayClose { At = Now, By = me.Name, StartCash = startCash, Note = note.Trim() };
        var counts = today.Methods.Select(m => new DayCount
        {
            DayCloseId = close.Id, Method = m.Method,
            Expected = m.In - m.Out + (m.Method == Method.Cash ? startCash : 0), Counted = counted.GetValueOrDefault(m.Method),
        }).ToList();
        var wrong = counts.Where(c => c.Counted != c.Expected).Select(c => $"{c.Method} {c.Counted - c.Expected:+0;-0}").ToList();
        if (wrong.Count > 0 && close.Note == "") throw new HallException("The money doesn't match. Please write a reason.");
        Save(close);
        counts.ForEach(Save);
        foreach (var table in new[] { "Payment", "Expense" }) db.Execute($"UPDATE {table} SET DayCloseId = ? WHERE DayCloseId IS NULL", close.Id);
        db.Execute("UPDATE Bill SET DayCloseId = ? WHERE DayCloseId IS NULL AND Status <> ?", close.Id, BillStatus.Open);
        Log($"Day closed, {(wrong.Count == 0 ? "money matches" : string.Join(", ", wrong))}{(close.Note == "" ? "" : $": {close.Note}")}");
    });
}
