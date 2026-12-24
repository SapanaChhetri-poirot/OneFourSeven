using SnookerHouse.Core;

namespace SnookerHouse.Pages;

public partial class StockPage : BasePage
{
    List<ItemRow> items = [];

    public StockPage() => InitializeComponent();

    protected override void Refresh()
    {
        items = Hall.Items();
        AddButton.IsVisible = Hall.IsAdmin;
        var low = items.Count(i => i.IsLow);
        Low.Text = low == 0 ? "Everything is in stock" : $"{low} running low";
        Low.TextColor = App.Colour(low == 0 ? "Mint" : "Amber");
        Rows.ItemsSource = items.Select(i => new Row(i.Item.Name, $"{i.Item.Category} · sells {Rs(i.Item.Price)} · costs {Rs(i.Item.Cost)}",
            i.IsLow ? $"{i.Stock} left, low" : $"{i.Stock} left", i.Item.Id, App.Colour(i.IsLow ? "Amber" : "Text"))).ToList();
    }

    async void OnAdd(object? sender, EventArgs e) => await Open(Form(new Item { LowAt = 5 }));

    static FormPage Form(Item i)
    {
        Field name = new("Name", i.Name), type = new("Type, such as Drinks or Snacks", i.Category), price = new("Selling rate (Rs)", i.Price),
            cost = new("Buying rate (Rs)", i.Cost), low = new("Warn when this many are left", i.LowAt);
        var form = new FormPage("Item", () =>
        {
            (i.Name, i.Category, i.Price, i.Cost, i.LowAt) = (name.Text, type.Text, price.Number, cost.Number, low.Number);
            Hall.SaveItem(i);
        }, name, type, price, cost, low);
        return i.Name == "" ? form : form.WithRemove(i.Name, () => Hall.RemoveItem(i.Id));
    }

    async void OnPicked(object? sender, SelectionChangedEventArgs e)
    {
        if (Rows.SelectedItem is not Row row) return;
        Rows.SelectedItem = null;
        var (item, stock) = items.Find(i => i.Item.Id == row.Id)!;
        const string In = "Stock came in", Count = "Count the shelf", History = "History", Edit = "Edit item";
        string[] choices = Hall.IsAdmin ? [In, Count, History, Edit] : [In, Count, History];
        switch (await DisplayActionSheetAsync($"{item.Name}, {stock} left", "Back", null, choices))
        {
            case In:
                Field qty = new("How many", 0), cost = new("Rate paid for each (Rs)", item.Cost), drawer = new("Paid with cash from the drawer", false);
                await Open(new FormPage($"{item.Name} came in", () => Hall.StockIn(item.Id, qty.Number, cost.Number, drawer.On), qty, cost, drawer));
                break;
            case Count:
                Field counted = new("How many are really there", stock);
                await Open(new FormPage($"Count {item.Name}", () => Hall.CountStock(item.Id, counted.Number), counted));
                break;
            case History:
                await Open(new ListPage(item.Name, Hall.StockHistory(item.Id).Select(m => new Row(m.Reason, $"{Time(m.At)} · {m.By} · rate {Rs(m.Cost)}", $"{m.Qty:+0;-0}"))));
                break;
            case Edit:
                await Open(Form(item));
                break;
        }
    }
}
