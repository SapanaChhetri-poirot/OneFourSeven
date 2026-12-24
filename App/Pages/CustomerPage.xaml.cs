using SnookerHouse.Core;

namespace SnookerHouse.Pages;

public partial class CustomerPage : BasePage
{
    static readonly Method[] Money = Enum.GetValues<Method>().Where(m => m != Method.Udharo).ToArray();
    public static readonly string[] MoneyNames = Money.Select(m => m.ToString()).ToArray();
    readonly string id;

    public CustomerPage(string id)
    {
        InitializeComponent();
        this.id = id;
    }

    protected override void Refresh()
    {
        var (c, row) = (Hall.Customer(id), Hall.CustomerRow(id));
        Title = c.Name;
        Kind.Text = c.IsRegular ? "Regular" : row.ComesOften ? "Comes often. Make them a regular?" : "Customer";
        Facts.Text = string.Join("\n", new[] { c.Phone, c.Note, $"{Many(row.Visits, "visit")}, {row.RecentVisits} in the last 30 days", $"{Rs(row.Spent)} spent in all" }.Where(s => s != ""));
        Owes.Text = row.Owes > 0 ? $"Owes {Rs(row.Owes)}" : row.Owes < 0 ? $"Paid {Rs(-row.Owes)} extra" : "Owes nothing";
        Owes.TextColor = App.Colour(row.Owes > 0 ? "Amber" : "Mint");
        PayBack.IsVisible = row.Owes > 0;
        BindableLayout.SetItemsSource(Bills, Hall.CustomerBills(id).Select(BillsPage.ToRow).ToList());
    }

    async void OnEdit(object? sender, EventArgs e) => await Open(CustomersPage.Form(Hall.Customer(id)));

    async void OnPayBack(object? sender, EventArgs e)
    {
        Field amount = new("Amount (Rs)", Hall.CustomerRow(id).Owes), method = new("Paid by", 0, MoneyNames);
        await Open(new FormPage("Receive udharo", () => Hall.ReceiveUdharo(id, Money[method.Picked], amount.Number), amount, method));
    }
}
