using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DiskPilot;

/// <summary>Line icons drawn for DiskPilot on a 24 × 24 grid (Linux has no common icon font to rely on).</summary>
public sealed class Icon : Control
{
    static readonly Dictionary<string, string> Shapes = new()
    {
        ["home"] = "M3 11 L12 3.5 L21 11 M5.5 9.5 V20 H18.5 V9.5 M10 20 V14 H14 V20",
        ["chart"] = "M3 20.5 H21 M6 20 V11 M12 20 V4 M18 20 V14",
        ["trash"] = "M4 6.5 H20 M9 6.5 V4 H15 V6.5 M6.5 6.5 L7.5 20.5 H16.5 L17.5 6.5 M10 10.5 V16.5 M14 10.5 V16.5",
        ["copy"] = "M8.5 8.5 H20 V20 H8.5 Z M5.5 15.5 H4 V4 H15.5 V5.5",
        ["code"] = "M8 7 L3 12 L8 17 M16 7 L21 12 L16 17 M13.5 4.5 L10.5 19.5",
        ["apps"] = "M4 4 H10 V10 H4 Z M14 4 H20 V10 H14 Z M4 14 H10 V20 H4 Z M14 14 H20 V20 H14 Z",
        ["move"] = "M3.5 5.5 V19 H20.5 V8.5 H11.5 L9.5 5.5 Z M8.5 13.75 H15.5 M13 11.25 L15.5 13.75 L13 16.25",
        ["gauge"] = "M4.2 17.5 A9 9 0 1 1 19.8 17.5 M12 13.5 L16 8.5",
        ["settings"] = "M4 7 H12.5 M17 7 H20 M4 17 H7.5 M12 17 H20 M14.75 4.75 A2.25 2.25 0 1 1 14.74 4.75 Z M9.75 14.75 A2.25 2.25 0 1 1 9.74 14.75 Z",
        ["bell"] = "M6 17 V11 A6 6 0 0 1 18 11 V17 L20 19 H4 Z M10 21.5 H14",
        ["drive"] = "M3.5 13 H20.5 V19 H3.5 Z M3.5 13 L6.5 5 H17.5 L20.5 13 M16 16 H17.5",
        ["folder"] = "M3.5 5.5 V19 H20.5 V8.5 H11.5 L9.5 5.5 Z",
        ["file"] = "M6 3.5 H14 L18.5 8 V20.5 H6 Z M14 3.5 V8 H18.5",
        ["lock"] = "M6 11 H18 V20 H6 Z M8.5 11 V8 A3.5 3.5 0 0 1 15.5 8 V11",
        ["up"] = "M12 20 V5 M6 11 L12 5 L18 11",
        ["down"] = "M12 4 V19 M6 13 L12 19 L18 13",
        ["refresh"] = "M19.5 12 A7.5 7.5 0 1 1 17 6.4 M17.5 2.5 V6.8 H13.2",
        ["open"] = "M13 4 H20 V11 M20 4 L11 13 M9 5 H4 V20 H19 V15",
        ["clock"] = "M12 3.5 A8.5 8.5 0 1 1 11.99 3.5 Z M12 7.5 V12 L15 14",
        ["info"] = "M12 3.5 A8.5 8.5 0 1 1 11.99 3.5 Z M12 11 V16.5 M12 7.5 V7.8",
        ["warn"] = "M12 4 L21 19.5 H3 Z M12 10 V14.5 M12 17 V17.2",
        ["globe"] = "M12 3.5 A8.5 8.5 0 1 1 11.99 3.5 Z M3.5 12 H20.5 M12 3.5 C8 8 8 16 12 20.5 C16 16 16 8 12 3.5",
        ["shield"] = "M12 3 L19.5 6 V12 C19.5 16.5 16 19.5 12 21 C8 19.5 4.5 16.5 4.5 12 V6 Z",
        ["mail"] = "M3.5 5.5 H20.5 V18.5 H3.5 Z M3.5 6.5 L12 13 L20.5 6.5",
        ["search"] = "M10.5 4 A6.5 6.5 0 1 1 10.49 4 Z M15.5 15.5 L20 20",
    };
    static readonly Dictionary<string, Geometry> Cache = new();

    public static readonly StyledProperty<string> KindProperty = AvaloniaProperty.Register<Icon, string>(nameof(Kind));
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<Icon, double>(nameof(Size), 16);
    public static readonly StyledProperty<IBrush> BrushProperty = AvaloniaProperty.Register<Icon, IBrush>(nameof(Brush), Brushes.Gray);

    public string Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public IBrush Brush { get => GetValue(BrushProperty); set => SetValue(BrushProperty, value); }

    static Icon()
    {
        AffectsRender<Icon>(KindProperty, BrushProperty);
        AffectsMeasure<Icon>(SizeProperty);
        FlowDirectionProperty.OverrideDefaultValue<Icon>(FlowDirection.LeftToRight);
    }

    public Icon() { FlowDirection = FlowDirection.LeftToRight; } // never mirrored in right-to-left windows

    protected override Size MeasureOverride(Size _) => new(Size, Size);

    public override void Render(DrawingContext context)
    {
        if (Kind == null || !Shapes.TryGetValue(Kind, out var path)) return;
        if (!Cache.TryGetValue(Kind, out var shape)) Cache[Kind] = shape = Geometry.Parse(path);
        double scale = Size / 24;
        using var _ = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation((Bounds.Width - Size) / 2, (Bounds.Height - Size) / 2));
        context.DrawGeometry(null, new Pen(Brush, Math.Max(1.7, 1.15 / scale), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), shape);
    }
}
