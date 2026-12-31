#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>A piece of evidence. A game shows its cover, everything else its text.</summary>
    /// <param name="Picture">Holds the cover. Null for a note without a game.</param>
    internal sealed record HubBoardNote(string Id, string Title, string Text, string Color, double Turn, HubRow? Picture);

    /// <summary>The dossier as a detective's cork board.</summary>
    internal sealed record HubBoard(
        IReadOnlyList<HubBoardNote> Notes,
        IReadOnlyList<(string from, string to)> Links,
        string Owner,
        string? OwnerImage,
        string? Date) : IHubCovers {
        public IEnumerable<HubRow> Covers => Notes.Select(n => n.Picture).OfType<HubRow>();

        /// <summary>Finds the covers that others may see, by the note's id. Without it an image of the board shows none.</summary>
        public Func<CancellationToken, Task<Dictionary<string, string>>>? FindShareable { get; init; }
    }

    /// <summary>The report as a sheet of paper in a folder.</summary>
    internal sealed record HubPaper(string Title, string Text);

    /// <summary>The colors of paper, cork and yarn. They stay the same in every theme.</summary>
    internal static class HubPaint {
        public static readonly Brush Ink = Solid("#292524");
        public static readonly Brush PaleInk = Solid("#57534E");
        public static readonly Brush Yarn = Solid("#8B0000");
        public static readonly Brush Pin = Solid("#DC2626");
        public static readonly Brush PinEdge = Solid("#7F1D1D");
        public static readonly Brush Tape = Solid("#80FFFFD2");
        public static readonly Brush Photo = Solid("#FFFDF8");
        public static readonly Brush Folder = Solid("#C4A46C");
        public static readonly Brush FolderEdge = Solid("#A8884E");
        public static readonly Brush Sheet = Solid("#F5F0E8");
        public static readonly FontFamily Typewriter = new("Courier New");

        public static Brush Note(string color) => color switch {
            "yellow" => Yellow,
            "blue" => Blue,
            "green" => Green,
            _ => Gray
        };

        private static readonly Brush Yellow = Solid("#FDF0BE");
        private static readonly Brush Blue = Solid("#C3E5F8");
        private static readonly Brush Green = Solid("#B9EED2");
        private static readonly Brush Gray = Solid("#E9E6E3");

        public static Brush Solid(string color) {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }

        /// <summary>In handwriting, unless a font is given.</summary>
        public static TextBlock Write(string text, double size, Brush? brush = null, FontFamily? font = null, bool isBold = false) {
            var block = new TextBlock {
                Text = text,
                FontSize = size,
                Foreground = brush ?? Ink,
                FontWeight = isBold ? FontWeights.Bold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap
            };
            if (font != null) {
                block.FontFamily = font;
            }
            else {
                block.SetResourceReference(TextBlock.FontFamilyProperty, HubHandwriting.Key);
            }

            return block;
        }
    }

    /// <summary>The font of the dossier, one of those that come with Windows.</summary>
    internal static class HubHandwriting {
        public const string Key = "HubHandwriting";

        // Office brings the last one.
        private static readonly string[] Names = ["Segoe Print", "Ink Free", "Segoe Script", "Comic Sans MS", "Bradley Hand ITC"];
        private static readonly Lazy<IReadOnlyList<string>> Installed = new(() => {
            var all = new HashSet<string>(Fonts.SystemFontFamilies.Select(f => f.Source), StringComparer.OrdinalIgnoreCase);
            return Names.Where(n => all.Contains(n)).ToList();
        });

        private static string _chosen = Names[0];

        /// <summary>Lets the texts within an element use the font.</summary>
        public static void Apply(FrameworkElement element) => element.Resources[Key] = new FontFamily($"{_chosen}, Comic Sans MS");

        /// <summary>A choice of fonts, or null without any to choose from.</summary>
        public static ComboBox? Choice(FrameworkElement element) {
            if (Installed.Value.Count < 2) {
                return null;
            }

            var choice = new ComboBox { MinWidth = 150, MinHeight = 32, Margin = new Thickness(0, 0, 8, 0), ToolTip = Loc.hub_board_font(), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(choice, Loc.hub_board_font());
            foreach (var name in Installed.Value) {
                choice.Items.Add(new ComboBoxItem { Content = name, FontFamily = new FontFamily(name), Tag = name });
            }

            choice.SelectedIndex = Math.Max(0, Installed.Value.ToList().IndexOf(_chosen));
            choice.SelectionChanged += (_, _) => {
                if (choice.SelectedItem is ComboBoxItem { Tag: string name }) {
                    _chosen = name;
                    Apply(element);
                }
            };
            return choice;
        }
    }

    /// <summary>Shows a <see cref="HubBoard"/>. The user can enlarge, move and magnify its notes, and save it as a picture.</summary>
    internal sealed class HubBoardView : UserControl {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubBoard), typeof(HubBoardView), new PropertyMetadata(null, (o, _) => ((HubBoardView)o).Build()));

        private const double BoardWidth = 1180;
        private const double BoardHeight = 780;
        private const double Margins = 0.11;
        private const double LensSize = 190;
        private const double LensZoom = 2;

        private readonly Dictionary<string, (FrameworkElement element, Point at)> _notes = [];
        private readonly List<(string id, Border frame)> _photos = [];
        private readonly List<(Line shadow, Line yarn, Ellipse pin, string from, string to)> _yarn = [];
        internal FrameworkElement Board => _board;
        private readonly Canvas _board = new() { Width = BoardWidth, Height = BoardHeight, ClipToBounds = true };
        private readonly Grid _stage = new() { Width = BoardWidth, Height = BoardHeight };
        private readonly Grid _enlarged = new() { Visibility = Visibility.Collapsed };
        private readonly Border _lens = new() {
            Width = LensSize,
            Height = LensSize,
            CornerRadius = new CornerRadius(LensSize / 2),
            BorderBrush = HubPaint.FolderEdge,
            BorderThickness = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };

        private readonly GsHubFullscreen _fullscreen;
        private bool _magnifies;
        private FrameworkElement? _moved;
        private Point _pressed;
        private bool _isDragging;

        public HubBoardView() {
            _stage.Children.Add(_board);
            _stage.Children.Add(_lens);
            _stage.Children.Add(_enlarged);
            _board.MouseMove += (_, e) => MoveLens(e.GetPosition(_board));
            _board.MouseLeave += (_, _) => _lens.Visibility = Visibility.Collapsed;

            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            var magnifier = new CheckBox { Content = Loc.hub_board_magnifier(), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            magnifier.SetResourceReference(ForegroundProperty, "TextBrush");
            magnifier.Click += (_, _) => _magnifies = magnifier.IsChecked == true;
            bar.Children.Add(magnifier);
            bar.Children.Add(Button(Loc.hub_board_tidy(), Tidy));
            HubHandwriting.Apply(_stage);
            if (HubHandwriting.Choice(_stage) is { } fonts) {
                bar.Children.Add(fonts);
            }

            _fullscreen = new GsHubFullscreen(this, () => {
                var wasEnlarged = IsEnlarged;
                Close();
                return wasEnlarged;
            });
            bar.Children.Add(Button(Loc.hub_board_save(), () => _fullscreen.Request(GsHubShell.SaveImage(Loc.hub_board_save(), DrawAsync, "game-scrobbler-dossier.png"))));
            bar.Children.Add(Button(Loc.hub_copy_image(), () => _fullscreen.Request(GsHubShell.CopyImage(ct => HubImage.ReadAsync(DrawAsync, ct), Loc.hub_error_image()))));
            bar.Children.Add(Button(Loc.hub_dossier_caption(), () => _fullscreen.Request(GsHubShell.Copy(Loc.hub_dossier_caption_text(GsHubShell.Site)))));
            var expand = Button(Loc.hub_fullscreen(), _fullscreen.Open);
            bar.Children.Add(expand);
            var help = HubBuild.Text(Loc.hub_board_help(), 12, true);
            help.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(help);

            var fitted = new Viewbox { Child = _stage, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            _fullscreen.Changed += () => {
                expand.Visibility = _fullscreen.IsOpen ? Visibility.Collapsed : Visibility.Visible;
                fitted.StretchDirection = _fullscreen.IsOpen ? StretchDirection.Both : StretchDirection.DownOnly;
            };
            var content = new DockPanel();
            DockPanel.SetDock(bar, Dock.Top);
            content.Children.Add(bar);
            content.Children.Add(fitted);
            Content = content;
        }

        public HubBoard? Data {
            get => (HubBoard?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        internal GsHubFullscreen Fullscreen => _fullscreen;
        internal bool IsEnlarged => _enlarged.Visibility == Visibility.Visible;
        internal IReadOnlyDictionary<string, (FrameworkElement element, Point at)> Notes => _notes;

        private static Button Button(string text, Action click) {
            var button = new Button { Content = text };
            button.SetResourceReference(StyleProperty, "ActionButton");
            button.Click += (_, _) => click();
            return button;
        }

        private void Build() {
            _board.Children.Clear();
            _notes.Clear();
            _photos.Clear();
            _yarn.Clear();
            if (Data is not { } data) {
                return;
            }

            AutomationProperties.SetName(this, Loc.hub_tab_dossier());
            _board.Background = Cork();
            Decorate(data);
            foreach (var (from, to) in data.Links.Where(l => data.Notes.Any(n => n.Id == l.from) && data.Notes.Any(n => n.Id == l.to))) {
                AddYarn(from, to);
            }

            // What nothing leads to belongs to the person in the middle.
            foreach (var note in data.Notes.Where(n => !data.Links.Any(l => l.from == n.Id || l.to == n.Id))) {
                AddYarn(string.Empty, note.Id);
            }

            Pin(string.Empty, Owner(data), new Point(BoardWidth / 2, BoardHeight / 2), false);
            foreach (var note in data.Notes) {
                Pin(note.Id, note.Picture == null ? Paper(note) : Photo(note), default, true);
            }

            Tidy();
        }

        [SuppressMessage("Security", "S2245:Using pseudorandom number generators (PRNGs) is security-sensitive", Justification = "Only places the specks of a drawn cork board, the same way each time.")]
        private static DrawingBrush Cork() {
            var grain = new DrawingGroup();
            grain.Children.Add(new GeometryDrawing(new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString("#C49A6C"), (Color)ColorConverter.ConvertFromString("#A87642"), 60), null, new RectangleGeometry(new Rect(0, 0, BoardWidth, BoardHeight))));

            // Always the same grain, so the board does not flicker when it is drawn again.
            var random = new Random(7);
            foreach (var color in new[] { "#30784A1E", "#28FFE0B0", "#40603810" }) {
                var specks = new GeometryGroup();
                for (var i = 0; i < 900; i++) {
                    var size = 0.8 + (random.NextDouble() * 2.4);
                    specks.Children.Add(new EllipseGeometry(new Point(random.NextDouble() * BoardWidth, random.NextDouble() * BoardHeight), size * 1.5, size));
                }

                grain.Children.Add(new GeometryDrawing(HubPaint.Solid(color), null, specks));
            }

            var shade = new RadialGradientBrush { RadiusX = 0.75, RadiusY = 0.75 };
            shade.GradientStops.Add(new GradientStop(Colors.Transparent, 0.55));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(100, 0, 0, 0), 1));
            grain.Children.Add(new GeometryDrawing(shade, null, new RectangleGeometry(new Rect(0, 0, BoardWidth, BoardHeight))));
            grain.Freeze();
            var brush = new DrawingBrush(grain) { Stretch = Stretch.Fill };
            RenderOptions.SetCachingHint(brush, CachingHint.Cache);
            return brush;
        }

        private void Decorate(HubBoard data) {
            foreach (var (x, y, size) in new[] { (0.1, 0.8, 120), (0.82, 0.22, 100), (0.55, 0.9, 110) }) {
                Put(new Ellipse { Width = size, Height = size, Stroke = HubPaint.Solid("#26654321"), StrokeThickness = 7 }, new Point(x * BoardWidth, y * BoardHeight));
            }

            var stamp = new Border {
                BorderBrush = HubPaint.Pin,
                BorderThickness = new Thickness(4),
                Padding = new Thickness(16, 4, 16, 4),
                Opacity = 0.35,
                RenderTransform = new RotateTransform(-12),
                Child = HubPaint.Write(Loc.hub_board_classified(), 28, HubPaint.Pin, HubPaint.Typewriter, true)
            };
            Put(stamp, new Point(BoardWidth * 0.8, BoardHeight * 0.11));

            var header = new DockPanel { Width = BoardWidth, Background = HubPaint.Solid("#99000000") };
            var date = HubPaint.Write(data.Date ?? string.Empty, 13, HubPaint.Solid("#D6D3D1"), HubPaint.Typewriter);
            date.Margin = new Thickness(0, 7, 16, 7);
            DockPanel.SetDock(date, Dock.Right);
            header.Children.Add(date);
            var title = HubPaint.Write(Loc.hub_board_case(), 13, HubPaint.Solid("#F87171"), HubPaint.Typewriter, true);
            title.Margin = new Thickness(16, 7, 0, 7);
            header.Children.Add(title);
            _board.Children.Add(header);
        }

        /// <summary>Centers an element on a point once its size is known.</summary>
        private void Put(FrameworkElement element, Point at) {
            element.IsHitTestVisible = false;
            _board.Children.Add(element);
            element.SizeChanged += (_, _) => Center(element, at);
        }

        private static void Center(FrameworkElement element, Point at) {
            Canvas.SetLeft(element, at.X - (element.ActualWidth / 2));
            Canvas.SetTop(element, at.Y - (element.ActualHeight / 2));
        }

        private void AddYarn(string from, string to) {
            var shadow = new Line { Stroke = Brushes.Black, Opacity = 0.18, StrokeThickness = 4, IsHitTestVisible = false };
            var yarn = new Line { Stroke = HubPaint.Yarn, StrokeThickness = 2, IsHitTestVisible = false };
            _board.Children.Add(shadow);
            _board.Children.Add(yarn);
            _yarn.Add((shadow, yarn, new Ellipse { Width = 9, Height = 9, Fill = HubPaint.Pin, Stroke = HubPaint.PinEdge, IsHitTestVisible = false }, from, to));
        }

        private void Pin(string id, FrameworkElement element, Point at, bool canMove) {
            _notes[id] = (element, at);
            _board.Children.Add(element);
            element.SizeChanged += (_, _) => Center(element, _notes[id].at);
            if (!canMove) {
                return;
            }

            element.Cursor = Cursors.Hand;
            element.Focusable = true;
            element.MouseLeftButtonDown += (_, e) => {
                _moved = element;
                _isDragging = false;
                _pressed = e.GetPosition(_board);
                element.CaptureMouse();
                e.Handled = true;
            };
            element.MouseMove += (_, e) => Drag(id, e.GetPosition(_board));
            element.MouseLeftButtonUp += (_, e) => {
                var isClick = _moved == element && !_isDragging;
                element.ReleaseMouseCapture();
                e.Handled = true;
                if (isClick) {
                    Enlarge(id);
                }
            };
            element.LostMouseCapture += (_, _) => _moved = null;
            element.KeyDown += (_, e) => {
                if (e.Key is Key.Enter or Key.Space) {
                    e.Handled = true;
                    Enlarge(id);
                }
            };
        }

        private void Drag(string id, Point pointer) {
            if (_moved != _notes[id].element || (!_isDragging && (pointer - _pressed).Length < 5)) {
                return;
            }

            _isDragging = true;
            var at = _notes[id].at + (pointer - _pressed);
            _pressed = pointer;
            Move(id, new Point(GsNetPolyfills.Clamp(at.X, 60, BoardWidth - 60), GsNetPolyfills.Clamp(at.Y, 60, BoardHeight - 60)));
        }

        private void Move(string id, Point at) {
            var element = _notes[id].element;
            _notes[id] = (element, at);
            Center(element, at);
            foreach (var (shadow, yarn, _, from, to) in _yarn.Where(y => y.from == id || y.to == id)) {
                var (a, b) = (_notes[from].at, _notes[to].at);
                (yarn.X1, yarn.Y1, yarn.X2, yarn.Y2) = (a.X, a.Y, b.X, b.Y);
                (shadow.X1, shadow.Y1, shadow.X2, shadow.Y2) = (a.X + 2, a.Y + 4, b.X + 2, b.Y + 4);
            }
        }

        /// <summary>Puts the notes back in rings around the middle.</summary>
        internal void Tidy() {
            if (Data is not { } data) {
                return;
            }

            const int PerRing = 10;
            for (var i = 0; i < data.Notes.Count; i++) {
                var ring = i / PerRing;
                var inRing = Math.Min(PerRing, data.Notes.Count - (ring * PerRing));
                var angle = (((i % PerRing) + (ring * 0.5)) * 2 * Math.PI / inRing) - (Math.PI / 2);
                var reach = 0.39 - (ring * 0.17);
                Move(data.Notes[i].Id, new Point(
                    GsNetPolyfills.Clamp(0.5 + (Math.Cos(angle) * reach), Margins, 1 - Margins) * BoardWidth,
                    GsNetPolyfills.Clamp(0.51 + (Math.Sin(angle) * reach * 0.86), 0.17, 0.85) * BoardHeight));
            }
        }

        private static Border Owner(HubBoard data) {
            var content = new StackPanel();
            var owner = new HubRow(data.Owner, ImageUrl: data.OwnerImage);
            var photo = new Border {
                Width = 92,
                Height = 92,
                BorderBrush = HubPaint.PaleInk,
                BorderThickness = new Thickness(2),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            owner.PropertyChanged += (_, _) => {
                photo.Background = new ImageBrush(owner.Image) { Stretch = Stretch.UniformToFill };
                photo.Visibility = Visibility.Visible;
            };

            // Reading it starts the download.
            _ = owner.Image;
            content.Children.Add(photo);

            var name = HubPaint.Write(data.Owner, 17, Brushes.White, HubPaint.Typewriter, true);
            name.TextAlignment = TextAlignment.Center;
            content.Children.Add(name);
            return new Border {
                Background = HubPaint.Solid("#F2292524"),
                BorderBrush = HubPaint.PaleInk,
                BorderThickness = new Thickness(2),
                Padding = new Thickness(14),
                MaxWidth = 220,
                Child = content
            };
        }

        private static Grid Sheet(HubBoardNote note, double width, UIElement content, Brush paper) {
            var sheet = new Grid {
                Width = width,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(note.Turn),
                ToolTip = note.Title
            };
            sheet.Children.Add(new Border { Background = Brushes.Black, Opacity = 0.22, Margin = new Thickness(4, 6, -4, -6) });
            sheet.Children.Add(new Border { Background = paper, Padding = new Thickness(10), Child = content });
            AutomationProperties.SetName(sheet, note.Title);
            AutomationProperties.SetHelpText(sheet, note.Text);
            return sheet;
        }

        private static Grid Paper(HubBoardNote note) {
            var content = new StackPanel { Margin = new Thickness(2, 6, 2, 2) };
            var title = HubPaint.Write(note.Title, 13, isBold: true);
            title.MaxHeight = 48;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            content.Children.Add(title);
            var text = HubPaint.Write(HubFormat.PlainText(note.Text), 11.5);
            text.MaxHeight = 92;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            content.Children.Add(text);
            var sheet = Sheet(note, 164, content, HubPaint.Note(note.Color));
            sheet.Children.Add(new Ellipse {
                Width = 15,
                Height = 15,
                Fill = HubPaint.Pin,
                Stroke = HubPaint.PinEdge,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -6, 0, 0)
            });
            return sheet;
        }

        private Grid Photo(HubBoardNote note) {
            var content = new StackPanel();
            var picture = Picture(note, 112, 150);
            _photos.Add((note.Id, picture));
            content.Children.Add(picture);
            var title = HubPaint.Write(note.Picture!.Title, 11.5, isBold: true);
            title.TextAlignment = TextAlignment.Center;
            title.MaxHeight = 34;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.Margin = new Thickness(0, 5, 0, 0);
            content.Children.Add(title);
            var sheet = Sheet(note, 132, content, HubPaint.Photo);
            foreach (var (side, turn) in new[] { (HorizontalAlignment.Left, -18), (HorizontalAlignment.Right, 15) }) {
                sheet.Children.Add(new Border {
                    Width = 46,
                    Height = 14,
                    Background = HubPaint.Tape,
                    HorizontalAlignment = side,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(-4, -5, -4, 0),
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = new RotateTransform(turn)
                });
            }

            return sheet;
        }

        private static TextBlock Missing() {
            var missing = HubPaint.Write(Loc.hub_board_missing(), 11, HubPaint.Solid("#D6D3D1"), HubPaint.Typewriter, true);
            missing.TextAlignment = TextAlignment.Center;
            missing.VerticalAlignment = VerticalAlignment.Center;
            return missing;
        }

        /// <summary>The cover, or that there is none. It arrives a moment later.</summary>
        private static Border Picture(HubBoardNote note, double width, double height) {
            var frame = new Border { Width = width, Height = height, Background = HubPaint.PaleInk };
            var missing = Missing();
            void Show() {
                if (note.Picture!.Image is { } image) {
                    frame.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                    frame.Child = null;
                }
                else {
                    frame.Child = missing;
                }
            }

            note.Picture!.PropertyChanged += (_, _) => Show();
            Show();
            return frame;
        }

        internal void Enlarge(string id) {
            if (Data?.Notes.FirstOrDefault(n => n.Id == id) is not { } note) {
                return;
            }

            _lens.Visibility = Visibility.Collapsed;
            _enlarged.Children.Clear();
            var shade = new Border { Background = Brushes.Black, Opacity = 0.6 };
            shade.MouseLeftButtonUp += (_, _) => Close();
            _enlarged.Children.Add(shade);

            var text = new StackPanel { Margin = new Thickness(24) };
            text.Children.Add(HubPaint.Write(note.Title, 24, isBold: true));
            if (note.Picture is { } game && game.Title != note.Title) {
                text.Children.Add(HubPaint.Write(game.Title, 16, HubPaint.PaleInk));
            }

            var body = HubPaint.Write(HubFormat.PlainText(note.Text), 17);
            body.Margin = new Thickness(0, 10, 0, 18);
            text.Children.Add(body);
            var buttons = new WrapPanel();
            Button Choice(string name, Action click) {
                var button = HubBuild.Plain(HubPaint.Write(name, 15, HubPaint.Yarn, isBold: true), click, name);
                button.Margin = new Thickness(0, 0, 22, 0);
                buttons.Children.Add(button);
                return button;
            }

            var close = Choice(Loc.hub_universe_clear(), Close);
            if (note.Picture?.Open is { } open) {
                Choice(Loc.hub_open_game(), () => HubRequestArgs.Raise(this, open));
            }

            text.Children.Add(buttons);
            var content = new DockPanel();
            if (note.Picture != null) {
                var picture = Picture(note, 225, 300);
                picture.Margin = new Thickness(24, 24, 0, 24);
                picture.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(picture, Dock.Left);
                content.Children.Add(picture);
            }

            content.Children.Add(new ScrollViewer { Content = text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            _enlarged.Children.Add(new Border {
                Background = note.Picture == null ? HubPaint.Note(note.Color) : HubPaint.Photo,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 760,
                MaxHeight = BoardHeight - 80,
                Child = content
            });
            _enlarged.Visibility = Visibility.Visible;
            _ = close.Focus();
        }

        private void Close() => _enlarged.Visibility = Visibility.Collapsed;

        protected override void OnKeyDown(KeyEventArgs e) {
            if (e.Key == Key.Escape && IsEnlarged) {
                e.Handled = true;
                Close();
            }
        }

        private void MoveLens(Point at) {
            if (!_magnifies || _moved != null) {
                _lens.Visibility = Visibility.Collapsed;
                return;
            }

            var shown = LensSize / LensZoom;
            _lens.Background = new VisualBrush(_board) {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(at.X - (shown / 2), at.Y - (shown / 2), shown, shown)
            };
            _lens.Margin = new Thickness(at.X - (LensSize / 2), at.Y - (LensSize / 2), 0, 0);
            _lens.Visibility = Visibility.Visible;
        }

        internal async Task<BitmapSource> DrawAsync(CancellationToken cancellationToken) {
            var shareable = Data?.FindShareable is { } find ? await find(cancellationToken) : new Dictionary<string, string>();

            // Not the photos on screen, which can be covers from Playnite that nobody checked.
            var rows = shareable.ToDictionary(s => s.Key, s => new HubRow(s.Key, ImageUrl: s.Value, IsGame: true) { IsForOthers = true });
            await HubImage.WaitForAsync(rows.Values, cancellationToken);
            return Draw(rows.Where(r => r.Value.Image != null).ToDictionary(r => r.Key, r => r.Value.Image!));
        }

        /// <summary>Shows only these covers while it draws, so the board on screen does not change.</summary>
        internal BitmapSource Draw(Dictionary<string, ImageSource> covers) {
            var shown = _photos.Select(p => (p.frame, background: p.frame.Background, child: p.frame.Child)).ToList();
            try {
                foreach (var (id, frame) in _photos) {
                    var cover = covers.TryGetValue(id, out var found) ? found : null;
                    frame.Background = cover == null ? HubPaint.PaleInk : new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
                    frame.Child = cover == null ? Missing() : null;
                }

                return HubImage.Draw(_board, 1.5);
            }
            finally {
                foreach (var (frame, background, child) in shown) {
                    frame.Background = background;
                    frame.Child = child;
                }
            }
        }
    }

    /// <summary>Shows a <see cref="HubPaper"/>.</summary>
    internal sealed class HubPaperView : UserControl {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubPaper), typeof(HubPaperView), new PropertyMetadata(null, (o, _) => ((HubPaperView)o).Build()));

        private readonly StackPanel _paper = new() { MaxWidth = 940, HorizontalAlignment = HorizontalAlignment.Left };
        private readonly GsHubFullscreen _fullscreen;

        public HubPaperView() {
            HubHandwriting.Apply(_paper);
            _fullscreen = new GsHubFullscreen(this, () => false);
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            if (HubHandwriting.Choice(_paper) is { } fonts) {
                bar.Children.Add(fonts);
            }

            var expand = new Button { Content = Loc.hub_fullscreen() };
            expand.SetResourceReference(StyleProperty, "ActionButton");
            expand.Click += (_, _) => _fullscreen.Open();
            bar.Children.Add(expand);
            var frame = new Border { Child = _paper };

            // Only there, because on the page it would take the mouse wheel.
            var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _fullscreen.Changed += () => {
                expand.Visibility = _fullscreen.IsOpen ? Visibility.Collapsed : Visibility.Visible;
                frame.Child = null;
                scroller.Content = _fullscreen.IsOpen ? _paper : null;
                frame.Child = _fullscreen.IsOpen ? scroller : _paper;
                _paper.HorizontalAlignment = _fullscreen.IsOpen ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            };
            var content = new DockPanel();
            DockPanel.SetDock(bar, Dock.Top);
            content.Children.Add(bar);
            content.Children.Add(frame);
            Content = content;
        }

        internal GsHubFullscreen Fullscreen => _fullscreen;

        public HubPaper? Data {
            get => (HubPaper?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        private void Build() {
            _paper.Children.Clear();
            if (Data == null) {
                return;
            }

            var tab = new Border {
                Background = HubPaint.Folder,
                CornerRadius = new CornerRadius(8, 8, 0, 0),
                Padding = new Thickness(16, 7, 16, 7),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = HubPaint.Write(Data.Title, 13, isBold: true)
            };
            var sheet = new Border {
                Background = HubPaint.Sheet,
                Padding = new Thickness(56, 34, 44, 34),
                Child = new HubMarkdownView { Text = Data.Text, Resources = Ink() }
            };
            sheet.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, HubHandwriting.Key);
            var margin = new Border { Width = 1, Background = HubPaint.Solid("#4DDC5050"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(42, 0, 0, 0) };
            var page = new Grid { Margin = new Thickness(16) };
            page.Children.Add(sheet);
            page.Children.Add(margin);
            _paper.Children.Add(tab);
            _paper.Children.Add(new Border {
                Background = HubPaint.Folder,
                BorderBrush = HubPaint.FolderEdge,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(0, 8, 8, 8),
                Child = page
            });
        }

        /// <summary>Paper stays light in a dark theme, so its text must be dark.</summary>
        private static ResourceDictionary Ink() => new() {
            ["TextBrush"] = HubPaint.Ink,
            ["TextBrushDarker"] = HubPaint.PaleInk,
            ["GlyphBrush"] = HubPaint.Yarn,
            ["NormalBorderBrush"] = HubPaint.FolderEdge
        };
    }
}
