using SnookerHouse.Core;

namespace SnookerHouse.Pages;

public partial class PayPage : BasePage
{
    readonly string id;
    BillView bill;
    readonly Dictionary<Method, Entry> parts = [];
    readonly Dictionary<Method, Button> buttons = [];

    public PayPage(string id)
    {
        InitializeComponent();
        this.id = id;
        bill = Hall.Bill(id);
        foreach (var m in Enum.GetValues<Method>())
        {
            var b = new Button { Text = m.ToString(), Margin = 4, WidthRequest = 130, HeightRequest = 56 };
            b.Clicked += (_, _) => Tap(m);
            Methods.Add(buttons[m] = b);
        }
        AddPart(Method.Cash); // most people pay cash
    }

    // Another device may have added a frame.
    protected override void Refresh()
    {
        var old = bill.Subtotal;
        bill = Hall.Bill(id);
        if (bill.Subtotal == old) return;
        if (parts.Count == 1) parts.Values.First().Text = $"{ToPay}";
        Update();
    }

    int ToPay => bill.Subtotal - Number(Discount.Text);
    int Remaining => ToPay - parts.Values.Sum(e => Number(e.Text));

    async void Tap(Method m)
    {
        if (parts.ContainsKey(m)) { Remove(m); return; }
        if (m == Method.Udharo && bill.Customer?.IsRegular != true)
        {
            await DisplayAlertAsync("Udharo", "Udharo is only for regular customers. Choose one on the bill first.", "OK");
            return;
        }
        if (Remaining <= 0)
        {
            if (parts.Count != 1) return;
            Remove(parts.Keys.First()); // one method pays it all, so switch to the new one
        }
        AddPart(m);
    }

    void Remove(Method m)
    {
        Parts.Remove((View)parts[m].Parent);
        parts.Remove(m);
        Update();
    }

    void AddPart(Method m)
    {
        var amount = NumberBox(Remaining);
        SemanticProperties.SetDescription(amount, $"{m} amount");
        amount.TextChanged += OnTyped;
        parts[m] = amount;
        var remove = new Button { Text = "✕", Padding = 0 };
        SemanticProperties.SetDescription(remove, $"Remove {m}");
        var row = new Grid { ColumnDefinitions = [new(110), new(GridLength.Star), new(48)], ColumnSpacing = 8 };
        row.Add(new Label { Text = m.ToString(), FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center });
        row.Add(amount, 1);
        row.Add(remove, 2);
        remove.Clicked += (_, _) => Remove(m);
        Parts.Add(row);
        Update();
    }

    void OnTyped(object? sender, TextChangedEventArgs e) => Update();

    // With one way of paying, a discount changes its amount too.
    void OnDiscount(object? sender, TextChangedEventArgs e)
    {
        if (parts.Count == 1) parts.Values.First().Text = $"{ToPay}";
        Update();
    }

    void Update()
    {
        foreach (var (m, b) in buttons)
        {
            b.BackgroundColor = App.Colour(parts.ContainsKey(m) ? "Green" : "Raised");
            SemanticProperties.SetDescription(b, parts.ContainsKey(m) ? $"{m}, selected" : $"{m}");
        }
        Total.Text = Rs(ToPay);
        Left.Text = Remaining switch { 0 => "All paid", > 0 => $"{Rs(Remaining)} left to pay", _ => $"{Rs(-Remaining)} too much" };
        Left.TextColor = App.Colour(Remaining == 0 ? "Mint" : "Amber");
    }

    async void OnDone(object? sender, EventArgs e)
    {
        var paid = parts.Select(p => (p.Key, Number(p.Value.Text))).Where(p => p.Item2 != 0).ToArray();
        if (Try(() => Hall.Pay(id, Number(Discount.Text), Reason.Text ?? "", paid))) await Navigation.PopToRootAsync();
    }
}
