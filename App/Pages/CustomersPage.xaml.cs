using SnookerHouse.Core;

namespace SnookerHouse.Pages;

/// <summary>The customer list. With a "choose" action it picks one for a bill instead.</summary>
public partial class CustomersPage : BasePage
{
    readonly Action<string?>? choose;

    public CustomersPage() : this(null) { }

    public CustomersPage(Action<string?>? choose)
    {
        InitializeComponent();
        this.choose = choose;
        if (choose == null) return;
        Title = "Who is playing?";
        NoOne.IsVisible = true;
    }

    protected override void Refresh() => Rows.ItemsSource = Hall.Customers(Search.Text ?? "").Select(c => new Row(
        c.Name + (c.IsRegular ? " · regular" : c.ComesOften ? " · comes often" : ""),
        $"{Many(c.Visits, "visit")}, {c.RecentVisits} in 30 days{(c.LastVisit == null ? "" : $" · last {Time(c.LastVisit)}")}",
        c.Owes > 0 ? $"owes {Rs(c.Owes)}" : "", c.Id, App.Colour("Amber")) { Photo = "person.png" }).ToList();

    void OnSearch(object? sender, TextChangedEventArgs e) => Refresh();

    async void OnNoOne(object? sender, EventArgs e) { if (Try(() => choose!(null))) await Navigation.PopAsync(); }

    async void OnAdd(object? sender, EventArgs e) => await Open(Form(new Customer { Name = Search.Text ?? "" }));

    public static FormPage Form(Customer c)
    {
        Field name = new("Name", c.Name), phone = new("Phone", c.Phone), note = new("Note", c.Note), regular = new("Regular (can take udharo)", c.IsRegular);
        void Save()
        {
            (c.Name, c.Phone, c.Note, c.IsRegular) = (name.Text, phone.Text, note.Text, regular.On);
            Hall.SaveCustomer(c);
        }
        // Only an admin decides who is a regular.
        return new FormPage("Customer", Save, Hall.IsAdmin ? [name, phone, note, regular] : [name, phone, note]);
    }

    async void OnPicked(object? sender, SelectionChangedEventArgs e)
    {
        if (Rows.SelectedItem is not Row row) return;
        Rows.SelectedItem = null;
        if (choose == null) await Open(new CustomerPage(row.Id));
        else if (Try(() => choose(row.Id))) await Navigation.PopAsync();
    }
}
