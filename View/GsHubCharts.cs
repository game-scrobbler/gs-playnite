#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>Asks the dashboard to run an action, for blocks that are drawn in code.</summary>
    internal sealed class HubRequestArgs(HubAction action) : RoutedEventArgs(Event) {
        public static readonly RoutedEvent Event = EventManager.RegisterRoutedEvent(
            "HubRequest", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(HubRequestArgs));

        public HubAction Action { get; } = action;

        public static void Raise(UIElement from, HubAction? action) {
            if (action != null) {
                from.RaiseEvent(new HubRequestArgs(action));
            }
        }
    }

    /// <summary>Blocks side by side, as many columns as fit.</summary>
    internal sealed record HubPanels(IReadOnlyList<object> Items);

    /// <summary>A chart. It draws itself, and names what the pointer is over.</summary>
    internal abstract record HubPlotData(string Title) {
        public virtual double PlotHeight => 210;
        public abstract bool HasData { get; }

        public virtual double HeightFor(double width) => PlotHeight;
        public string EmptyText { get; init; } = Loc.hub_empty();

        public abstract void Draw(HubPlotPen pen);
    }

    internal sealed record HubSlice(string Name, double Value, string Text, HubAction? Open = null);

    /// <summary>What a chart draws with: the theme's colors, and hues of its own to tell series apart.</summary>
    internal sealed class HubPlotPen {
        // One set for dark and one for light themes, in an order that also works for color-blind users.
        private static readonly Brush[] Dark = Brushes("#338ced", "#e76624", "#00a888", "#d28e05", "#e24d8b", "#0aac23", "#9887ef", "#eb6263");
        private static readonly Brush[] Light = Brushes("#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17", "#6a4ce2", "#ec4647");

        public static int HueCount => Dark.Length;

        private readonly FrameworkElement _owner;
        private readonly DrawingContext _context;
        private readonly double _dpi;

        public HubPlotPen(FrameworkElement owner, DrawingContext context, Size size) {
            _owner = owner;
            _context = context;
            _dpi = VisualTreeHelper.GetDpi(owner).PixelsPerDip;
            Size = size;
            Text = Theme("TextBrush", System.Windows.Media.Brushes.White);
            Muted = Theme("TextBrushDarker", System.Windows.Media.Brushes.Gray);
            Accent = Theme("GlyphBrush", System.Windows.Media.Brushes.SteelBlue);
            Surface = Theme("GridItemBackgroundBrush", System.Windows.Media.Brushes.Black);
            Border = Theme("NormalBorderBrush", System.Windows.Media.Brushes.DimGray);
            Hues = IsDark(owner) ? Dark : Light;
        }

        public Size Size { get; }
        public Brush Text { get; }
        public Brush Muted { get; }
        public Brush Accent { get; }
        public Brush Surface { get; }
        public Brush Border { get; }
        public IReadOnlyList<Brush> Hues { get; }
        public List<(Geometry area, string tip, HubAction? open)> Areas { get; } = [];

        public static bool IsDark(FrameworkElement owner) =>
            owner.TryFindResource("ControlBackgroundBrush") is SolidColorBrush { Color: { A: > 0 } background }
                ? !IsBright(background)

                // Playnite's default theme has a transparent background. The text tells there.
                : owner.TryFindResource("TextBrush") is not SolidColorBrush { Color: var text } || IsBright(text);

        private static bool IsBright(Color color) => ((0.299 * color.R) + (0.587 * color.G) + (0.114 * color.B)) >= 128;

        public static Brush Hue(FrameworkElement owner, int index) => (IsDark(owner) ? Dark : Light)[index % Dark.Length];

        /// <summary>Entries after the last hue share a gray, so that no hue stands for two things.</summary>
        public Brush Hue(int index) => index < Hues.Count ? Hues[index] : Muted;

        public void Shape(Geometry shape, Brush? fill, double opacity = 1, Pen? outline = null) {
            _context.PushOpacity(opacity);
            _context.DrawGeometry(fill, outline, shape);
            _context.Pop();
        }

        public void Box(Rect box, Brush? fill, double radius = 0, double opacity = 1, Pen? outline = null) =>
            Shape(new RectangleGeometry(box, radius, radius), fill, opacity, outline);

        public void Line(Point from, Point to, Brush brush, double opacity = 1, double width = 1) =>
            Shape(new LineGeometry(from, to), null, opacity, new Pen(brush, width));

        /// <param name="anchor">0 puts the text right of the point, 1 left of it and 0.5 around it.</param>
        /// <returns>The width of the text.</returns>
        public double Write(string text, Point at, double anchor = 0, double size = 12, Brush? brush = null, double maxWidth = 0, bool bold = false) {
            var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(TextElement(_owner), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, brush ?? Muted, _dpi) {
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };
            if (maxWidth > 0) {
                formatted.MaxTextWidth = maxWidth;
            }

            _context.DrawText(formatted, new Point(at.X - (formatted.Width * anchor), at.Y));
            return formatted.Width;
        }

        public void Area(Geometry area, string tip, HubAction? open = null) => Areas.Add((area, tip, open));

        public void Area(Rect area, string tip, HubAction? open = null) => Area(new RectangleGeometry(area), tip, open);

        /// <summary>Names and values, one below the other, each next to its color.</summary>
        public void Legend(IReadOnlyList<HubSlice> slices, Rect box) {
            var height = Math.Min(24, box.Height / Math.Max(1, slices.Count));
            var top = box.Top + Math.Max(0, (box.Height - (height * slices.Count)) / 2);
            for (var i = 0; i < slices.Count; i++) {
                var y = top + (i * height);
                Box(new Rect(box.Left, y + 5, 10, 10), Hue(i), 3);
                var width = Write(slices[i].Text, new Point(box.Right, y + 2), 1);
                Write(slices[i].Name, new Point(box.Left + 18, y + 2), 0, 12.5, Text, Math.Max(20, box.Width - 30 - width));
                Area(new Rect(box.Left, y, box.Width, height), $"{slices[i].Name}: {slices[i].Text}", slices[i].Open);
            }
        }

        private static FontFamily TextElement(FrameworkElement owner) => System.Windows.Documents.TextElement.GetFontFamily(owner);

        private static Brush[] Brushes(params string[] colors) => colors.Select(c => {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
            brush.Freeze();
            return (Brush)brush;
        }).ToArray();

        private Brush Theme(string key, Brush fallback) => _owner.TryFindResource(key) as Brush ?? fallback;
    }

    /// <summary>Shows a <see cref="HubPlotData"/>.</summary>
    internal sealed class HubPlot : FrameworkElement {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubPlotData), typeof(HubPlot), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        private readonly ToolTip _tip = new() { Placement = PlacementMode.Relative, IsHitTestVisible = false };
        private IReadOnlyList<(Geometry area, string tip, HubAction? open)> _areas = [];

        public HubPlotData? Data {
            get => (HubPlotData?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        internal IReadOnlyList<(Geometry area, string tip, HubAction? open)> Areas => _areas;

        protected override Size MeasureOverride(Size availableSize) =>
            new(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width, Data?.HeightFor(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width) ?? 0);

        protected override void OnRender(DrawingContext drawingContext) {
            // Without a background the pointer would only be noticed on the drawn parts.
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            _areas = [];
            if (Data is { HasData: true } data && RenderSize.Width > 40) {
                var pen = new HubPlotPen(this, drawingContext, RenderSize);
                data.Draw(pen);
                _areas = pen.Areas;
                AutomationProperties.SetName(this, data.Title);
                AutomationProperties.SetHelpText(this, string.Join("; ", _areas.Select(a => a.tip).Distinct().Take(40)));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e) {
            var at = e.GetPosition(this);
            var (_, tip, open) = Find(at);
            Cursor = open == null ? null : Cursors.Hand;
            if (string.IsNullOrEmpty(tip)) {
                _tip.IsOpen = false;
                return;
            }

            _tip.PlacementTarget = this;
            _tip.Content = tip;
            _tip.HorizontalOffset = at.X + 14;
            _tip.VerticalOffset = at.Y + 16;
            _tip.IsOpen = true;
        }

        protected override void OnMouseLeave(MouseEventArgs e) => _tip.IsOpen = false;

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
            if (Find(e.GetPosition(this)).open is { } open) {
                _tip.IsOpen = false;
                e.Handled = true;
                HubRequestArgs.Raise(this, open);
            }
        }

        /// <summary>What was drawn last is on top.</summary>
        private (Geometry? area, string? tip, HubAction? open) Find(Point at) => _areas.LastOrDefault(a => a.area.FillContains(at));
    }

    /// <summary>Shares of a whole.</summary>
    internal sealed record HubDonut(string Title, IReadOnlyList<HubSlice> Slices) : HubPlotData(Title) {
        public override double PlotHeight => Math.Max(190, Math.Min(Slices.Count, 9) * 24);
        public override bool HasData => Slices.Any(s => s.Value > 0);

        public override void Draw(HubPlotPen pen) {
            var total = Slices.Sum(s => s.Value);
            var radius = Math.Min(86, Math.Min(pen.Size.Width * 0.26, (pen.Size.Height / 2) - 4));
            var center = new Point(radius + 4, pen.Size.Height / 2);
            var angle = -Math.PI / 2;
            for (var i = 0; i < Slices.Count; i++) {
                var sweep = Slices[i].Value / total * Math.PI * 2;
                if (sweep <= 0) {
                    continue;
                }

                var ring = Ring(center, radius, radius * 0.62, angle, Math.Min(sweep, (Math.PI * 2) - 0.001));
                pen.Shape(ring, pen.Hue(i), 1, new Pen(pen.Surface, Slices.Count > 1 ? 2 : 0));
                pen.Area(ring, $"{Slices[i].Name}: {Slices[i].Text} ({HubFormat.Percent(Slices[i].Value / total * 100)})", Slices[i].Open);
                angle += sweep;
            }

            var left = (radius * 2) + 28;
            pen.Legend(Slices, new Rect(left, 0, Math.Max(40, pen.Size.Width - left), pen.Size.Height));
        }

        private static PathGeometry Ring(Point center, double outer, double inner, double start, double sweep) {
            Point At(double angle, double distance) => new(center.X + (Math.Cos(angle) * distance), center.Y + (Math.Sin(angle) * distance));
            var isLarge = sweep > Math.PI;
            var figure = new PathFigure { StartPoint = At(start, outer), IsClosed = true };
            figure.Segments.Add(new ArcSegment(At(start + sweep, outer), new Size(outer, outer), 0, isLarge, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(At(start + sweep, inner), true));
            figure.Segments.Add(new ArcSegment(At(start, inner), new Size(inner, inner), 0, isLarge, SweepDirection.Counterclockwise, true));
            return new PathGeometry([figure]);
        }
    }

    /// <summary>A profile over a few axes.</summary>
    internal sealed record HubRadar(string Title, IReadOnlyList<HubSlice> Axes) : HubPlotData(Title) {
        public override double PlotHeight => 260;

        // Fewer axes do not span a shape.
        public override bool HasData => Axes.Count(a => a.Value > 0) >= 3;

        public override void Draw(HubPlotPen pen) {
            var center = new Point(pen.Size.Width / 2, pen.Size.Height / 2);
            var radius = Math.Min(pen.Size.Width * 0.32, (pen.Size.Height / 2) - 28);
            var max = Axes.Max(a => a.Value);
            Point At(int axis, double share) {
                var angle = (axis * 2 * Math.PI / Axes.Count) - (Math.PI / 2);
                return new(center.X + (Math.Cos(angle) * radius * share), center.Y + (Math.Sin(angle) * radius * share));
            }

            foreach (var ring in new[] { 0.25, 0.5, 0.75, 1 }) {
                pen.Shape(Polygon(Axes.Select((_, i) => At(i, ring))), null, 0.5, new Pen(pen.Border, 1));
            }

            for (var i = 0; i < Axes.Count; i++) {
                pen.Line(center, At(i, 1), pen.Border, 0.5);
            }

            // The square root keeps the small axes visible next to a dominant one.
            var points = Axes.Select((a, i) => At(i, Math.Sqrt(a.Value / max))).ToList();
            var shape = Polygon(points);
            pen.Shape(shape, pen.Accent, 0.28);
            pen.Shape(shape, null, 1, new Pen(pen.Accent, 2));
            for (var i = 0; i < Axes.Count; i++) {
                pen.Shape(new EllipseGeometry(points[i], 4, 4), pen.Accent, 1, new Pen(pen.Surface, 2));
                var label = At(i, 1.13);
                var isCentered = Math.Abs(label.X - center.X) < 8;
                var anchor = isCentered ? 0.5 : label.X > center.X ? 0 : 1;
                pen.Write(Axes[i].Name, new Point(label.X, label.Y - 8), anchor, 12, pen.Text, Math.Max(40, isCentered ? 160 : (pen.Size.Width / 2) - (radius * 0.95) - 6));
                pen.Area(new EllipseGeometry(points[i], 14, 14), $"{Axes[i].Name}: {Axes[i].Text}", Axes[i].Open);
            }
        }

        private static StreamGeometry Polygon(IEnumerable<Point> points) {
            var list = points.ToList();
            var geometry = new StreamGeometry();
            using (var context = geometry.Open()) {
                context.BeginFigure(list[0], true, true);
                context.PolyLineTo(list.Skip(1).ToList(), true, true);
            }

            return geometry;
        }
    }

    internal sealed record HubSeries(string Name, IReadOnlyList<double> Values, bool IsReference = false);

    /// <summary>Values over time. A reference series, such as last year, is dashed.</summary>
    internal sealed record HubLines(string Title, IReadOnlyList<(string label, string name)> Points, IReadOnlyList<HubSeries> Series, Func<double?, string> Format) : HubPlotData(Title) {
        public override double PlotHeight => 230;
        public override bool HasData => Points.Count > 1 && Series.Any(s => s.Values.Any(v => v > 0));

        public override void Draw(HubPlotPen pen) {
            const double Left = 52;
            const double Top = 26;
            var bottom = pen.Size.Height - 24;
            var max = Series.Max(s => s.Values.Count == 0 ? 0 : s.Values.Max());
            double X(int i) => Left + ((pen.Size.Width - Left - 12) * i / (Points.Count - 1));
            double Y(double value) => bottom - ((bottom - Top) * value / max);

            for (var i = 0; i <= 3; i++) {
                pen.Line(new Point(Left, Y(max * i / 3)), new Point(pen.Size.Width, Y(max * i / 3)), pen.Border, 0.35);
                pen.Write(Format(max * i / 3), new Point(Left - 8, Y(max * i / 3) - 8), 1, 11);
            }

            var every = Math.Max(1, (int)Math.Ceiling(Points.Count * 52 / (pen.Size.Width - Left)));
            for (var i = 0; i < Points.Count; i += every) {
                pen.Write(Points[i].label, new Point(X(i), bottom + 6), 0.5, 11);
            }

            var legend = Left;
            foreach (var series in Series.OrderByDescending(s => s.IsReference)) {
                var brush = series.IsReference ? pen.Muted : pen.Accent;
                var geometry = new StreamGeometry();
                using (var context = geometry.Open()) {
                    context.BeginFigure(new Point(X(0), Y(series.Values[0])), false, false);
                    context.PolyLineTo(series.Values.Select((v, i) => new Point(X(i), Y(v))).ToList(), true, true);
                }

                pen.Shape(geometry, null, 1, new Pen(brush, 2) { DashStyle = series.IsReference ? DashStyles.Dash : DashStyles.Solid, LineJoin = PenLineJoin.Round });
                if (Series.Count > 1) {
                    pen.Line(new Point(legend, 9), new Point(legend + 18, 9), brush, 1, 2);
                    legend += 26 + pen.Write(series.Name, new Point(legend + 24, 0), 0, 12) + 18;
                }
            }

            for (var i = 0; i < Points.Count; i++) {
                var half = (pen.Size.Width - Left) / Points.Count / 2;
                pen.Area(new Rect(Math.Max(0, X(i) - half), 0, half * 2, pen.Size.Height), string.Join("\n",
                    Series.Select(s => Series.Count > 1 ? $"{s.Name}: {Format(s.Values[i])}" : Format(s.Values[i])).Prepend(Points[i].name)));
            }
        }
    }

    /// <summary>A year of days, one column a week.</summary>
    internal sealed record HubHeatmap(string Title, IReadOnlyDictionary<DateTime, (double value, string text)> Days, DateTime Last) : HubPlotData(Title) {
        private const int Weeks = 53;
        private const double Left = 34;
        private const double Top = 22;

        public override double HeightFor(double width) => Top + (Step(width) * 7);
        public override bool HasData => Days.Values.Any(d => d.value > 0);

        private static double Step(double width) => Math.Max(2, Math.Min(24, (width - Left) / Weeks));

        /// <summary>A rectangle cannot have a negative size, which the gap would leave in a narrow window.</summary>
        internal static double CellSide(double step) => Math.Max(1, step - 3);

        public override void Draw(HubPlotPen pen) {
            var step = Step(pen.Size.Width);
            var side = CellSide(step);
            var firstDay = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
            var thisWeek = Last.AddDays(-(((int)Last.DayOfWeek - (int)firstDay + 7) % 7));
            var start = thisWeek.AddDays(-7 * (Weeks - 1));

            // The busiest days would make all others look empty.
            var values = Days.Values.Select(d => d.value).Where(v => v > 0).OrderBy(v => v).ToList();
            var full = values[(int)((values.Count - 1) * 0.9)];
            for (var row = 1; row < 7; row += 2) {
                pen.Write(Loc.Culture.DateTimeFormat.GetShortestDayName((DayOfWeek)(((int)firstDay + row) % 7)), new Point(0, Top + (row * step) - 1), 0, 10.5);
            }

            var labelledMonth = 0;
            var labelEnd = 0.0;
            for (var day = start; day <= Last; day = day.AddDays(1)) {
                var index = (day - start).Days;
                var box = new Rect(Left + ((index / 7) * step), Top + ((index % 7) * step), side, side);
                var (value, text) = Days.GetValueOrDefault(day);
                pen.Box(box, value > 0 ? pen.Accent : pen.Border, 2, value > 0 ? 0.3 + (0.7 * Math.Min(1, value / full)) : 0.22);
                pen.Area(box, $"{day.ToString("D", Loc.Culture)}: {text ?? Loc.native_dashboard_no_activity()}");
                if (index % 7 == 0 && day.Month != labelledMonth && day.Day <= 7 && box.Left >= labelEnd) {
                    labelledMonth = day.Month;
                    labelEnd = box.Left + 6 + pen.Write(day.ToString("MMM", Loc.Culture), new Point(box.Left, 0), 0, 11);
                }
            }
        }
    }

    /// <summary>Areas in proportion to their value.</summary>
    internal sealed record HubTreemap(string Title, IReadOnlyList<HubSlice> Slices) : HubPlotData(Title) {
        public override bool HasData => Slices.Any(s => s.Value > 0);

        public override void Draw(HubPlotPen pen) => Place(pen, Slices.Select((s, i) => (s, i)).Where(s => s.s.Value > 0).OrderByDescending(s => s.s.Value).ToList(), new Rect(pen.Size));

        private static void Place(HubPlotPen pen, IReadOnlyList<(HubSlice slice, int index)> slices, Rect box) {
            if (slices.Count > 1) {
                // Halves the total, then does the same for each half.
                var total = slices.Sum(s => s.slice.Value);
                var count = 1;
                var share = slices[0].slice.Value;
                while (count < slices.Count - 1 && share + slices[count].slice.Value <= total / 2) {
                    share += slices[count++].slice.Value;
                }

                var part = share / total;
                var isWide = box.Width > box.Height;
                var first = isWide ? new Rect(box.X, box.Y, box.Width * part, box.Height) : new Rect(box.X, box.Y, box.Width, box.Height * part);
                var rest = isWide ? new Rect(first.Right, box.Y, box.Width - first.Width, box.Height) : new Rect(box.X, first.Bottom, box.Width, box.Height - first.Height);
                Place(pen, slices.Take(count).ToList(), first);
                Place(pen, slices.Skip(count).ToList(), rest);
                return;
            }

            var (slice, index) = slices[0];
            var tile = new Rect(box.X, box.Y, Math.Max(2, box.Width - 3), Math.Max(2, box.Height - 3));
            pen.Box(tile, pen.Hue(index), 5, 0.85);
            pen.Area(tile, $"{slice.Name}: {slice.Text}", slice.Open);
            if (tile.Width > 60 && tile.Height > 40) {
                pen.Write(slice.Name, new Point(tile.X + 10, tile.Y + 8), 0, 12.5, System.Windows.Media.Brushes.White, tile.Width - 16, bold: true);
                pen.Write(slice.Text, new Point(tile.X + 10, tile.Y + 25), 0, 12, System.Windows.Media.Brushes.White, tile.Width - 16);
            }
        }
    }

    /// <summary>One bar that is divided into parts, with their names below.</summary>
    internal sealed record HubStack(string Title, IReadOnlyList<HubSlice> Slices) : HubPlotData(Title) {
        public override double PlotHeight => 34 + (Slices.Count * 24);
        public override bool HasData => Slices.Any(s => s.Value > 0);

        public override void Draw(HubPlotPen pen) {
            var total = Slices.Sum(s => s.Value);
            var left = 0.0;
            for (var i = 0; i < Slices.Count; i++) {
                var width = pen.Size.Width * Slices[i].Value / total;
                if (width > 0) {
                    var box = new Rect(left, 0, Math.Max(1, width - 2), 18);
                    pen.Box(box, pen.Hue(i), Math.Min(4, box.Width / 2));
                    pen.Area(box, $"{Slices[i].Name}: {Slices[i].Text}", Slices[i].Open);
                    left += width;
                }
            }

            pen.Legend(Slices, new Rect(0, 30, pen.Size.Width, Slices.Count * 24));
        }
    }

    internal sealed record HubBubble(double X, double Y, double Value, string Tooltip);

    /// <summary>Two measures against each other, both from 0 to 1.</summary>
    internal sealed record HubBubbles(string Title, IReadOnlyList<HubBubble> Items, string XLabel, string YLabel) : HubPlotData(Title) {
        public override double PlotHeight => 230;
        public override bool HasData => Items.Count > 0;

        public override void Draw(HubPlotPen pen) {
            var area = new Rect(18, 8, pen.Size.Width - 34, pen.Size.Height - 40);
            var max = Items.Max(i => i.Value);
            pen.Write(YLabel, new Point(area.X, 0), 0, 11);
            pen.Write(XLabel, new Point(area.Right, area.Bottom + 10), 1, 11);
            pen.Line(area.BottomLeft, area.BottomRight, pen.Border, 0.7);
            pen.Line(area.BottomLeft, area.TopLeft, pen.Border, 0.7);
            foreach (var item in Items.OrderByDescending(i => i.Value)) {
                var radius = 4 + (12 * Math.Sqrt(item.Value / max));
                var circle = new EllipseGeometry(new Point(area.X + 14 + ((area.Width - 28) * item.X), area.Bottom - 14 - ((area.Height - 34) * item.Y)), radius, radius);
                pen.Shape(circle, pen.Accent, 0.55);
                pen.Shape(circle, null, 1, new Pen(pen.Surface, 1.5));
                pen.Area(circle, item.Tooltip);
            }
        }
    }

    /// <summary>What happened on one day. <paramref name="Kind"/> selects the color.</summary>
    internal sealed record HubDayItem(string Text, int Kind);

    /// <summary>A month of days that each list what happened.</summary>
    internal sealed record HubMonth(DateTime Month, IReadOnlyDictionary<DateTime, IReadOnlyList<HubDayItem>> Days, DateTime Today, DateTime? Selected, Func<DateTime, HubAction> Open)
        : HubPlotData(Month.ToString("Y", Loc.Culture)) {
        private const double Header = 26;
        private const double RowHeight = 92;

        private static DayOfWeek FirstDay => CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        private int Offset => ((int)Month.DayOfWeek - (int)FirstDay + 7) % 7;
        private int DayCount => DateTime.DaysInMonth(Month.Year, Month.Month);
        public override double PlotHeight => Header + (Math.Ceiling((Offset + DayCount) / 7.0) * RowHeight);
        public override bool HasData => true;

        public override void Draw(HubPlotPen pen) {
            var width = pen.Size.Width / 7;
            for (var i = 0; i < 7; i++) {
                pen.Write(Loc.Culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(((int)FirstDay + i) % 7)), new Point((i * width) + 8, 2), 0, 12);
            }

            var lines = (int)((RowHeight - 34) / 18);
            for (var i = 0; i < DayCount; i++) {
                var day = Month.AddDays(i);
                var cell = Offset + i;
                var box = new Rect((cell % 7) * width, Header + (Math.Floor(cell / 7.0) * RowHeight), width - 5, RowHeight - 5);
                var items = Days.GetValueOrDefault(day) ?? [];
                pen.Box(box, pen.Border, 6, items.Count > 0 ? 0.22 : 0.09);
                if (day == Selected || day == Today) {
                    pen.Box(box, null, 6, 1, new Pen(pen.Accent, day == Selected ? 2 : 1));
                }

                pen.Write(day.Day.ToString(CultureInfo.CurrentCulture), new Point(box.X + 8, box.Y + 5), 0, 12, items.Count > 0 ? pen.Text : pen.Muted, 0, day == Today);
                var shown = items.Count > lines ? lines - 1 : items.Count;
                for (var line = 0; line < shown; line++) {
                    var y = box.Y + 24 + (line * 18);
                    pen.Box(new Rect(box.X + 8, y + 4, 7, 7), pen.Hue(items[line].Kind), 3.5);
                    if (box.Width > 60) {
                        pen.Write(items[line].Text, new Point(box.X + 20, y), 0, 11.5, pen.Text, box.Width - 26);
                    }
                }

                if (items.Count > shown) {
                    pen.Write(Loc.hub_more(HubFormat.Number(items.Count - shown)), new Point(box.X + 8, box.Y + 24 + (shown * 18)), 0, 11);
                }

                pen.Area(box, string.Join("\n", items.Take(12).Select(d => d.Text).Prepend(day.ToString("D", Loc.Culture))), items.Count > 0 ? Open(day) : null);
            }
        }
    }
}
