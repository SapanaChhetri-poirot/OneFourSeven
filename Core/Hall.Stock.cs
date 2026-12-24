namespace SnookerHouse.Core;

public record ItemRow(Item Item, int Stock)
{
    public bool IsLow => Stock <= Item.LowAt;
}

public partial class Hall
{
    public const string StockExpense = "Stock";

    public List<ItemRow> Items()
    {
        var stock = db.Query<StockMove>("SELECT ItemId, sum(Qty) AS Qty FROM StockMove GROUP BY ItemId").ToDictionary(m => m.ItemId, m => m.Qty);
        return db.Table<Item>().Where(i => i.Active).ToList().OrderBy(i => i.Category).ThenBy(i => i.Name)
            .Select(i => new ItemRow(i, stock.GetValueOrDefault(i.Id))).ToList();
    }

    public List<StockMove> StockHistory(string itemId) =>
        db.Table<StockMove>().Where(m => m.ItemId == itemId).OrderByDescending(m => m.At).Take(50).ToList();

    public void SaveItem(Item i)
    {
        RequireAdmin();
        (i.Name, i.Category) = (Need(i.Name, "a name"), i.Category.Trim() is { Length: > 0 } c ? c : "Other");
        if (i.Price < 0 || i.Cost < 0) throw new HallException("Prices can't be below zero.");
        Save(i);
        Log($"Item saved: {i.Name}, sells Rs {i.Price}, costs Rs {i.Cost}{(i.Active ? "" : ", removed")}");
    }

    public void RemoveItem(string id)
    {
        var i = db.Get<Item>(id);
        i.Active = false;
        SaveItem(i);
    }

    /// <summary>Records stock bought. The new rate becomes the item's cost.</summary>
    public void StockIn(string itemId, int qty, int cost, bool paidFromDrawer) => db.RunInTransaction(() =>
    {
        RequireLogin();
        if (qty <= 0 || cost < 0) throw new HallException("Enter how many came in and the rate paid for each.");
        var item = db.Get<Item>(itemId);
        item.Cost = cost;
        Save(item);
        Move(itemId, qty, "Bought", cost);
        if (paidFromDrawer && cost > 0) AddExpense(StockExpense, $"{qty} x {item.Name}", Method.Cash, qty * cost);
    });

    /// <summary>Sets the stock to what was counted on the shelf.</summary>
    public void CountStock(string itemId, int counted) => db.RunInTransaction(() =>
    {
        RequireLogin();
        if (counted < 0) throw new HallException("The count can't be below zero.");
        var row = Items().First(i => i.Item.Id == itemId);
        if (counted == row.Stock) return;
        Move(itemId, counted - row.Stock, "Counted", row.Item.Cost);
        Log($"Stock count: {row.Item.Name} was {row.Stock}, counted {counted}");
    });

    void Move(string itemId, int qty, string reason, int cost, string? id = null) =>
        Save(new StockMove { Id = id ?? Guid.NewGuid().ToString("N"), ItemId = itemId, Qty = qty, Reason = reason, Cost = cost, At = Now, By = Me!.Name });
}
