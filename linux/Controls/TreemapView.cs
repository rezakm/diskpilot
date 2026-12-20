using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using DiskPilot.Core;

namespace DiskPilot;

/// <summary>
/// Squarified treemap of a folder: every rectangle's area is proportional to the folder's size,
/// with the folder's own sub-folders drawn inside it. Click a rectangle to drill in.
/// </summary>
public sealed class TreemapView : Control
{
    DirNode _root;
    readonly List<(Rect Area, DirNode Node)> _hits = new();
    readonly List<(Rect Area, string Text)> _tips = new();
    string _tip;

    public event Action<DirNode> NodeClicked;

    public DirNode Root
    {
        get => _root;
        set { _root = value; InvalidateVisual(); }
    }

    public TreemapView()
    {
        FlowDirection = FlowDirection.LeftToRight; // coordinates must not be mirrored in right-to-left layouts
        Cursor = new Cursor(StandardCursorType.Hand);
        ClipToBounds = true;
        ToolTip.SetShowDelay(this, 150);
    }

    static readonly Color[] Palette = new[] { "#5B7CFF", "#A06BFF", "#3DB8D6", "#3DD68C", "#FFB547", "#FF7A8A", "#6FC35B", "#D66BD0", "#4F9DE8", "#E88B4F" }.Select(Color.Parse).ToArray();

    public override void Render(DrawingContext dc)
    {
        _hits.Clear();
        _tips.Clear();
        var bounds = new Rect(Bounds.Size);
        dc.DrawRectangle(Brushes.Transparent, null, bounds);
        if (_root == null || bounds.Width < 20 || bounds.Height < 20) return;

        var items = Items(_root, 0.001);
        var rects = Squarify(items.Select(i => (double)i.Size).ToList(), bounds);

        for (int i = 0; i < items.Count; i++)
        {
            var r = rects[i].Deflate(1.5);
            if (r.Width < 2 || r.Height < 2) continue;
            var node = items[i].Node;
            var color = node == null ? Color.Parse("#4A5574") : Palette[i % Palette.Length];
            string name = node?.Name ?? "[files]", size = Util.PlainSize(items[i].Size);

            // on a light background a translucent fill washes out and the white labels become unreadable
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(AppTheme.Light ? (byte)0xFF : (byte)0xD0, color.R, color.G, color.B)), null, r, 5, 5);
            _hits.Add((r, node));
            _tips.Add((r, name + "\n" + size));

            bool header = r.Width > 60 && r.Height > 24;
            if (header) Label(dc, name + "   " + size, new Rect(r.X + 6, r.Y + 3, r.Width - 10, 18), 11.5);

            // second level: the folder's own children, drawn inside
            if (node?.Children == null || r.Width < 46 || r.Height < 46) continue;
            var inner = new Rect(r.X + 3, r.Y + (header ? 22 : 3), r.Width - 6, r.Height - (header ? 25 : 6));
            if (inner.Width < 20 || inner.Height < 20) continue;
            var subs = Items(node, 0.004);
            var subRects = Squarify(subs.Select(s => (double)s.Size).ToList(), inner);
            var fill = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
            for (int j = 0; j < subs.Count; j++)
            {
                var sr = subRects[j].Deflate(1);
                if (sr.Width < 3 || sr.Height < 3) continue;
                dc.DrawRectangle(fill, null, sr, 3, 3);
                string subName = subs[j].Node?.Name ?? "[files]";
                _tips.Add((sr, name + "/" + subName + "\n" + Util.PlainSize(subs[j].Size)));
                if (sr.Width > 64 && sr.Height > 20) Label(dc, subName, new Rect(sr.X + 4, sr.Y + 2, sr.Width - 6, 16), 10.5);
            }
        }
    }

    /// <summary>Children of a folder (plus its loose files as one block), biggest first, dropping slivers too small to see.</summary>
    static List<(DirNode Node, long Size)> Items(DirNode n, double minShare)
    {
        long min = (long)(n.Size * minShare);
        var list = (n.Children ?? new()).Where(c => c.Size > min && c.Size > 0).Select(c => (c, c.Size)).ToList();
        if (n.OwnSize > min && n.OwnSize > 0) list.Add((null, n.OwnSize));
        return list.OrderByDescending(p => p.Item2).ToList();
    }

    void Label(DrawingContext dc, string text, Rect area, double size)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElementFont()), size, Brushes.White)
        {
            MaxTextWidth = Math.Max(1, area.Width), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
        };
        using var _ = dc.PushClip(area);
        dc.DrawText(ft, area.TopLeft);
    }

    FontFamily TextElementFont() => Avalonia.Controls.Documents.TextElement.GetFontFamily(this);

    // ---------- squarified layout (Bruls, Huizing, van Wijk) ----------

    public static List<Rect> Squarify(List<double> sizes, Rect bounds)
    {
        var result = new Rect[sizes.Count];
        double total = sizes.Sum();
        if (total <= 0 || bounds.Width <= 0 || bounds.Height <= 0) return result.ToList();
        double scale = bounds.Width * bounds.Height / total;

        var rect = bounds;
        int start = 0;
        while (start < sizes.Count)
        {
            double side = Math.Min(rect.Width, rect.Height);
            double sum = 0, best = double.MaxValue;
            int end = start;
            // grow the row while its worst aspect ratio keeps improving
            while (end < sizes.Count)
            {
                double min = sizes[end] * scale, newSum = sum + min, max = sizes[start] * scale;
                double worst = Math.Max(side * side * max / (newSum * newSum), newSum * newSum / (side * side * min));
                if (end > start && worst > best) break;
                best = worst; sum = newSum; end++;
            }

            double thickness = side > 0 ? sum / side : 0, offset = 0;
            bool vertical = rect.Width >= rect.Height; // lay the row along the shorter side
            for (int i = start; i < end; i++)
            {
                double len = thickness > 0 ? sizes[i] * scale / thickness : 0;
                result[i] = vertical ? new Rect(rect.X, rect.Y + offset, thickness, len) : new Rect(rect.X + offset, rect.Y, len, thickness);
                offset += len;
            }
            rect = vertical
                ? new Rect(rect.X + thickness, rect.Y, Math.Max(0, rect.Width - thickness), rect.Height)
                : new Rect(rect.X, rect.Y + thickness, rect.Width, Math.Max(0, rect.Height - thickness));
            start = end;
        }
        return result.ToList();
    }

    // ---------- interaction ----------

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        string tip = null;
        for (int i = _tips.Count - 1; i >= 0; i--) // inner rectangles were added last
            if (_tips[i].Area.Contains(p)) { tip = _tips[i].Text; break; }
        if (tip != _tip) { _tip = tip; ToolTip.SetTip(this, tip); }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        var p = e.GetPosition(this);
        foreach (var (area, node) in _hits)
            if (area.Contains(p) && node?.Children != null) { NodeClicked?.Invoke(node); return; }
    }
}
