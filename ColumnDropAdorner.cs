using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Rdr2ModManager.Services;

namespace Rdr2ModManager;

public sealed class ColumnDropAdorner : Adorner
{
    private readonly Pen _line;
    private double _x = 1;
    private bool _visible;

    public ColumnDropAdorner(UIElement adornedElement) : base(adornedElement)
    {
        IsHitTestVisible = false;
        _line = new Pen(ThemeService.GetBrush("Accent"), 2.5)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
    }

    public void Show(double x)
    {
        _x = x;
        _visible = true;
        InvalidateVisual();
    }

    public void Hide()
    {
        if (!_visible) return;
        _visible = false;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!_visible) return;
        var height = AdornedElement.RenderSize.Height;
        dc.DrawLine(_line, new Point(_x, 6), new Point(_x, Math.Max(6, height - 6)));
    }
}
