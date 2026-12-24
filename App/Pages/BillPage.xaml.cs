using SnookerHouse.Core;

namespace SnookerHouse.Pages;

/// <summary>One bill. Open bills can be changed; finished ones are only shown.</summary>
public partial class BillPage : BasePage
{
    readonly string id;
    BillView bill = null!;

    public BillPage(string id)
    {
        InitializeComponent();
        this.id = id;
        SizeChanged += (_, _) => Arrange();
    }

    bool IsOpen => bill.Bill.Status == BillStatus.Open;

    protected override void Refresh()
    {
        bill = Hall.Bill(id);
        var b = bill.Bill;
        Title = $"{b.Place} · {b.Number}";
        Times.Text = IsOpen ? $"Started {Time(b.OpenedAt)} by {b.OpenedBy}" : $"{Time(b.OpenedAt)} to {Time(b.ClosedAt)}, closed by {b.ClosedBy}";
        BoardOnly.IsVisible = b.BoardId != null;
        Clock.Text = $"{FloorPage.Played(b)} · {Many(bill.Frames, "frame")}{(IsOpen ? "" : $" · {Many(b.Players, "player")}")}";
        Players.Text = $"{b.Players}";
        FrameButton.IsVisible = MoveButton.IsVisible = IsOpen && b.BoardId != null;
        CustomerButton.IsEnabled = PlayersRow.IsVisible = ItemsPanel.IsVisible = IsOpen;
        CustomerButton.Text = bill.Customer == null ? (IsOpen ? "Add customer" : "No customer") : bill.Customer.Name + (bill.Customer.IsRegular ? " · regular" : "");
        Paid.Text = b.Status == BillStatus.Cancelled ? "Cancelled" : string.Join("\n", bill.Payments.Select(p => $"{p.Method}: {Rs(p.Amount)}").Prepend(b.Discount > 0 ? $"Discount: {Rs(b.Discount)} {b.DiscountReason}" : "").Where(s => s != ""));
        // Something was added on another device after it was paid here.
        Unpaid.IsVisible = bill.Unpaid != 0;
        Unpaid.Text = bill.Unpaid > 0 ? $"{Rs(bill.Unpaid)} not paid yet. It was added on another device after the payment." : $"{Rs(-bill.Unpaid)} too much was paid. Something was taken off on another device.";
        Total.Text = Rs(bill.Total);
        MainButton.Text = IsOpen ? "Pay" : "Open again";
        MainButton.IsVisible = IsOpen || (Hall.IsAdmin && b.Status == BillStatus.Paid && b.DayCloseId == null);
        CancelButton.IsVisible = (Hall.IsAdmin || bill.Lines.Count == 0) && b.Status != BillStatus.Cancelled && b.DayCloseId == null;
        ShowLines();
        if (IsOpen) ShowItems();
        Arrange();
    }

    void Arrange()
    {
        if (Width <= 0 || bill == null) return;
        var wide = Width >= 900;
        View[] shown = [GamePanel, .. IsOpen ? new View[] { ItemsPanel } : [], LinesPanel];
        // On a phone the bill comes before the long list of items.
        if (!wide && IsOpen) shown = [GamePanel, LinesPanel, ItemsPanel];
        Panels.ColumnDefinitions = new(shown.Select((_, i) => new ColumnDefinition(wide ? GridLength.Star : i == 0 ? GridLength.Star : new GridLength(0))).Take(wide ? shown.Length : 1).ToArray());
        Panels.RowDefinitions = new(shown.Select(_ => new RowDefinition(GridLength.Auto)).Take(wide ? 1 : shown.Length).ToArray());
        for (var i = 0; i < shown.Length; i++)
        {
            Grid.SetColumn(shown[i], wide ? i : 0);
            Grid.SetRow(shown[i], wide ? 0 : i);
        }
    }

    void ShowLines()
    {
        Lines.Clear();
        if (bill.Lines.Count == 0) Lines.Add(new Label { Text = "Nothing yet.", TextColor = App.Colour("Muted") });
        foreach (var line in bill.Lines)
        {
            var row = new Grid { ColumnDefinitions = [new(48), new(36), new(48), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 4 };
            if (IsOpen)
            {
                row.Add(Step("−", $"One less {line.Name}", () => Hall.ChangeLine(line, -1)));
                row.Add(Step("+", $"One more {line.Name}", () => Hall.ChangeLine(line, 1)), 2);
            }
            row.Add(new Label { Text = $"{line.Qty}", FontAttributes = FontAttributes.Bold, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }, 1);
            row.Add(new Label { Text = line.Name, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(6, 0) }, 3);
            row.Add(new Label { Text = Rs(line.Amount), FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }, 4);
            Lines.Add(row);
        }
    }

    Button Step(string text, string description, Action change)
    {
        var b = new Button { Text = text, Padding = 0 };
        SemanticProperties.SetDescription(b, description);
        b.Clicked += (_, _) => Try(change);
        return b;
    }

    void ShowItems()
    {
        Items.Clear();
        foreach (var i in Hall.Items())
        {
            var b = new Button
            {
                Text = $"{i.Item.Name}\n{Rs(i.Item.Price)} · {i.Stock} left", WidthRequest = 142, HeightRequest = 72, Margin = 4, Padding = 6, FontSize = 14,
                LineBreakMode = LineBreakMode.WordWrap, TextColor = App.Colour(i.IsLow ? "Amber" : "Text"),
            };
            b.Clicked += (_, _) => Try(() => Hall.AddItem(id, i.Item.Id));
            Items.Add(b);
        }
    }

    void OnFrame(object? sender, EventArgs e) => Try(() => Hall.AddFrame(id));
    void OnFewerPlayers(object? sender, EventArgs e) => Try(() => Hall.SetPlayers(id, bill.Bill.Players - 1));
    void OnMorePlayers(object? sender, EventArgs e) => Try(() => Hall.SetPlayers(id, bill.Bill.Players + 1));

    async void OnCustomer(object? sender, EventArgs e) =>
        await Open(new CustomersPage(c => Hall.SetCustomer(id, c)));

    async void OnMove(object? sender, EventArgs e)
    {
        var free = Hall.Floor().Where(t => t.Board != null && t.Bill == null).Select(t => t.Board!).ToList();
        var name = await DisplayActionSheetAsync("Move to", "Back", null, free.Select(b => b.Title).ToArray());
        if (free.Find(b => b.Title == name) is { } board) Try(() => Hall.MoveBill(id, board.Id));
    }

    async void OnMain(object? sender, EventArgs e)
    {
        if (IsOpen) { await Open(new PayPage(id)); return; }
        if (await AskReason("Open this bill again") is { } reason) Try(() => Hall.Reopen(id, reason));
    }

    async void OnCancel(object? sender, EventArgs e)
    {
        var reason = bill.Lines.Count == 0 ? "" : await AskReason("Cancel this bill");
        if (reason != null && Try(() => Hall.Cancel(id, reason))) await Navigation.PopAsync();
    }
}
