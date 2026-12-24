using SnookerHouse.Core;

namespace SnookerHouse.Pages;

/// <summary>Shown once on a new device: how many boards there are and what a frame costs.</summary>
public class SetupPage : BasePage
{
    public SetupPage()
    {
        Title = "Step 2 of 2: your boards";
        Field name = new("Business name", Hall.BusinessName);
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(110), new(110)], ColumnSpacing = 10, RowSpacing = 10 };
        void Put(View v, int column, int row)
        {
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new(GridLength.Auto));
            v.VerticalOptions = LayoutOptions.Center;
            grid.Add(v, column, row);
        }
        Put(new Label { Text = "How many boards" }, 1, 0);
        Put(new Label { Text = "Rs per frame" }, 2, 0);
        var rows = Enum.GetValues<Game>().Select(g => (Game: g, Count: new Field($"{g} boards", 0), Rate: new Field($"{g} rate per frame", 0))).ToList();
        foreach (var r in rows)
        {
            Put(new Label { Text = $"{r.Game}", FontAttributes = FontAttributes.Bold }, 0, (int)r.Game + 1);
            Put(r.Count.View, 1, (int)r.Game + 1);
            Put(r.Rate.View, 2, (int)r.Game + 1);
        }
        var start = new Button { Text = "Start", Style = (Style)Application.Current!.Resources["Primary"], Margin = new Thickness(0, 16, 0, 0) };
        start.Clicked += async (_, _) =>
        {
            if (!Try(() => Hall.SetUp(name.Text, rows.Select(r => (r.Game, r.Count.Number, r.Rate.Number)).ToArray()))) return;
            await Navigation.PopAsync(false); // so logging out later shows the PIN page
            await Shell.Current.GoToAsync("//main/floor");
        };
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 20, Spacing = 12, MaximumWidthRequest = 560,
                Children =
                {
                    new Label { Text = name.Label }, name.View, grid,
                    new Label { Text = "Leave a game empty if you don't have it. You can add, remove or change boards later in More.", Style = (Style)Application.Current.Resources["Small"] },
                    start,
                },
            },
        };
    }
}
