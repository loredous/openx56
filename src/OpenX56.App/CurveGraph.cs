using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace OpenX56.App;

/// <summary>Draws an axis's curve, with a level line at the position the X56 is reporting now.</summary>
public sealed class CurveGraph : FrameworkElement
{
    private const double Left = 48, Right = 12, Top = 12, Bottom = 44;

    private static DependencyProperty Register<T>(string name, T? initial = default) =>
        DependencyProperty.Register(name, typeof(T), typeof(CurveGraph), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CurveProperty = Register<IReadOnlyList<double>>(nameof(Curve));
    public static readonly DependencyProperty StoredCurveProperty = Register<IReadOnlyList<double>>(nameof(StoredCurve));
    public static readonly DependencyProperty LiveProperty = Register<double?>(nameof(Live));
    public static readonly DependencyProperty CurveBrushProperty = Register<Brush>(nameof(CurveBrush), Brushes.DodgerBlue);
    public static readonly DependencyProperty LiveBrushProperty = Register<Brush>(nameof(LiveBrush), Brushes.Orange);
    public static readonly DependencyProperty GridBrushProperty = Register<Brush>(nameof(GridBrush), Brushes.Gray);
    public static readonly DependencyProperty TextBrushProperty = Register<Brush>(nameof(TextBrush), Brushes.Gray);

    public IReadOnlyList<double>? Curve { get => (IReadOnlyList<double>?)GetValue(CurveProperty); set => SetValue(CurveProperty, value); }
    public IReadOnlyList<double>? StoredCurve { get => (IReadOnlyList<double>?)GetValue(StoredCurveProperty); set => SetValue(StoredCurveProperty, value); }
    public double? Live { get => (double?)GetValue(LiveProperty); set => SetValue(LiveProperty, value); }
    public Brush? CurveBrush { get => (Brush?)GetValue(CurveBrushProperty); set => SetValue(CurveBrushProperty, value); }
    public Brush? LiveBrush { get => (Brush?)GetValue(LiveBrushProperty); set => SetValue(LiveBrushProperty, value); }
    public Brush? GridBrush { get => (Brush?)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public Brush? TextBrush { get => (Brush?)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    protected override void OnRender(DrawingContext drawing)
    {
        double width = ActualWidth - Left - Right, height = ActualHeight - Top - Bottom;
        if (width <= 0 || height <= 0) return;
        Point At(double x, double y) => new(Left + x * width, Top + (1 - y) * height);

        var grid = new Pen(GridBrush, 1);
        for (var i = 0; i <= 4; i++)
        {
            var at = i / 4.0;
            drawing.DrawLine(grid, At(at, 0), At(at, 1));
            drawing.DrawLine(grid, At(0, at), At(1, at));
            var label = Text($"{i * 25}%");
            drawing.DrawText(label, new(At(at, 0).X - label.Width / 2, At(0, 0).Y + 4));
            if (i > 0) drawing.DrawText(label, new(Left - label.Width - 6, At(0, at).Y - label.Height / 2));
        }
        var title = Text("Physical position");
        drawing.DrawText(title, new(Left + (width - title.Width) / 2, ActualHeight - title.Height - 2));
        title = Text("Reported position");
        drawing.PushTransform(new RotateTransform(-90, 0, 0));
        drawing.DrawText(title, new(-(Top + (height + title.Width) / 2), -2));
        drawing.Pop();

        Draw(StoredCurve, new Pen(TextBrush, 1.5) { DashStyle = DashStyles.Dash });
        Draw(Curve, new Pen(CurveBrush, 2.5) { LineJoin = PenLineJoin.Round });
        if (Live is { } live) drawing.DrawLine(new Pen(LiveBrush, 2), At(0, live), At(1, live));

        void Draw(IReadOnlyList<double>? curve, Pen pen)
        {
            if (curve is not { Count: > 1 }) return;
            var shape = new StreamGeometry();
            using (var context = shape.Open())
            {
                context.BeginFigure(At(0, curve[0]), false, false);
                context.PolyLineTo([.. curve.Skip(1).Select((y, i) => At((i + 1.0) / (curve.Count - 1), y))], true, true);
            }
            shape.Freeze();
            drawing.DrawGeometry(null, pen, shape);
        }

        FormattedText Text(string text) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new("Segoe UI"), 12, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
