namespace SnookerHouse.Core;

public record Tile(Board? Board, Bill? Bill, int Total, int Frames, int Items, string Customer);

public record BillView(Bill Bill, List<BillLine> Lines, List<Payment> Payments, Customer? Customer)
{
    public int Subtotal => Lines.Sum(l => l.Amount);
    public int Total => Subtotal - Bill.Discount;
    public int Frames => Lines.Where(l => l.IsFrame).Sum(l => l.Qty);
    /// <summary>Not zero if another device changed the bill after it was paid.</summary>
    public int Unpaid => Bill.Status == BillStatus.Paid ? Total - Payments.Sum(p => p.Amount) : 0;
}

public partial class Hall
{
    /// <summary>Every board, then counter sales and any second bill on a board that two devices both started.</summary>
    public List<Tile> Floor()
    {
        var open = db.Table<Bill>().Where(b => b.Status == BillStatus.Open).ToList();
        Tile Make(Board? board, Bill? bill)
        {
            if (bill == null) return new(board, null, 0, 0, 0, "");
            var v = Bill(bill.Id);
            return new(board, bill, v.Total, v.Frames, v.Lines.Where(l => !l.IsFrame).Sum(l => l.Qty), v.Customer?.Name ?? "");
        }
        open = open.OrderBy(o => o.OpenedAt).ToList();
        var tiles = Boards().Select(b => Make(b, open.Find(o => o.BoardId == b.Id))).ToList();
        var shown = tiles.Select(t => t.Bill?.Id).ToHashSet();
        return [.. tiles, .. open.Where(o => !shown.Contains(o.Id)).Select(o => Make(o.BoardId == null ? null : db.Find<Board>(o.BoardId), o))];
    }

    public BillView Bill(string id)
    {
        var bill = db.Get<Bill>(id);
        return new(bill,
            Lines(id).Where(l => l.Qty > 0).OrderByDescending(l => l.IsFrame).ThenBy(l => l.Name).ToList(),
            db.Table<Payment>().Where(p => p.BillId == id && !p.Void).ToList(),
            bill.CustomerId == null ? null : db.Find<Customer>(bill.CustomerId));
    }

    // One line per thing sold, whichever devices added it.
    List<BillLine> Lines(string billId) => db.Table<BillLine>().Where(l => l.BillId == billId).OrderBy(l => l.Id).ToList()
        .GroupBy(l => (l.BoardId, l.ItemId, l.Price)).Select(g => Copy(g.First(), g.Sum(l => l.Qty))).ToList();

    static BillLine Copy(BillLine l, int qty) =>
        new() { BillId = l.BillId, BoardId = l.BoardId, ItemId = l.ItemId, Name = l.Name, Price = l.Price, Cost = l.Cost, Qty = qty };

    /// <summary>Newest finished bills. Searches the number, board and customer.</summary>
    public List<BillView> Bills(string search = "", int take = 100) =>
        db.Query<Bill>("""
            SELECT b.* FROM Bill b LEFT JOIN Customer c ON c.Id = b.CustomerId
            WHERE b.Status <> 0 AND (b.Number || ' ' || b.Place || ' ' || ifnull(c.Name, '')) LIKE ?
            ORDER BY b.ClosedAt DESC LIMIT ?
            """, $"%{search.Trim()}%", take).Select(b => Bill(b.Id)).ToList();

    Bill? OpenBillOn(string boardId) => db.Table<Bill>().FirstOrDefault(b => b.BoardId == boardId && b.Status == BillStatus.Open);

    /// <summary>Opens a bill on a board, or a counter sale when there is no board.</summary>
    public string StartBill(string? boardId, int players = 2)
    {
        var me = RequireLogin();
        var board = boardId == null ? null : db.Get<Board>(boardId);
        if (board != null && OpenBillOn(board.Id) != null) throw new HallException("This board is already playing.");
        var day = Now.ToLocalTime().ToString("yyMMdd");
        var bill = new Bill
        {
            Number = NextNumber($"{day}-{Letter}"),
            BoardId = boardId, Place = board?.Title ?? "Counter", Players = board == null ? 0 : players, OpenedAt = Now, OpenedBy = me.Name,
        };
        db.RunInTransaction(() =>
        {
            Save(bill);
            if (board != null) AddFrame(bill.Id); // the first frame starts with the board
        });
        return bill.Id;
    }

    // Each synced device has its own letter, so two devices don't use the same number.
    string NextNumber(string start) =>
        $"{start}{db.Table<Bill>().Where(b => b.Number.StartsWith(start)).ToList().Count(b => b.Number.Length > start.Length && char.IsDigit(b.Number[start.Length])) + 1:000}";

    public void SetPlayers(string billId, int players) => Edit(billId, b => b.Players = Math.Clamp(players, 1, 20));
    public void SetCustomer(string billId, string? customerId) => Edit(billId, b => b.CustomerId = customerId);

    /// <summary>Moves a bill to a free board. Frames already played keep their rate.</summary>
    public void MoveBill(string billId, string boardId) => Edit(billId, b =>
    {
        if (OpenBillOn(boardId) != null) throw new HallException("That board is already playing.");
        var to = db.Get<Board>(boardId);
        Log($"Bill {b.Number} moved from {b.Place} to {to.Title}");
        (b.BoardId, b.Place) = (to.Id, to.Title);
    });

    void Edit(string billId, Action<Bill> change) => db.RunInTransaction(() =>
    {
        var b = OpenBill(billId);
        change(b);
        Save(b);
    });

    public void AddFrame(string billId)
    {
        var bill = OpenBill(billId);
        var board = db.Get<Board>(bill.BoardId ?? throw new HallException("A counter sale has no frames."));
        Add(billId, l => l.BoardId == board.Id && l.Price == board.Rate,
            new BillLine { BillId = billId, BoardId = board.Id, Name = $"{board.Game} frame, {board.Name}", Price = board.Rate });
    }

    public void AddItem(string billId, string itemId)
    {
        OpenBill(billId);
        var item = db.Get<Item>(itemId);
        Add(billId, l => l.ItemId == itemId && l.Price == item.Price,
            new BillLine { BillId = billId, ItemId = itemId, Name = item.Name, Price = item.Price, Cost = item.Cost });
    }

    void Add(string billId, Func<BillLine, bool> same, BillLine fresh) =>
        ChangeLine(Lines(billId).Find(l => same(l)) ?? fresh, 1);

    /// <summary>Adds to or takes from a line. Taking something off is logged.</summary>
    public void ChangeLine(BillLine line, int by) => db.RunInTransaction(() =>
    {
        var bill = OpenBill(line.BillId);
        if (line.Qty + by < 0) return;
        var mine = db.Table<BillLine>().Where(l => l.BillId == line.BillId && l.DeviceId == DeviceId).ToList()
            .Find(l => (l.BoardId, l.ItemId, l.Price) == (line.BoardId, line.ItemId, line.Price)) ?? Copy(line, 0);
        mine.DeviceId = DeviceId;
        mine.Qty += by;
        Save(mine);
        if (line.ItemId != null) Move(line.ItemId, -by, $"Bill {bill.Number}", line.Cost);
        if (by < 0) Log($"Bill {bill.Number}: took off {-by} x {line.Name}");
    });

    /// <summary>Closes the bill. Payments must add up to the total; udharo needs a regular customer.</summary>
    public void Pay(string billId, int discount, string reason, params (Method Method, int Amount)[] payments) => db.RunInTransaction(() =>
    {
        var me = RequireLogin();
        OpenBill(billId);
        var v = Bill(billId);
        if (v.Lines.Count == 0) throw new HallException("Nothing on this bill yet.");
        if (discount < 0 || discount > v.Subtotal) throw new HallException("The discount can't be more than the bill.");
        if (payments.Any(p => p.Amount <= 0)) throw new HallException("Each payment must be more than zero.");
        var (total, paid) = (v.Subtotal - discount, payments.Sum(p => p.Amount));
        if (paid != total) throw new HallException($"The payments come to Rs {paid}, but the bill is Rs {total}.");
        if (payments.Any(p => p.Method == Method.Udharo) && v.Customer?.IsRegular != true)
            throw new HallException("Udharo is only for regular customers. Choose one on the bill first.");

        var key = Guid.NewGuid().ToString("N");
        foreach (var p in payments)
            Save(new Payment { PayKey = key, BillId = billId, CustomerId = p.Method == Method.Udharo ? v.Customer!.Id : null, Method = p.Method, Amount = p.Amount, At = Now, By = me.Name });
        var b = v.Bill;
        (b.Status, b.ClosedAt, b.ClosedBy, b.Discount, b.DiscountReason, b.PayKey) = (BillStatus.Paid, Now, me.Name, discount, reason.Trim(), key);
        Save(b);
        if (discount > 0) Log($"Bill {b.Number}: discount Rs {discount}{(b.DiscountReason == "" ? "" : $" ({b.DiscountReason})")}");
    });

    /// <summary>Cancels a bill and puts its items back. Anyone may cancel an empty one; the rest need an admin.</summary>
    public void Cancel(string billId, string reason) => db.RunInTransaction(() =>
    {
        var v = Bill(billId);
        if (v.Lines.Count > 0) { RequireAdmin(); reason = Need(reason, "a reason"); }
        else { RequireLogin(); reason = "nothing on it"; }
        if (v.Bill.Status == BillStatus.Cancelled) throw new HallException("This bill is already cancelled.");
        VoidPayments(v);
        // A fixed id, so the stock comes back once even if two devices cancel the same bill.
        foreach (var l in v.Lines.Where(l => l.ItemId != null)) Move(l.ItemId!, l.Qty, $"Bill {v.Bill.Number} cancelled", l.Cost, $"cancel-{billId}-{l.ItemId}-{l.Price}");
        if (v.Bill.Status == BillStatus.Paid) v.Bill.Round++; // so it beats the paid copy on other devices
        (v.Bill.Status, v.Bill.ClosedAt, v.Bill.ClosedBy) = (BillStatus.Cancelled, Now, Me!.Name);
        Save(v.Bill);
        Log($"Bill {v.Bill.Number} cancelled, Rs {v.Total}: {reason}");
    });

    /// <summary>Opens a paid bill again so an admin can correct it.</summary>
    public void Reopen(string billId, string reason) => db.RunInTransaction(() =>
    {
        RequireAdmin();
        reason = Need(reason, "a reason");
        var v = Bill(billId);
        var b = v.Bill;
        if (b.Status != BillStatus.Paid) throw new HallException("Only a paid bill can be opened again.");
        if (b.BoardId != null && OpenBillOn(b.BoardId) != null) throw new HallException($"{b.Place} is playing. Finish that bill first.");
        VoidPayments(v);
        Log($"Bill {b.Number} opened again, was Rs {v.Total}: {reason}");
        (b.Status, b.ClosedAt, b.ClosedBy, b.Discount, b.DiscountReason) = (BillStatus.Open, null, "", 0, "");
        b.Round++;
        Save(b);
    });

    void VoidPayments(BillView v)
    {
        if (v.Bill.DayCloseId != null) throw new HallException("That day is closed, so its bills are final.");
        foreach (var p in v.Payments) { p.Void = true; Save(p); }
    }

    Bill OpenBill(string id)
    {
        RequireLogin();
        var b = db.Get<Bill>(id);
        return b.Status == BillStatus.Open ? b : throw new HallException("This bill is already closed.");
    }
}
