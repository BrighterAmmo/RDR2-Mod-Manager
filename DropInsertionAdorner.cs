using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Rdr2ModManager.Services;

namespace Rdr2ModManager;

public sealed class DropInsertionAdorner : Adorner
{
    private readonly Pen _line;
    private readonly Brush _dot;
    private double _y;
    private double _left;
    private double _width;
    private bool _visible;

    public DropInsertionAdorner(UIElement adornedElement) : base(adornedElement)
    {
        IsHitTestVisible = false;
        var accent = ThemeService.GetBrush("Accent");
        _line = new Pen(accent, 2.5)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        _dot = accent;
    }

    public void Show(double y, double left, double width)
    {
        _y = y;
        _left = left;
        _width = width;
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
        var start = new Point(_left + 7, _y);
        var end = new Point(_left + Math.Max(_width - 2, 8), _y);
        dc.DrawLine(_line, start, end);
        dc.DrawEllipse(_dot, null, new Point(_left + 4, _y), 3.8, 3.8);
    }
}
