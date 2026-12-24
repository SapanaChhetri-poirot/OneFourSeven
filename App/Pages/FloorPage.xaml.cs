using SnookerHouse.Core;

namespace SnookerHouse.Pages;

public record FloorTile(string? BoardId, string? BillId, string Name, string Rate, string Middle, string Info, string Total)
{
    public bool Playing => BillId != null;
    public bool CanAddFrame => Playing && BoardId != null;
    // Free boards use the space of the missing button, so all tiles are equally tall.
    public double ClothHeight => CanAddFrame ? 88 : 140;
    public Color Back => Color.FromArgb(Playing ? "#173D2A" : "#1B2224");
    public Color Cloth => Color.FromArgb(Playing ? "#1F6F46" : "#1F2A2C");
    public Color Rail => Color.FromArgb(Playing ? "#5A3A1E" : "#2D3A3D");
    public string Description => $"{Name}, {(Playing ? $"playing {Middle}, {Total}" : "free")}";
}

public partial class FloorPage : BasePage
{
    readonly IDispatcherTimer timer;

    public FloorPage()
    {
        InitializeComponent();
        timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(30);
        timer.Tick += (_, _) => { if (Hall.Me != null) Refresh(); };
        // About 230 wide per board, whatever the screen.
        SizeChanged += (_, _) => { if (Width > 0) Columns.Span = Math.Max(2, (int)(Width / 230)); };
    }

    protected override void OnAppearing() { base.OnAppearing(); timer.Start(); Sync.Changed += ShowSync; }
    protected override void OnDisappearing() { timer.Stop(); Sync.Changed -= ShowSync; base.OnDisappearing(); }

    void ShowSync()
    {
        SyncRow.IsVisible = Hall.LastSync != null;
        SyncStatus.Text = Sync.Status;
        SyncStatus.TextColor = App.Colour(Sync.Connected.Count > 0 ? "Mint" : "Muted");
    }

    async void OnSync(object? sender, EventArgs e) => await Open(new SyncPage());

    protected override void Refresh()
    {
        var tiles = Hall.Floor();
        ShowSync();
        var boards = tiles.Where(t => t.Board != null).GroupBy(t => t.Board!.Id).ToList(); // a board can have two bills after a sync
        Business.Text = Hall.BusinessName;
        Status.Text = $"{boards.Count(b => b.Any(t => t.Bill != null))} of {boards.Count} playing · {Hall.Me!.Name}";
        Boards.ItemsSource = tiles.Select(t => new FloorTile(
            t.Board?.Id, t.Bill?.Id, t.Board == null ? "Counter sale" : string.IsNullOrEmpty(t.Board.Nickname) ? t.Board.Name : t.Board.Nickname,
            t.Board == null ? t.Bill!.Number : $"{(string.IsNullOrEmpty(t.Board.Nickname) ? t.Board.Game : t.Board.Name)} · {Rs(t.Board.Rate)}",
            t.Bill == null ? "Start" : t.Board == null ? "Sale" : Played(t.Bill),
            t.Bill == null ? "Free" : string.Join(" · ", new[] { t.Customer, t.Board == null ? "" : Many(t.Frames, "frame"), t.Items == 0 ? "" : Many(t.Items, "item") }.Where(s => s != "")),
            t.Bill == null ? "" : Rs(t.Total))).ToList();
    }

    public static string Played(Bill b)
    {
        var t = (b.ClosedAt ?? DateTime.UtcNow) - b.OpenedAt;
        return $"{(int)t.TotalHours}:{t.Minutes:00}";
    }

    async void OnTile(object? sender, EventArgs e)
    {
        var tile = (FloorTile)((Button)sender!).BindingContext;
        var id = tile.BillId;
        if (id == null)
        {
            // Asking for players also stops a stray tap from starting a board.
            var answer = await DisplayActionSheetAsync($"Start {tile.Name}. How many players?", "Back", null, "1", "2", "3", "4", "5", "6");
            if (!int.TryParse(answer, out var players) || !Try(() => id = Hall.StartBill(tile.BoardId, players))) return;
        }
        await Open(new BillPage(id!));
    }

    void OnFrame(object? sender, EventArgs e)
    {
        var tile = (FloorTile)((Button)sender!).BindingContext;
        Try(() => Hall.AddFrame(tile.BillId!));
    }

    async void OnCounterSale(object? sender, EventArgs e)
    {
        string? id = null;
        if (Try(() => id = Hall.StartBill(null))) await Open(new BillPage(id!));
    }
}
