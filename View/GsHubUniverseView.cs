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
    /// <summary>
    /// Draws the universe. Drag to turn or move it, use the wheel to zoom, point at a circle to see
    /// what it is linked to and select it for more.
    /// </summary>
    internal sealed class HubUniverseMap : FrameworkElement {
        private const int RestingNames = 8;
        private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);

        private readonly List<(HubUniverseNode node, Point at, double radius)> _placed = [];
        private HubUniverseLayout? _layout;
        private HubUniverseNode? _hovered;
        private HubUniverseNode? _held;
        private HubUniverseNode? _selected;
        private Point _pressed;
        private Point _last;
        private Vector _pan;
        private double _turn = 0.5;
        private double _tilt = 0.35;
        private double _zoom = 1;
        private double _fit = 1;
        private double _reach = 1;
        private bool _isDragging;
        private bool _isAnimating;
        private TimeSpan _lastFrame;

        public HubUniverseMap() {
            Focusable = true;
            ClipToBounds = true;
            IsVisibleChanged += (_, _) => Animate();
            Loaded += (_, _) => Animate();
            Unloaded += (_, _) => Animate();
            SizeChanged += (_, _) => Fit();
        }

        /// <summary>Raised when the user selects a node, or nothing.</summary>
        public event Action<HubUniverseNode?>? SelectionChanged;

        private static HubUniverseOptions Options => HubUniverseOptions.Current;

        public HubUniverseLayout? Layout {
            get => _layout;
            set {
                _layout = value;
                _hovered = null;
                Fit();
                Animate();
            }
        }

        public HubUniverseNode? Selected {
            get => _selected;
            set {
                _selected = value;
                SelectionChanged?.Invoke(value);
                Animate();
                InvalidateVisual();
            }
        }

        internal IReadOnlyList<(HubUniverseNode node, Point at, double radius)> Placed => _placed;

        public void Zoom(double factor) {
            _zoom = GsNetPolyfills.Clamp(_zoom * factor, 0.4, 6);
            InvalidateVisual();
        }

        public void Reset() {
            _zoom = 1;
            _pan = default;
            _turn = 0.5;
            _tilt = 0.35;
            InvalidateVisual();
        }

        /// <summary>Starts or stops turning. Nothing runs while the map is hidden or the user looks at a node.</summary>
        public void Animate() {
            var runs = IsLoaded && IsVisible && _layout != null
                && (_held != null || (Options is { Mode: HubUniverseMode.Space, Rotates: true } && SystemParameters.ClientAreaAnimation && _hovered == null && _selected == null && !_isDragging));
            if (runs != _isAnimating) {
                _isAnimating = runs;
                if (runs) {
                    CompositionTarget.Rendering += Frame;
                }
                else {
                    CompositionTarget.Rendering -= Frame;
                }
            }
        }

        private void Frame(object? sender, EventArgs e) {
            var time = ((RenderingEventArgs)e).RenderingTime;
            if (time - _lastFrame < FrameTime) {
                return;
            }

            _lastFrame = time;
            if (_held != null) {
                _layout!.Step();
            }
            else {
                _turn += 0.004;
            }

            InvalidateVisual();
        }

        /// <summary>Shows everything at a zoom of 1.</summary>
        private void Fit() {
            if (_layout is { Nodes.Count: > 0 } layout && ActualWidth > 0 && ActualHeight > 0) {
                double wide, high;
                if (Options.Mode == HubUniverseMode.Space) {
                    // Whichever way it is turned, with the front half looking larger.
                    _reach = Math.Max(1, layout.Nodes.Max(n => Math.Sqrt((n.X * n.X) + (n.Y * n.Y) + (n.Z * n.Z))));
                    wide = _reach * 1.05;
                    high = _reach * 0.95;
                }
                else {
                    wide = layout.Nodes.Max(n => Math.Abs(n.X));
                    high = layout.Nodes.Max(n => Math.Abs(n.Y));
                }

                _fit = Math.Min(1.4, Math.Min(ActualWidth / 2 / (wide + 60), ActualHeight / 2 / (high + 50)));
            }

            InvalidateVisual();
        }

        private (Point at, double scale, double z) Project(HubUniverseNode node) {
            double x = node.X, y = node.Y, z = 0, scale = _fit * _zoom;
            if (Options.Mode == HubUniverseMode.Space) {
                x = (node.X * Math.Cos(_turn)) + (node.Z * Math.Sin(_turn));
                var back = (node.Z * Math.Cos(_turn)) - (node.X * Math.Sin(_turn));
                y = (node.Y * Math.Cos(_tilt)) - (back * Math.Sin(_tilt));
                z = (node.Y * Math.Sin(_tilt)) + (back * Math.Cos(_tilt));
                scale *= 3 * _reach / ((3 * _reach) + z);
            }

            return (new Point((ActualWidth / 2) + _pan.X + (x * scale), (ActualHeight / 2) + _pan.Y + (y * scale)), scale, z);
        }

        protected override void OnRender(DrawingContext drawingContext) {
            var size = RenderSize;
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(size));
            _placed.Clear();
            if (_layout == null || size.Width < 40) {
                return;
            }

            var pen = new HubPlotPen(this, drawingContext, size);
            var focus = _hovered ?? _selected;
            bool Stands(HubUniverseNode node) => focus == null || node == focus || focus.Neighbors.Contains(node);
            var nodes = _layout.Nodes.Select(n => (node: n, place: Project(n))).OrderByDescending(n => n.place.z).ToList();
            var places = nodes.ToDictionary(n => n.node, n => n.place.at);

            foreach (var (node, place) in nodes) {
                foreach (var other in node.Neighbors) {
                    // Each link once, from the inner node outward.
                    if (node.Game != null || (node.Group != null && other.IsUser)) {
                        continue;
                    }

                    var isFocus = focus != null && (node == focus || other == focus);
                    pen.Line(place.at, places[other], pen.Hue(other.Hue), isFocus ? 0.9 : focus == null ? 0.28 : 0.06, isFocus ? 2 : 1);
                }
            }

            var names = new List<(HubUniverseNode node, Point at, double radius)>();
            foreach (var (node, place) in nodes) {
                // A cover stays recognizable when the whole graph is small.
                var radius = Math.Max(node.Game == null ? 9 : 5, node.Radius * Math.Max(place.scale, 0.55));
                var fade = Stands(node) ? GsNetPolyfills.Clamp(0.85 - (place.z / _reach * 0.5), 0.4, 1) : 0.12;
                Draw(pen, node, place.at, radius, fade, node == focus);
                _placed.Add((node, place.at, radius));
                if (Stands(node)) {
                    names.Add((node, place.at, radius));
                }
            }

            if (Options.ShowsNames || focus != null) {
                Write(pen, names, focus);
            }
        }

        private static void Draw(HubPlotPen pen, HubUniverseNode node, Point at, double radius, double opacity, bool isFocus) {
            var circle = new EllipseGeometry(at, radius, radius);
            var hue = node.IsUser ? pen.Accent : pen.Hue(node.Hue);

            // Hides the lines below a see-through circle.
            pen.Shape(circle, pen.Surface);
            if (node.Game is not { } game) {
                pen.Shape(circle, hue, opacity);
                if (node.IsUser) {
                    pen.Shape(new EllipseGeometry(at, radius + 5, radius + 5), null, opacity * 0.5, new Pen(hue, 2));
                }
            }
            else if (Options.ShowsCovers && game.Row.Image is { } image) {
                pen.Shape(circle, new ImageBrush(image) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top }, opacity, new Pen(hue, 2));
            }
            else {
                pen.Shape(circle, hue, opacity * 0.45, new Pen(hue, 1.5));
            }

            if (isFocus) {
                pen.Shape(new EllipseGeometry(at, radius + 4, radius + 4), null, 1, new Pen(pen.Text, 2));
            }
        }

        /// <summary>The groups and the most played games, or all that is linked to the focus. Leaves out what would overlap.</summary>
        private void Write(HubPlotPen pen, List<(HubUniverseNode node, Point at, double radius)> nodes, HubUniverseNode? focus) {
            var top = _layout!.Nodes.Where(n => n.Game != null).OrderByDescending(n => n.Game!.Seconds).Take((int)(RestingNames * Math.Max(1, _zoom * _zoom))).ToHashSet();
            var taken = new List<Rect>();
            foreach (var (node, at, radius) in nodes
                .Where(n => n.node == focus || focus != null || n.node.Game == null || top.Contains(n.node))
                .OrderByDescending(n => n.node == focus)
                .ThenByDescending(n => n.node.Game == null)
                .ThenByDescending(n => n.node.Game?.Seconds ?? n.node.Radius)) {
                var size = node.Game == null ? 13.0 : 11.5;
                var width = Math.Min(170, (node.Name.Length * size * 0.56) + 10);
                var box = new Rect(at.X - (width / 2), at.Y + radius + 3, width, size + 7);
                if (node != focus && taken.Any(t => t.IntersectsWith(box))) {
                    continue;
                }

                taken.Add(box);
                pen.Box(box, pen.Surface, 4, 0.72);
                pen.Write(node.Name, new Point(at.X, box.Top + 2), 0.5, size, pen.Text, width, node.Game == null);
            }
        }

        private HubUniverseNode? Find(Point at) =>
            _placed.LastOrDefault(p => (p.at - at).Length <= p.radius + 3).node;

        protected override void OnMouseMove(MouseEventArgs e) {
            var at = e.GetPosition(this);
            if (e.LeftButton == MouseButtonState.Pressed && IsMouseCaptured) {
                Drag(at);
                return;
            }

            var node = Find(at);
            if (node != _hovered) {
                _hovered = node;
                Cursor = node == null ? Cursors.SizeAll : Cursors.Hand;
                Animate();
                InvalidateVisual();
            }
        }

        private void Drag(Point at) {
            if (!_isDragging && (at - _pressed).Length < 4) {
                return;
            }

            if (!_isDragging) {
                _isDragging = true;

                // In space there is no telling how deep a node should move.
                if (_hovered is { IsUser: false } node && Options.Mode != HubUniverseMode.Space) {
                    _held = Options.Mode == HubUniverseMode.Flat ? node : null;
                    node.IsHeld = true;
                }

                Animate();
            }

            var move = at - _last;
            _last = at;
            if (_hovered is { IsHeld: true } held) {
                held.X += move.X / (_fit * _zoom);
                held.Y += move.Y / (_fit * _zoom);
                _layout!.Warm();
            }
            else if (Options.Mode == HubUniverseMode.Space && Keyboard.Modifiers != ModifierKeys.Shift) {
                _turn += move.X * 0.006;
                _tilt = GsNetPolyfills.Clamp(_tilt + (move.Y * 0.006), -1.4, 1.4);
            }
            else {
                _pan += move;
            }

            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
            Focus();
            _pressed = _last = e.GetPosition(this);
            _hovered = Find(_pressed);
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
            if (!IsMouseCaptured) {
                return;
            }

            var isClick = !_isDragging;
            ReleaseMouseCapture();
            e.Handled = true;
            if (isClick) {
                Selected = Find(e.GetPosition(this)) is { IsUser: false } node ? node : null;
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) {
            if (_hovered != null) {
                _hovered.IsHeld = false;
            }

            _held = null;
            _isDragging = false;
            Animate();
        }

        protected override void OnMouseLeave(MouseEventArgs e) {
            if (!IsMouseCaptured) {
                _hovered = null;
                Animate();
                InvalidateVisual();
            }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e) {
            e.Handled = true;
            var before = _zoom;
            Zoom(e.Delta > 0 ? 1.15 : 1 / 1.15);

            // Keeps what is under the pointer where it is.
            var away = e.GetPosition(this) - new Point(ActualWidth / 2, ActualHeight / 2) - _pan;
            _pan -= away * ((_zoom / before) - 1);
        }

        protected override void OnKeyDown(KeyEventArgs e) {
            var move = e.Key switch {
                Key.Left => new Vector(-1, 0),
                Key.Right => new Vector(1, 0),
                Key.Up => new Vector(0, -1),
                Key.Down => new Vector(0, 1),
                _ => default
            };
            if (move != default) {
                if (Options.Mode == HubUniverseMode.Space) {
                    _turn += move.X * 0.15;
                    _tilt = GsNetPolyfills.Clamp(_tilt + (move.Y * 0.15), -1.4, 1.4);
                }
                else {
                    _pan -= move * 40;
                }

                InvalidateVisual();
            }
            else if (e.Key is Key.Add or Key.OemPlus) {
                Zoom(1.25);
            }
            else if (e.Key is Key.Subtract or Key.OemMinus) {
                Zoom(0.8);
            }
            else if (e.Key == Key.Escape && Selected != null) {
                Selected = null;
            }
            else {
                return;
            }

            e.Handled = true;
        }
    }

    /// <summary>The map with its search, controls and what is selected.</summary>
    internal sealed class HubUniverseView : UserControl {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubUniverse), typeof(HubUniverseView), new PropertyMetadata(null, (o, _) => ((HubUniverseView)o).Build()));

        private const int MaxFound = 8;

        private readonly TextBlock _count = HubBuild.Text(string.Empty, 12, true);
        private readonly StackPanel _controls = new() { Width = 210, Margin = new Thickness(20, 0, 0, 0) };
        private readonly Border _card = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, MaxWidth = 420, Visibility = Visibility.Collapsed };
        private readonly WrapPanel _found = new();
        private readonly TextBox _search = new() { MinHeight = 32, Width = 240, VerticalContentAlignment = VerticalAlignment.Center };

        public HubUniverseView() {
            Map.SelectionChanged += ShowSelection;
            Map.Height = 620;
            AutomationProperties.SetName(Map, Loc.hub_tab_universe());
            AutomationProperties.SetHelpText(Map, Loc.hub_universe_help());
            AutomationProperties.SetName(_search, Loc.hub_universe_search());
            _search.ToolTip = Loc.hub_universe_search();
            _search.TextChanged += (_, _) => ShowFound();

            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            var label = HubBuild.Text(Loc.hub_universe_search(), 12, true);
            label.Margin = new Thickness(0, 0, 10, 0);
            foreach (var child in new UIElement[] { label, _search, Glyph("\uE8A3", Loc.hub_universe_zoom_in(), () => Map.Zoom(1.25)), Glyph("\uE71F", Loc.hub_universe_zoom_out(), () => Map.Zoom(0.8)), Glyph("\uE72C", Loc.hub_universe_reset(), Map.Reset), _count }) {
                ((FrameworkElement)child).VerticalAlignment = VerticalAlignment.Center;
                bar.Children.Add(child);
            }

            _search.Margin = new Thickness(0, 0, 10, 0);
            _count.Margin = new Thickness(12, 0, 0, 0);
            var help = HubBuild.Text(Loc.hub_universe_help(), 12, true);
            help.Margin = new Thickness(0, 8, 0, 0);

            var stage = new Grid();
            stage.Children.Add(Map);
            stage.Children.Add(_card);
            var main = new DockPanel();
            foreach (var part in new UIElement[] { bar, _found }) {
                DockPanel.SetDock(part, Dock.Top);
                main.Children.Add(part);
            }

            DockPanel.SetDock(help, Dock.Bottom);
            main.Children.Add(help);
            main.Children.Add(stage);

            var content = new DockPanel();
            DockPanel.SetDock(_controls, Dock.Right);
            content.Children.Add(_controls);
            content.Children.Add(main);
            Content = content;

            // Below this width the map needs the room more.
            SizeChanged += (_, e) => _controls.Visibility = e.NewSize.Width < 700 ? Visibility.Collapsed : Visibility.Visible;
        }

        public HubUniverse? Data {
            get => (HubUniverse?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        internal HubUniverseMap Map { get; } = new();

        private static HubUniverseOptions Options => HubUniverseOptions.Current;

        private static Button Styled(Button button, string style) {
            button.SetResourceReference(StyleProperty, style);
            return button;
        }

        private static Button Glyph(string glyph, string name, Action click) {
            var button = Styled(new Button { Content = glyph, ToolTip = name, Margin = new Thickness(0, 0, 6, 0) }, "IconButton");
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) => click();
            return button;
        }

        private void Build() {
            if (Data == null) {
                return;
            }

            // A cover arrives a moment after the map is drawn.
            foreach (var row in Data.Covers) {
                row.PropertyChanged += (_, _) => Map.InvalidateVisual();
            }

            _controls.Children.Clear();
            Heading(Loc.hub_filter_show());
            var modes = new StackPanel();
            foreach (var (mode, name) in new[] { (HubUniverseMode.Space, Loc.hub_universe_space()), (HubUniverseMode.Flat, Loc.hub_universe_flat()), (HubUniverseMode.MindMap, Loc.hub_universe_mind_map()) }) {
                var choice = new RadioButton { Content = name, IsChecked = Options.Mode == mode, Margin = new Thickness(0, 0, 0, 6), GroupName = "Universe" };
                choice.SetResourceReference(ForegroundProperty, "TextBrush");
                choice.Checked += (_, _) => {
                    Options.Mode = mode;
                    Map.Reset();
                    Rearrange();
                };
                modes.Children.Add(choice);
            }

            _controls.Children.Add(modes);
            Heading(Loc.hub_universe_display());
            Stepper(Loc.hub_universe_game_count(), () => Options.GameCount, v => Options.GameCount = (int)v, 10, 5, GsNetPolyfills.Clamp(Data.Games.Count, 5, HubUniverseOptions.MaxGames), v => HubFormat.Number(Math.Min(v, Data.Games.Count)));
            Stepper(Loc.hub_universe_min_group(), () => Options.MinGroupSize, v => Options.MinGroupSize = (int)v, 1, 1, 10, v => HubFormat.Number(v));
            Stepper(Loc.hub_universe_game_size(), () => Options.GameSize, v => Options.GameSize = v, 0.25, 0.5, 3, v => HubFormat.Percent(v * 100));
            Switch(Loc.hub_universe_covers(), Options.ShowsCovers, v => Options.ShowsCovers = v);
            Switch(Loc.hub_universe_names(), Options.ShowsNames, v => Options.ShowsNames = v);
            Switch(Loc.hub_universe_show_groups(), Options.ShowsGroups, v => Options.ShowsGroups = v);
            Switch(Loc.hub_universe_by_playtime(), Options.SizeByPlaytime, v => Options.SizeByPlaytime = v);
            Switch(Loc.hub_universe_rotate(), Options.Rotates, v => Options.Rotates = v);
            Rearrange();
        }

        private void Rearrange() {
            Map.Selected = null;
            Map.Layout = HubUniverseLayout.Create(Data!, Options);
            _count.Text = Loc.hub_universe_shown(HubFormat.Number(Map.Layout.GameCount), HubFormat.Number(Data!.Games.Count));
            ShowFound();
        }

        private void Heading(string text) {
            var heading = HubBuild.Text(text, 13, false, true);
            heading.Margin = new Thickness(0, _controls.Children.Count == 0 ? 0 : 14, 0, 8);
            _controls.Children.Add(heading);
        }

        private void Switch(string name, bool value, Action<bool> set) {
            var box = new CheckBox { Content = name, IsChecked = value, Margin = new Thickness(0, 0, 0, 8) };
            box.SetResourceReference(ForegroundProperty, "TextBrush");
            box.Click += (_, _) => {
                set(box.IsChecked == true);
                Rearrange();
            };
            _controls.Children.Add(box);
        }

        private void Stepper(string name, Func<double> get, Action<double> set, double step, double min, double max, Func<double, string> format) {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var value = HubBuild.Text(format(get()), 13);
            value.TextAlignment = TextAlignment.Center;
            value.VerticalAlignment = VerticalAlignment.Center;
            value.MinWidth = 48;
            void Move(double by) {
                set(GsNetPolyfills.Clamp(get() + by, min, max));
                value.Text = format(get());
                Rearrange();
            }

            var label = HubBuild.Text(name, 12.5);
            label.VerticalAlignment = VerticalAlignment.Center;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(Glyph("\uE738", Loc.hub_universe_less(name), () => Move(-step)));
            buttons.Children.Add(value);
            var more = Glyph("\uE710", Loc.hub_universe_more(name), () => Move(step));
            more.Margin = new Thickness(6, 0, 0, 0);
            buttons.Children.Add(more);
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons);
            row.Children.Add(label);
            _controls.Children.Add(row);
        }

        internal IReadOnlyList<HubUniverseNode> Find(string text) => text.Trim().Length == 0
            ? []
            : (Map.Layout?.Nodes ?? [])
                .Where(n => !n.IsUser && CultureInfo.CurrentCulture.CompareInfo.IndexOf(n.Name, text.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
                .Take(MaxFound)
                .ToList();

        private void ShowFound() {
            _found.Children.Clear();
            var found = Find(_search.Text);
            foreach (var node in found) {
                var button = Styled(new Button { Content = node.Name, Margin = new Thickness(0, 0, 8, 8) }, "ActionButton");
                button.Click += (_, _) => {
                    _search.Clear();
                    Map.Selected = node;
                };
                _found.Children.Add(button);
            }

            if (found.Count == 0 && _search.Text.Trim().Length > 0) {
                _found.Children.Add(HubBuild.Text(Loc.hub_universe_not_found(), 12.5, true));
            }
        }

        private void ShowSelection(HubUniverseNode? node) {
            _card.Visibility = node == null ? Visibility.Collapsed : Visibility.Visible;
            if (node == null) {
                return;
            }

            _card.SetResourceReference(StyleProperty, "Card");
            _card.SetResourceReference(Border.BorderBrushProperty, "NormalBorderBrush");
            _card.BorderThickness = new Thickness(1);
            _card.Padding = new Thickness(16, 12, 16, 12);
            var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (node.Open is { } open) {
                var show = Styled(new Button { Content = node.Game != null ? Loc.hub_open_game() : Loc.hub_universe_view_games() }, "PrimaryButton");
                show.Click += (_, _) => HubRequestArgs.Raise(this, open);
                buttons.Children.Add(show);
            }

            var close = Styled(new Button { Content = Loc.hub_universe_clear(), Margin = new Thickness(8, 0, 0, 0) }, "ActionButton");
            close.Click += (_, _) => Map.Selected = null;
            buttons.Children.Add(close);
            var content = new StackPanel();
            content.Children.Add(HubBuild.Text(node.Name, 16, false, true));
            content.Children.Add(HubBuild.Text(node.Detail, 12.5, true));
            content.Children.Add(buttons);
            _card.Child = content;
        }
    }
}
