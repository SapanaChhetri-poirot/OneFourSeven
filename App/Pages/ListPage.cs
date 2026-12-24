namespace SnookerHouse.Pages;

public record Row(string Main, string Sub = "", string End = "", string Id = "", Color? EndColour = null)
{
    public Color EndColour { get; init; } = EndColour ?? App.Colour("Text");
    public string Photo { get; init; } = "";
    public bool HasPhoto => Photo != "";
    public bool HasSub => Sub != "";
}

/// <summary>A plain read-only list, for the change log and stock history.</summary>
public class ListPage : BasePage
{
    public ListPage(string title, IEnumerable<Row> rows)
    {
        Title = title;
        Content = new CollectionView { ItemsSource = rows.ToList(), ItemTemplate = new DataTemplate(() => new RowView()), EmptyView = "Nothing here yet.", Margin = 12 };
    }
}
