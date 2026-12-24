using SnookerHouse.Core;

namespace SnookerHouse.Pages;

/// <summary>One box on a form. Kind is decided by the starting value: text, number, yes/no or a list.</summary>
public class Field(string label, object value, string[]? options = null)
{
    public View View { get; } = Make(label, value, options);

    public string Text => ((Entry)View).Text?.Trim() ?? "";
    public int Number => int.TryParse(Text, out var n) ? n : Text == "" ? 0 : throw new HallException($"{label} must be a whole number.");
    public bool On => ((Switch)View).IsToggled;
    public int Picked => ((Picker)View).SelectedIndex;
    public string Label => label;

    static View Make(string label, object value, string[]? options)
    {
        View v = options != null ? new Picker { ItemsSource = options, SelectedIndex = (int)value, TextColor = App.Colour("Text"), MinimumHeightRequest = 48 }
            : value is bool on ? new Switch { IsToggled = on, HorizontalOptions = LayoutOptions.Start }
            : value is int n ? BasePage.NumberBox(n) : new Entry { Text = $"{value}" };
        SemanticProperties.SetDescription(v, label);
        return v;
    }
}

/// <summary>A small form used for every add and edit in the app.</summary>
public class FormPage : BasePage
{
    readonly VerticalStackLayout stack = new() { Padding = 20, Spacing = 8, MaximumWidthRequest = 560 };

    public FormPage(string title, Action save, params Field[] fields)
    {
        Title = title;
        foreach (var f in fields)
        {
            stack.Add(new Label { Text = f.Label, Margin = new Thickness(0, 8, 0, 0) });
            stack.Add(f.View);
        }
        var button = new Button { Text = "Save", Style = (Style)Application.Current!.Resources["Primary"], Margin = new Thickness(0, 20, 0, 0) };
        button.Clicked += async (_, _) => { if (Try(save)) await Navigation.PopAsync(); };
        stack.Add(button);
        Content = new ScrollView { Content = stack };
    }

    /// <summary>Adds a Remove button that asks first.</summary>
    public FormPage WithRemove(string name, Action remove)
    {
        var button = new Button { Text = $"Remove {name}", BackgroundColor = App.Colour("Red"), Margin = new Thickness(0, 24, 0, 0) };
        button.Clicked += async (_, _) =>
        {
            if (await DisplayAlertAsync($"Remove {name}?", "Old bills and reports stay as they are.", "Remove", "Back") && Try(remove)) await Navigation.PopAsync();
        };
        stack.Add(button);
        return this;
    }
}
