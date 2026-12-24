using SnookerHouse.Core;

namespace SnookerHouse.Pages;

/// <summary>Business name, boards with their rates, and staff. Admins only.</summary>
public class SettingsPage : BasePage
{
    readonly VerticalStackLayout list = new() { Padding = 20, Spacing = 8, MaximumWidthRequest = 640 };

    public SettingsPage()
    {
        Title = "Boards, rates and staff";
        Content = new ScrollView { Content = list };
    }

    protected override void Refresh()
    {
        list.Clear();
        Head("Business");
        Field name = new("Business name", Hall.BusinessName);
        Add(Hall.BusinessName, () => new FormPage("Business", () => Hall.BusinessName = name.Text, name));
        Head("Rate per frame");
        foreach (var g in Hall.Boards().GroupBy(b => b.Game))
        {
            var rates = g.Select(b => b.Rate).Distinct().ToList();
            Add($"{g.Key}: {(rates.Count == 1 ? Rs(rates[0]) : "different rates")}", () =>
            {
                Field rate = new($"Rate per frame for every {g.Key} board (Rs)", rates[0]);
                return new FormPage($"{g.Key} rate", () => Hall.SetRate(g.Key, rate.Number), rate);
            });
        }
        Head("Boards: tap one to change or remove it");
        foreach (var b in Hall.Boards()) Add($"{b.Title} · {b.Game} · {Rs(b.Rate)} a frame", () => Form(b));
        Add("+ Add board", () => Form(new Board()));
        Head("Staff: tap a name to change or remove it");
        foreach (var s in Hall.Staff()) Add($"{s.Name} · {(s.IsAdmin ? "admin" : "staff")}{(s.PinHash == "" ? " · needs a PIN" : "")}", () => Form(s));
        Add("+ Add staff", () => Form(new Staff()));
    }

    void Head(string text) => list.Add(new Label { Text = text, Style = (Style)Application.Current!.Resources["Head"], Margin = new Thickness(0, 14, 0, 0) });

    void Add(string text, Func<BasePage> open)
    {
        var b = new Button { Text = text };
        b.Clicked += async (_, _) => await Open(open());
        list.Add(b);
    }

    static FormPage Form(Board b)
    {
        Field name = new("Name", b.Name), nickname = new("Nickname (optional), such as The Beast", b.Nickname), game = new("Game", (int)b.Game, Enum.GetNames<Game>()), rate = new("Rate per frame (Rs)", b.Rate);
        var form = new FormPage("Board", () =>
        {
            (b.Name, b.Nickname, b.Game, b.Rate) = (name.Text, nickname.Text, (Game)game.Picked, rate.Number);
            Hall.SaveBoard(b);
        }, name, nickname, game, rate);
        return b.Name == "" ? form : form.WithRemove(b.Name, () => Hall.RemoveBoard(b.Id));
    }

    static FormPage Form(Staff s)
    {
        Field name = new("Name", s.Name), admin = new("Admin (owner)", s.IsAdmin), pin = new(s.PinHash == "" ? "4-number PIN" : "New 4-number PIN (leave empty to keep the old one)", "");
        var form = new FormPage("Staff", () =>
        {
            (s.Name, s.IsAdmin) = (name.Text, admin.On);
            Hall.SaveStaff(s, pin.Text);
        }, name, admin, pin);
        return s.Name == "" ? form : form.WithRemove(s.Name, () => Hall.RemoveStaff(s.Id));
    }
}
