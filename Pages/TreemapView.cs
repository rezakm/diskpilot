using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DiskPilot.Core;

namespace DiskPilot.Pages;

/// <summary>
/// Squarified treemap of a folder: every rectangle's area is proportional to the folder's size,
/// with the folder's own sub-folders drawn inside it. Click a rectangle to drill in.
/// </summary>
public sealed class TreemapView : FrameworkElement
{
    DirNode _root;
    readonly List<KeyValuePair<Rect, DirNode>> _hits = new List<KeyValuePair<Rect, DirNode>>();
    readonly List<KeyValuePair<Rect, string>> _tips = new List<KeyValuePair<Rect, string>>();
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
        Cursor = Cursors.Hand;
        System.Windows.Controls.ToolTipService.SetInitialShowDelay(this, 150);
    }

    static readonly Color[] Palette =
    {
        Color.FromRgb(0x5B, 0x7C, 0xFF), Color.FromRgb(0xA0, 0x6B, 0xFF), Color.FromRgb(0x3D, 0xB8, 0xD6), Color.FromRgb(0x3D, 0xD6, 0x8C),
        Color.FromRgb(0xFF, 0xB5, 0x47), Color.FromRgb(0xFF, 0x7A, 0x8A), Color.FromRgb(0x6F, 0xC3, 0x5B), Color.FromRgb(0xD6, 0x6B, 0xD0),
        Color.FromRgb(0x4F, 0x9D, 0xE8), Color.FromRgb(0xE8, 0x8B, 0x4F),
    };

    static readonly Typeface Face = new Typeface("Segoe UI");

    protected override void OnRender(DrawingContext dc)
    {
        _hits.Clear();
        _tips.Clear();
        var bounds = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.DrawRectangle(Brushes.Transparent, null, bounds);
        if (_root == null || bounds.Width < 20 || bounds.Height < 20) return;

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var items = Items(_root, 0.001);
        var rects = Squarify(items.Select(i => (double)i.Value).ToList(), bounds);

        for (int i = 0; i < items.Count; i++)
        {
            var r = Rect.Inflate(rects[i], -1.5, -1.5);
            if (r.Width < 2 || r.Height < 2) continue;
            var node = items[i].Key;
            var color = node == null ? Color.FromRgb(0x4A, 0x55, 0x74) : Palette[i % Palette.Length];
            string name = node?.Name ?? "[files]";
            string size = Strip(Util.Size(items[i].Value));

            // on a light background a translucent fill washes out and the white labels become unreadable
            byte alpha = Theme.Light ? (byte)0xFF : (byte)0xD0;
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)), null, r, 5, 5);
            _hits.Add(new KeyValuePair<Rect, DirNode>(r, node));
            _tips.Add(new KeyValuePair<Rect, string>(r, name + "\n" + size));

            bool header = r.Width > 60 && r.Height > 24;
            if (header) Label(dc, name + "   " + size, new Rect(r.X + 6, r.Y + 3, r.Width - 10, 16), 11.5, Brushes.White, dpi);

            // second level: the folder's own children, drawn inside
            if (node?.Children == null || r.Width < 46 || r.Height < 46) continue;
            var inner = new Rect(r.X + 3, r.Y + (header ? 21 : 3), r.Width - 6, r.Height - (header ? 24 : 6));
            if (inner.Width < 20 || inner.Height < 20) continue;
            var subs = Items(node, 0.004);
            var subRects = Squarify(subs.Select(s => (double)s.Value).ToList(), inner);
            var fill = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
            for (int j = 0; j < subs.Count; j++)
            {
                var sr = Rect.Inflate(subRects[j], -1, -1);
                if (sr.Width < 3 || sr.Height < 3) continue;
                dc.DrawRoundedRectangle(fill, null, sr, 3, 3);
                string subName = subs[j].Key?.Name ?? "[files]";
                _tips.Add(new KeyValuePair<Rect, string>(sr, name + "\\" + subName + "\n" + Strip(Util.Size(subs[j].Value))));
                if (sr.Width > 64 && sr.Height > 20) Label(dc, subName, new Rect(sr.X + 4, sr.Y + 2, sr.Width - 6, 15), 10.5, Brushes.White, dpi);
            }
        }
    }

    static string Strip(string s) => s.Replace("‪", "").Replace("‬", "");

    /// <summary>Children of a folder (plus its loose files as one block), biggest first, dropping slivers too small to see.</summary>
    static List<KeyValuePair<DirNode, long>> Items(DirNode n, double minShare)
    {
        var list = new List<KeyValuePair<DirNode, long>>();
        long min = (long)(n.Size * minShare);
        if (n.Children != null)
            foreach (var c in n.Children)
                if (c.Size > min && c.Size > 0) list.Add(new KeyValuePair<DirNode, long>(c, c.Size));
        if (n.OwnSize > min && n.OwnSize > 0) list.Add(new KeyValuePair<DirNode, long>(null, n.OwnSize));
        return list.OrderByDescending(p => p.Value).ToList();
    }

    void Label(DrawingContext dc, string text, Rect area, double size, Brush brush, double dpi)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, brush, dpi)
        {
            MaxTextWidth = Math.Max(1, area.Width), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
        };
        dc.DrawText(ft, area.TopLeft);
    }

    // ---------- squarified layout (Bruls, Huizing, van Wijk) ----------

    static List<Rect> Squarify(List<double> sizes, Rect bounds)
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
                double a = sizes[end] * scale;
                double newSum = sum + a;
                double max = sizes[start] * scale, min = a;
                double worst = Math.Max(side * side * max / (newSum * newSum), newSum * newSum / (side * side * min));
                if (end > start && worst > best) break;
                best = worst; sum = newSum; end++;
            }

            double thickness = side > 0 ? sum / side : 0;
            double offset = 0;
            bool vertical = rect.Width >= rect.Height; // lay the row along the shorter side
            for (int i = start; i < end; i++)
            {
                double len = thickness > 0 ? sizes[i] * scale / thickness : 0;
                result[i] = vertical
                    ? new Rect(rect.X, rect.Y + offset, thickness, len)
                    : new Rect(rect.X + offset, rect.Y, len, thickness);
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

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        string tip = null;
        for (int i = _tips.Count - 1; i >= 0; i--) // inner rectangles were added last
            if (_tips[i].Key.Contains(p)) { tip = _tips[i].Value; break; }
        if (tip != _tip) { _tip = tip; ToolTip = tip; }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        foreach (var h in _hits)
            if (h.Key.Contains(p) && h.Value?.Children != null) { NodeClicked?.Invoke(h.Value); return; }
    }
}
