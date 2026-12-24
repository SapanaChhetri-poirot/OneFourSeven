using SnookerHouse.Core;

namespace SnookerHouse.Pages;

public partial class LoginPage : BasePage
{
    Staff? who;
    string pin = "";

    public LoginPage()
    {
        InitializeComponent();
        string[] keys = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "", "0", "⌫"];
        for (var i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            if (key == "") continue;
            var b = new Button { Text = key, FontSize = 24 };
            if (key == "⌫") SemanticProperties.SetDescription(b, "Delete");
            b.Clicked += (_, _) => Press(key);
            Keys.Add(b, i % 3, i / 3);
        }
        (string Icon, string Text)[] points =
        [
            ("tab_floor.png", "Start games and count frames"), ("tab_bills.png", "Take payment and see today's sales"),
            ("tab_people.png", "Know your regulars and their udharo"), ("tab_stock.png", "Keep track of stock"),
        ];
        foreach (var (icon, text) in points)
            Points.Add(new Border
            {
                Style = (Style)Application.Current!.Resources["Card"],
                Content = new HorizontalStackLayout { Spacing = 14, Children = { new Image { Source = icon, WidthRequest = 24, HeightRequest = 24 }, new Label { Text = text, VerticalOptions = LayoutOptions.Center } } },
            });
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Welcome.IsVisible = Hall.IsNew && !started;
        Login.IsVisible = !Welcome.IsVisible;
        Business.Text = Hall.BusinessName;
        var staff = Hall.Staff();
        who = staff.Find(s => s.Id == who?.Id) ?? staff[0];
        ShowPeople(staff);
        SetPin("");
        Message.Text = Hall.IsNew ? "Step 1 of 2: choose a 4-number PIN for Owner 1. You can change the name later." : "Enter your PIN";
    }

    bool started;
    void OnGetStarted(object? sender, EventArgs e) => (started, Welcome.IsVisible, Login.IsVisible) = (true, false, true);
    async void OnCopy(object? sender, EventArgs e) => await Open(new SyncPage());

    void ShowPeople(List<Staff> staff)
    {
        People.Clear();
        foreach (var s in staff.Where(s => !Hall.IsNew || s == staff[0]))
        {
            var b = new Button { Text = s.Name, Margin = 4, BackgroundColor = App.Colour(s.Id == who!.Id ? "Green" : "Raised") };
            b.Clicked += (_, _) => { who = s; SetPin(""); ShowPeople(staff); };
            FlexLayout.SetShrink(b, 0); // or long names get cut off
            People.Add(b);
        }
    }

    async void Press(string key)
    {
        SetPin(key == "⌫" ? pin[..Math.Max(0, pin.Length - 1)] : pin + key);
        if (pin.Length < 4) return;
        var typed = pin;
        SetPin("");
        try
        {
            Hall.Login(who!.Id, typed);
            if (Hall.NeedsSetup) await Open(new SetupPage());
            else await Shell.Current.GoToAsync("//main/floor");
        }
        catch (HallException e) { Message.Text = e.Message; }
    }

    void SetPin(string value)
    {
        pin = value;
        Dots.Text = new string('●', pin.Length).PadRight(4, '○');
    }
}
