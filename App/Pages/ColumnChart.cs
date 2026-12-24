using SnookerHouse.Core;

namespace SnookerHouse.Pages;

/// <summary>Columns with a scale on the left. Tap one to read its exact amount.</summary>
public class ColumnChart : VerticalStackLayout, IDrawable
{
    const float Left = 56, Bottom = 24, Top = 10;
    readonly List<Bar> bars;
    readonly int top; // the round number at the top of the scale
    readonly Label caption = new() { FontSize = 18, FontAttributes = FontAttributes.Bold };
    readonly GraphicsView view;
    int picked;

    public ColumnChart(List<Bar> bars)
    {
        this.bars = bars;
        top = RoundUp(bars.Max(b => b.Value));
        view = new GraphicsView { Drawable = this, HeightRequest = 200 };
        view.StartInteraction += (_, e) => Pick((int)((e.Touches[0].X - Left) / Slot((float)view.Width)));
        SemanticProperties.SetDescription(view, string.Join(", ", bars.Where(b => b.Value > 0).Select(b => $"{b.Label} {b.Text}")));
        Spacing = 8;
        Add(caption);
        Add(view);
        Pick(bars.IndexOf(bars.MaxBy(b => b.Value)!));
        caption.Text = $"Highest: {caption.Text}";
    }

    float Slot(float width) => (width - Left) / bars.Count;

    void Pick(int i)
    {
        if (i < 0 || i >= bars.Count) return;
        picked = i;
        caption.Text = $"{bars[i].Label}, {bars[i].Text}";
        view.Invalidate();
    }

    // One digit followed by zeros, and never below 10.
    static int RoundUp(int value)
    {
        for (var step = 10; ; step *= 10)
            foreach (var n in new[] { 1, 2, 3, 4, 5, 6, 8 })
                if (n * step >= value) return n * step;
    }

    public void Draw(ICanvas canvas, RectF area)
    {
        var (floor, slot) = (area.Height - Bottom, Slot(area.Width));
        var height = floor - Top;
        canvas.FontSize = 12;
        canvas.FontColor = App.Colour("Muted");
        canvas.StrokeColor = App.Colour("Line");
        for (var i = 0; i <= 2; i++)
        {
            var y = floor - height * i / 2;
            canvas.DrawLine(Left, y, area.Width, y);
            canvas.DrawString($"{top * i / 2:N0}", 0, y - 8, Left - 8, 16, HorizontalAlignment.Right, VerticalAlignment.Center);
        }
        var every = Math.Max(1, (int)Math.Ceiling(48 / slot)); // skip labels that would touch
        var wide = Math.Min(28, slot * 0.7f);
        for (var i = 0; i < bars.Count; i++)
        {
            var (middle, tall) = (Left + slot * (i + 0.5f), height * bars[i].Value / top);
            canvas.FillColor = i == picked ? App.Colour("Mint") : Color.FromArgb("#2C8A57");
            if (tall > 0) canvas.FillRoundedRectangle(middle - wide / 2, floor - tall, wide, tall, Math.Min(4, tall), Math.Min(4, tall), 0, 0);
            if (i % every == 0) canvas.DrawString(bars[i].Short, middle - 30, floor + 6, 60, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}
