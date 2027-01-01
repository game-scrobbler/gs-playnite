#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>How a <see cref="HubSlide"/> is laid out.</summary>
    internal enum HubScene {
        /// <summary>A large figure or statement, with covers beside it.</summary>
        Figure,

        /// <summary>The opening: the figure in several colors.</summary>
        Intro,

        /// <summary>One game, in front of its own cover.</summary>
        Game,

        /// <summary>Games from first to last, by <see cref="HubRow.Progress"/>.</summary>
        Ranking,

        /// <summary>A column for each of the cards, filled with its cover.</summary>
        Columns,

        /// <summary>A symbol and a name.</summary>
        Persona,

        /// <summary>The bars as bubbles.</summary>
        Bubbles,

        /// <summary>Shares of a whole.</summary>
        Shares,

        /// <summary>A colored card for each fact.</summary>
        Cards,

        /// <summary>The closing: a statement above the cards, with covers below.</summary>
        Outro
    }

    /// <summary>A question to answer before the slide shows. <paramref name="Answer"/> is the right option's index.</summary>
    internal sealed record HubQuiz(string Question, IReadOnlyList<string> Options, int Answer) {
        /// <summary>The games to choose from, one for each option, when the options are games.</summary>
        public IReadOnlyList<HubRow> Pictures { get; init; } = [];
    }

    internal sealed record HubSlide(string Overline, string Title) : IHubCovers {
        public HubScene Scene { get; init; }

        /// <summary>A figure shown larger than the title.</summary>
        public string? Figure { get; init; }

        /// <summary>Counts up to the figure. Without it the figure appears at once.</summary>
        public double Count { get; init; }
        public Func<double, string>? CountText { get; init; }
        public string? Text { get; init; }
        public IReadOnlyList<string> Chips { get; init; } = [];
        public IReadOnlyList<HubRow> Pictures { get; init; } = [];
        public IReadOnlyList<HubRow> Cards { get; init; } = [];
        public IReadOnlyList<HubBar> Bars { get; init; } = [];
        public IReadOnlyList<HubSlice> Slices { get; init; } = [];

        /// <summary>From the icon font.</summary>
        public string? Glyph { get; init; }

        /// <summary>The slide's main color, a number of <see cref="HubHue"/>.</summary>
        public int Hue { get; init; }
        public HubQuiz? Quiz { get; init; }

        public IEnumerable<HubRow> Covers => Pictures.Concat(Cards).Concat(Quiz?.Pictures ?? []);
    }

    /// <summary>A slide on its own, as a part of a page.</summary>
    internal sealed record HubBanner(HubSlide Slide) : IHubCovers {
        public IEnumerable<HubRow> Covers => Slide.Covers;
    }

    /// <summary>A text that can count up to its figure.</summary>
    internal sealed class HubCounter : TextBlock {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            nameof(Value), typeof(double), typeof(HubCounter), new PropertyMetadata(0d, (o, e) => ((HubCounter)o).Show((double)e.NewValue)));

        private readonly HubSlide _slide;

        public HubCounter(HubSlide slide) {
            _slide = slide;
            Text = slide.Figure ?? string.Empty;
        }

        public double Value {
            get => (double)GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }

        // The last step is the slide's own text, so that rounding never changes what it says.
        private void Show(double value) =>
            Text = value >= _slide.Count || _slide.CountText == null ? _slide.Figure ?? string.Empty : _slide.CountText(value);

        public void Start() {
            if (_slide.CountText != null && _slide.Count > 0) {
                BeginAnimation(ValueProperty, new DoubleAnimation(0, _slide.Count, TimeSpan.FromMilliseconds(1100)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
        }
    }

    /// <summary>
    /// Shows a <see cref="HubSlide"/> in front of a colored backdrop: a step of a story, or on
    /// its own as a banner on a page.
    /// </summary>
    internal sealed class HubSceneView : Grid {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubSlide), typeof(HubSceneView), new PropertyMetadata(null, (o, _) => ((HubSceneView)o).Build(false)));

        private const double Radius = 12;
        private const double WideFrom = 680;
        private const double AssumedWidth = 960;
        private const double MaxContentWidth = 1080;
        private const double MonthHeight = 210;

        private readonly Grid _backdrop = new() { IsHitTestVisible = false };
        private readonly Border _content = new();
        private readonly List<TranslateTransform> _glows = [];
        private double _builtFor;
        private int _entered;
        private bool _animates;

        public HubSceneView() {
            Children.Add(_backdrop);
            Children.Add(_content);
            IsVisibleChanged += (_, _) => Drift();
        }

        public HubSlide? Data {
            get => (HubSlide?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        /// <summary>The space around the content.</summary>
        public Thickness Inset {
            get => _content.Padding;
            set => _content.Padding = value;
        }

        /// <summary>How round the corners are.</summary>
        public double Corner { get; init; } = Radius;

        /// <summary>Set while the slide's question is asked instead. Gets the option, or -1 to skip.</summary>
        internal Action<int>? OnAnswer { get; set; }

        /// <summary>How the question was answered.</summary>
        internal string? Result { get; set; }
        internal bool IsRight { get; set; }

        private double Available => Math.Min(MaxContentWidth, Math.Max(200, (!double.IsNaN(Width) ? Width : ActualWidth > 0 ? ActualWidth : AssumedWidth) - Inset.Left - Inset.Right));
        private bool IsWide => Available >= WideFrom;

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo) {
            base.OnRenderSizeChanged(sizeInfo);
            Clip = new RectangleGeometry(new Rect(RenderSize), Corner, Corner);

            // Sizes of text and covers follow the width, but not every pixel of a drag needs new ones.
            if (Data != null && Math.Abs(Available - _builtFor) > 40) {
                Build(false);
            }
        }

        internal void Build(bool animates) {
            if (Data is not { } slide) {
                return;
            }

            _animates = animates && IsVisible && SystemParameters.ClientAreaAnimation;
            _entered = 0;
            _builtFor = Available;
            var isAsking = OnAnswer != null && slide.Quiz != null;
            Paint(slide, isAsking);
            var content = isAsking ? Question(slide.Quiz!) : Scene(slide);
            content.MaxWidth = MaxContentWidth;
            content.VerticalAlignment = VerticalAlignment.Center;
            _content.Child = content;
        }

        private FrameworkElement Scene(HubSlide slide) => slide.Scene switch {
            HubScene.Game => Game(slide),
            HubScene.Ranking => Ranking(slide),
            HubScene.Columns => Columns(slide),
            HubScene.Persona => Persona(slide),
            HubScene.Bubbles => Bubbles(slide),
            HubScene.Shares => Shares(slide),
            HubScene.Cards => Facts(slide),
            HubScene.Outro => Outro(slide),
            _ => Figure(slide)
        };

        private Brush Hue(int index) => HubPlotPen.Hue(this, index);

        private Color HueColor(int index) => ((SolidColorBrush)Hue(index)).Color;

        private static Color Clear(Color color) => Color.FromArgb(0, color.R, color.G, color.B);

        private void Paint(HubSlide slide, bool isAsking) {
            _backdrop.Children.Clear();
            _glows.Clear();
            var surface = new Border();
            surface.SetResourceReference(Border.BackgroundProperty, "GridItemBackgroundBrush");
            _backdrop.Children.Add(surface);

            // Not behind the question, which it would answer.
            if (slide.Scene == HubScene.Game && !isAsking && slide.Pictures.Count > 0) {
                _backdrop.Children.Add(new Border {
                    Margin = new Thickness(-50),
                    Opacity = 0.42,
                    Background = CoverBrush(slide.Pictures[0]),
                    Effect = new BlurEffect { Radius = 55, RenderingBias = RenderingBias.Performance }
                });
            }

            _backdrop.Children.Add(new Border {
                Opacity = 0.2,
                Background = new LinearGradientBrush(HueColor(slide.Hue), HueColor(slide.Hue + 6), 35)
            });
            Glow(slide.Hue, 620, HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(-220, -300, 0, 0));
            Glow(slide.Hue + 4, 700, HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, -240, -360));
            Drift();
        }

        private void Glow(int hue, double size, HorizontalAlignment x, VerticalAlignment y, Thickness margin) {
            var color = HueColor(hue);
            var move = new TranslateTransform();
            _glows.Add(move);

            // In a canvas, because the size of the backdrop must not depend on it.
            var glow = new Grid {
                Width = size,
                Height = size,
                Opacity = 0.42,
                Background = new RadialGradientBrush(color, Clear(color)),
                RenderTransform = move
            };
            var canvas = new Canvas { HorizontalAlignment = x, VerticalAlignment = y, Width = 0, Height = 0 };
            Canvas.SetLeft(glow, x == HorizontalAlignment.Left ? margin.Left : -size - margin.Right);
            Canvas.SetTop(glow, y == VerticalAlignment.Top ? margin.Top : -size - margin.Bottom);
            canvas.Children.Add(glow);
            _backdrop.Children.Add(canvas);
        }

        /// <summary>Moves the glows slowly, only while they are seen.</summary>
        private void Drift() {
            var moves = IsVisible && SystemParameters.ClientAreaAnimation;
            for (var i = 0; i < _glows.Count; i++) {
                DoubleAnimation? Along(double distance, double seconds) => !moves ? null : new DoubleAnimation(0, i % 2 == 0 ? distance : -distance, TimeSpan.FromSeconds(seconds)) {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                _glows[i].BeginAnimation(TranslateTransform.XProperty, Along(130, 9));
                _glows[i].BeginAnimation(TranslateTransform.YProperty, Along(70, 7));
            }
        }

        private static DoubleAnimationUsingKeyFrames After(double from, double to, double delay, double duration, IEasingFunction ease) {
            var animation = new DoubleAnimationUsingKeyFrames();
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + duration)), ease));
            return animation;
        }

        /// <summary>Lets an element rise into place, a moment after the one before it.</summary>
        private T Enter<T>(T element, double angle = 0) where T : FrameworkElement {
            var move = new TranslateTransform();
            var transform = new TransformGroup();
            if (angle != 0) {
                transform.Children.Add(new RotateTransform(angle));
            }

            transform.Children.Add(move);
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = transform;
            if (_animates) {
                var delay = Math.Min(900, 60 + (_entered++ * 65));
                element.BeginAnimation(OpacityProperty, After(0, element.Opacity, delay, 380, new CubicEase { EasingMode = EasingMode.EaseOut }));
                move.BeginAnimation(TranslateTransform.YProperty, After(30, 0, delay, 520, new CubicEase { EasingMode = EasingMode.EaseOut }));
            }

            return element;
        }

        /// <summary>Lets a bar grow out of its start.</summary>
        private T Grow<T>(T element, bool isUpward, int index) where T : FrameworkElement {
            if (_animates) {
                var scale = new ScaleTransform(1, 1);
                element.RenderTransformOrigin = isUpward ? new Point(0.5, 1) : new Point(0, 0.5);
                element.RenderTransform = scale;
                scale.BeginAnimation(isUpward ? ScaleTransform.ScaleYProperty : ScaleTransform.ScaleXProperty,
                    After(0, 1, 200 + (index * 50), 650, new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut }));
            }

            return element;
        }

        /// <summary>The largest size at which a text fits into a width, about, so that it does not wrap within a word.</summary>
        private static double Fit(string text, double largest, double width) =>
            Math.Max(20, Math.Min(largest, width / (Math.Max(1, text.Length) * 0.6)));

        private static double FitWords(string text, double largest, double width) =>
            Fit(text.Split(' ').OrderByDescending(w => w.Length).First(), largest, width);

        private static TextBlock Line(string text, double size, bool isBold = false, bool isMuted = false, double below = 0) {
            var line = HubBuild.Text(text, size, isMuted, isBold);
            line.Margin = new Thickness(0, 0, 0, below);
            if (isBold && size >= 26) {
                line.FontWeight = FontWeights.Bold;
            }

            return line;
        }

        /// <summary>The slide's color is beside the text, because on its own glow a text in it is hard to read.</summary>
        private DockPanel Kicker(string text, int hue) {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            line.Children.Add(new Border { Width = 22, Height = 4, CornerRadius = new CornerRadius(2), Background = Hue(hue), Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            line.Children.Add(Line(text.ToUpper(Loc.Culture), 13, true));
            return line;
        }

        private Grid Tinted(UIElement content, int hue, Thickness padding, double radius) {
            var card = new Grid();
            card.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = Hue(hue), Opacity = 0.2 });
            card.Children.Add(new Border { CornerRadius = new CornerRadius(radius), BorderBrush = Hue(hue), BorderThickness = new Thickness(1), Opacity = 0.45 });
            card.Children.Add(new Border { Padding = padding, Child = content });
            return card;
        }

        private WrapPanel Chips(HubSlide slide) {
            var chips = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
            for (var i = 0; i < slide.Chips.Count; i++) {
                var chip = Tinted(Line(slide.Chips[i], 14, true), slide.Hue + i, new Thickness(14, 7, 14, 8), 17);
                chip.Margin = new Thickness(0, 0, 8, 8);
                chips.Children.Add(Enter(chip));
            }

            return chips;
        }

        internal static ImageBrush CoverBrush(HubRow row) {
            var brush = new ImageBrush { Stretch = Stretch.UniformToFill };

            // Bound, because covers arrive later. A binding does not keep the element alive.
            BindingOperations.SetBinding(brush, ImageBrush.ImageSourceProperty, new Binding(nameof(HubRow.Image)) { Source = row });
            return brush;
        }

        private FrameworkElement Cover(HubRow row, double width, int hue) {
            var radius = new CornerRadius(Math.Max(4, width / 18));
            var cover = new Grid { Width = width, Height = width * 4 / 3 };
            var plate = new Border {
                CornerRadius = radius,
                Background = new LinearGradientBrush(HueColor(hue), HueColor(hue + 6), 45),
                Child = new TextBlock {
                    Text = row.Initial,
                    FontSize = width / 2.6,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    Opacity = 0.9,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (width >= 80) {
                plate.Effect = new DropShadowEffect { BlurRadius = width / 7, ShadowDepth = width / 28, Direction = 270, Opacity = 0.45, RenderingBias = RenderingBias.Performance };
            }

            cover.Children.Add(plate);
            cover.Children.Add(new Border { CornerRadius = radius, Background = CoverBrush(row) });
            AutomationProperties.SetName(cover, row.Title);
            if (row.Open is not { } open) {
                cover.ToolTip = row.Title;
                return cover;
            }

            var button = HubBuild.Plain(cover, static () => { }, row.Title);
            button.Click += (_, _) => HubRequestArgs.Raise(button, open);
            return button;
        }

        /// <summary>Covers held like cards, the first one in front.</summary>
        private Canvas Fan(IReadOnlyList<HubRow> rows, double width, int hue) {
            var count = Math.Min(5, rows.Count);
            if (count == 1) {
                width *= 1.25;
            }

            var height = width * 4 / 3;
            var reach = (count - 1 + (count % 2 == 0 ? 1 : 0)) / 2 * width * 0.55;
            var fan = new Canvas { Width = width + (reach * 2) + 40, Height = height + 60, VerticalAlignment = VerticalAlignment.Center };
            for (var i = count - 1; i >= 0; i--) {
                var steps = (i + 1) / 2 * (i % 2 == 0 ? 1 : -1);
                var cover = Cover(rows[i], width, hue + i);
                Canvas.SetLeft(cover, ((fan.Width - width) / 2) + (steps * width * 0.55));
                Canvas.SetTop(cover, 14 + (Math.Abs(steps) * width * 0.09));
                fan.Children.Add(Enter(cover, count == 1 ? 4 : steps * 9));
            }

            return fan;
        }

        /// <summary>Text and a picture: side by side, or in a narrow window below each other.</summary>
        private FrameworkElement Beside(FrameworkElement text, FrameworkElement? picture, bool isPictureFirst) {
            if (picture == null) {
                return text;
            }

            if (!IsWide) {
                var stack = new StackPanel();
                picture.HorizontalAlignment = HorizontalAlignment.Left;
                picture.Margin = new Thickness(0, 0, 0, 18);
                stack.Children.Add(picture);
                stack.Children.Add(text);
                return stack;
            }

            var grid = new Grid();
            var star = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            var auto = new ColumnDefinition { Width = GridLength.Auto };
            grid.ColumnDefinitions.Add(isPictureFirst ? auto : star);
            grid.ColumnDefinitions.Add(isPictureFirst ? star : auto);
            text.VerticalAlignment = VerticalAlignment.Center;
            picture.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = isPictureFirst ? new Thickness(44, 0, 0, 0) : new Thickness(0, 0, 36, 0);
            SetColumn(isPictureFirst ? text : picture, 1);
            grid.Children.Add(text);
            grid.Children.Add(picture);
            return grid;
        }

        private StackPanel Heading(HubSlide slide) {
            var text = new StackPanel();
            if (Result != null) {
                var badge = Tinted(Line(Result, 14, true), IsRight ? 2 : 3, new Thickness(14, 6, 14, 7), 16);
                badge.HorizontalAlignment = HorizontalAlignment.Left;
                badge.Margin = new Thickness(0, 0, 0, 16);
                text.Children.Add(Enter(badge));
            }

            if (slide.Overline.Length > 0) {
                text.Children.Add(Enter(Kicker(slide.Overline, slide.Hue)));
            }

            return text;
        }

        private FrameworkElement Figure(HubSlide slide) {
            var isIntro = slide.Scene == HubScene.Intro;
            var picture = slide.Pictures.Count == 0 ? null : Fan(isIntro ? slide.Pictures : slide.Pictures.Take(3).ToList(), IsWide ? 150 : 96, slide.Hue);
            var width = IsWide && picture != null ? Available - picture.Width - 36 : Available;
            var text = Heading(slide);
            if (slide.Figure is { Length: > 0 } figure) {
                var line = new HubCounter(slide) { FontSize = Fit(figure, isIntro ? 150 : 96, width), FontWeight = FontWeights.Black, TextWrapping = TextWrapping.Wrap };
                line.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                if (isIntro) {
                    line.Foreground = new LinearGradientBrush(HueColor(slide.Hue), HueColor(slide.Hue + 4), 20);
                    line.HorizontalAlignment = HorizontalAlignment.Left;
                }

                line.Margin = new Thickness(-3, 0, 0, 6);
                text.Children.Add(Enter(line));
                if (_animates) {
                    line.Start();
                }
            }

            if (slide.Title.Length > 0) {
                text.Children.Add(Enter(Line(slide.Title, slide.Figure != null ? 21 : slide.Title.Length > 90 ? 21 : FitWords(slide.Title, 34, width), true)));
            }

            if (!string.IsNullOrEmpty(slide.Text)) {
                var more = Line(slide.Text!, 16, isMuted: true);
                more.Margin = new Thickness(0, 10, 0, 0);
                text.Children.Add(Enter(more));
            }

            text.Children.Add(Chips(slide));
            return Beside(text, picture, false);
        }

        private FrameworkElement Game(HubSlide slide) {
            var picture = slide.Pictures.Count == 0 ? null : Fan([slide.Pictures[0]], IsWide ? 190 : 110, slide.Hue);
            var text = Heading(slide);
            var width = IsWide && picture != null ? Available - picture.Width - 44 : Available;
            text.Children.Add(Enter(Line(slide.Title, FitWords(slide.Title, slide.Title.Length > 30 ? 36 : 48, width), true)));
            if (!string.IsNullOrEmpty(slide.Text)) {
                var more = Line(slide.Text!, 18);
                more.Margin = new Thickness(0, 10, 0, 0);
                text.Children.Add(Enter(more));
            }

            text.Children.Add(Chips(slide));
            return Beside(text, picture, true);
        }

        private FrameworkElement Ranking(HubSlide slide) {
            var text = Heading(slide);
            for (var i = 0; i < slide.Pictures.Count; i++) {
                var row = slide.Pictures[i];
                var line = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
                var rank = Line(HubFormat.Number(i + 1), 24, true);
                rank.Foreground = Hue(slide.Hue + i);
                rank.Width = 32;
                rank.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(rank);
                var cover = Cover(row, 42, slide.Hue + i);
                cover.Margin = new Thickness(0, 0, 16, 0);
                line.Children.Add(cover);

                var names = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
                var value = Line(row.Value ?? string.Empty, 14, isMuted: true);
                value.Margin = new Thickness(12, 0, 0, 0);
                value.VerticalAlignment = VerticalAlignment.Bottom;
                DockPanel.SetDock(value, Dock.Right);
                names.Children.Add(value);
                var name = Line(row.Title, 16, true);
                name.TextWrapping = TextWrapping.NoWrap;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                names.Children.Add(name);
                var about = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                about.Children.Add(names);
                about.Children.Add(Track(row, slide.Hue + i, i));
                line.Children.Add(about);
                text.Children.Add(Enter(line));
            }

            return Beside(text, IsWide && slide.Pictures.Count > 0 ? Fan([slide.Pictures[0]], 170, slide.Hue) : null, true);
        }

        private Grid Track(HubRow row, int hue, int index) {
            var track = new Grid { Height = 9 };
            var rest = new Border { CornerRadius = new CornerRadius(4.5), Opacity = 0.12 };
            rest.SetResourceReference(Border.BackgroundProperty, "TextBrush");
            track.Children.Add(rest);
            var filled = new Grid();
            filled.ColumnDefinitions.Add(new ColumnDefinition { Width = row.Filled, MinWidth = 9 });
            filled.ColumnDefinitions.Add(new ColumnDefinition { Width = row.Rest });
            filled.Children.Add(Grow(new Border { CornerRadius = new CornerRadius(4.5), Background = Hue(hue) }, false, index));
            track.Children.Add(filled);
            return track;
        }

        private FrameworkElement Columns(HubSlide slide) {
            var text = Heading(slide);
            text.Children.Add(Enter(Line(slide.Title, FitWords(slide.Title, 30, Available), true, below: 18)));
            var chart = new UniformGrid { Rows = 1 };
            for (var i = 0; i < slide.Cards.Count; i++) {
                var row = slide.Cards[i];
                var share = Math.Max(0, Math.Min(1, row.Progress ?? 0));
                var isPeak = share >= 1;
                var radius = new CornerRadius(7);
                var bar = new Grid { Height = Math.Max(5, share * MonthHeight), MaxWidth = 88 };
                bar.Children.Add(new Border { CornerRadius = radius, Background = new LinearGradientBrush(HueColor(slide.Hue), HueColor(slide.Hue + 6), 90), Opacity = isPeak ? 1 : 0.65 });
                bar.Children.Add(new Border { CornerRadius = radius, Background = CoverBrush(row) });
                if (isPeak) {
                    bar.Children.Add(new Border { CornerRadius = radius, BorderThickness = new Thickness(3), BorderBrush = Hue(slide.Hue) });
                    bar.Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 0, Color = HueColor(slide.Hue), Opacity = 0.8, RenderingBias = RenderingBias.Performance };
                }

                var value = Line(share > 0 ? row.Value ?? string.Empty : string.Empty, 11.5, isPeak, !isPeak, 5);
                var name = Line(row.Title, 12, isPeak, !isPeak);
                name.Margin = new Thickness(0, 8, 0, 0);
                foreach (var label in new[] { value, name }) {
                    label.TextAlignment = TextAlignment.Center;
                    label.TextWrapping = TextWrapping.NoWrap;
                    label.TextTrimming = TextTrimming.CharacterEllipsis;
                }

                if (isPeak && !IsWide) {
                    // It may reach over the columns beside it, which show no value.
                    value.Margin = new Thickness(-24, 0, -24, 5);
                }

                // Twelve values do not fit next to each other in a narrow window.
                value.Visibility = IsWide || isPeak || slide.Cards.Count < 6 ? Visibility.Visible : Visibility.Hidden;
                var column = new DockPanel { LastChildFill = false, Height = MonthHeight + 46, Margin = new Thickness(IsWide ? 5 : 2, 0, IsWide ? 5 : 2, 0), Background = Brushes.Transparent };
                column.ToolTip = string.Join("\n", new[] { $"{row.About}: {row.Value}", row.Detail }.Where(t => !string.IsNullOrEmpty(t)));
                foreach (var part in new FrameworkElement[] { name, Grow(bar, true, i), value }) {
                    DockPanel.SetDock(part, Dock.Bottom);
                    column.Children.Add(part);
                }

                chart.Children.Add(column);
            }

            text.Children.Add(chart);
            return text;
        }

        private FrameworkElement Persona(HubSlide slide) {
            var size = IsWide ? 210d : 120d;
            var badge = new Grid { Width = size, Height = size };
            badge.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = Hue(slide.Hue), StrokeThickness = 2, Opacity = 0.45 });
            badge.Children.Add(new System.Windows.Shapes.Ellipse {
                Margin = new Thickness(size * 0.08),
                Fill = new LinearGradientBrush(HueColor(slide.Hue), HueColor(slide.Hue + 4), 50),
                Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Color = HueColor(slide.Hue), Opacity = 0.6, RenderingBias = RenderingBias.Performance }
            });
            var glyph = Icon(slide.Glyph ?? string.Empty, size * 0.38);
            glyph.Foreground = Brushes.White;
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            badge.Children.Add(glyph);

            var text = Heading(slide);
            var name = slide.Figure ?? string.Empty;
            text.Children.Add(Enter(Line(name, FitWords(name, 54, IsWide ? Available - size - 44 : Available), true, below: 8)));
            text.Children.Add(Enter(Line(slide.Title, 20, isMuted: true)));
            text.Children.Add(Chips(slide));
            return Beside(text, Enter(badge), true);
        }

        private static TextBlock Icon(string glyph, double size) {
            var icon = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
            icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
            return icon;
        }

        private FrameworkElement Bubbles(HubSlide slide) {
            var text = Heading(slide);
            text.Children.Add(Enter(Line(slide.Title, FitWords(slide.Title, 38, Available), true, below: 16)));
            var bubbles = new WrapPanel();
            var largest = IsWide ? 216d : 150d;
            for (var i = 0; i < slide.Bars.Count; i++) {
                var bar = slide.Bars[i];

                // By area, as the eye compares circles, and never too small for the name.
                var size = Math.Max(largest * 0.56, largest * Math.Sqrt(bar.Share));
                var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var name = Line(bar.Name, Math.Min(size / 9, FitWords(bar.Name, 20, size * 0.8)), true);
                name.FontSize = Math.Max(11, Math.Min(name.FontSize, 20));
                name.TextAlignment = TextAlignment.Center;
                name.MaxHeight = size * 0.5;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                var value = Line(bar.Value, Math.Max(11, size / 14), isMuted: true);
                value.TextAlignment = TextAlignment.Center;
                label.Children.Add(name);
                label.Children.Add(value);
                var bubble = Tinted(label, slide.Hue + i, new Thickness(size * 0.09), size / 2);
                bubble.Width = size;
                bubble.Height = size;
                bubble.Margin = new Thickness(0, 0, 12, 12);
                bubble.VerticalAlignment = VerticalAlignment.Center;
                bubble.ToolTip = $"{bar.Name}: {bar.Value}";
                bubbles.Children.Add(Enter(bubble));
            }

            text.Children.Add(bubbles);
            return text;
        }

        private FrameworkElement Shares(HubSlide slide) {
            const double Zoom = 1.3;
            var width = IsWide ? 460d : Math.Min(460, Available);
            var chart = new HubPlot { Data = new HubDonut(slide.Overline, slide.Slices), Width = width / Zoom, LayoutTransform = new ScaleTransform(Zoom, Zoom) };
            var text = Heading(slide);
            text.Children.Add(Enter(Line(slide.Title, FitWords(slide.Title, 34, IsWide ? Available - width - 36 : Available), true)));
            if (!string.IsNullOrEmpty(slide.Text)) {
                var more = Line(slide.Text!, 16, isMuted: true);
                more.Margin = new Thickness(0, 10, 0, 0);
                text.Children.Add(Enter(more));
            }

            return Beside(text, Enter(chart), false);
        }

        private FrameworkElement Facts(HubSlide slide) {
            var text = Heading(slide);
            if (slide.Title.Length > 0) {
                text.Children.Add(Enter(Line(slide.Title, FitWords(slide.Title, 30, Available), true, below: 8)));
            }

            text.Children.Add(CardGrid(slide));
            return text;
        }

        private HubGrid CardGrid(HubSlide slide) {
            var cards = new HubGrid { MinItemWidth = IsWide ? 220 : 160, Gap = 12, RowGap = 12, Fills = true, Margin = new Thickness(0, 6, 0, 0) };
            for (var i = 0; i < slide.Cards.Count; i++) {
                var row = slide.Cards[i];
                var hue = row.Mark?.Hue ?? slide.Hue + i;
                var about = new StackPanel();
                var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                if (row.Mark is { } mark) {
                    var icon = Icon(mark.Glyph, 20);
                    icon.Foreground = Hue(hue);
                    icon.Margin = new Thickness(0, 0, 10, 0);
                    top.Children.Add(icon);
                }

                var label = Line(row.Title, 13, isMuted: true);
                label.VerticalAlignment = VerticalAlignment.Center;
                top.Children.Add(label);
                about.Children.Add(top);
                if (row.Value is { Length: > 0 } value) {
                    about.Children.Add(Line(value, value.Length > 16 ? 17 : 27, true));
                }

                if (row.Detail is { Length: > 0 } detail) {
                    var more = Line(detail, 14);
                    more.Margin = new Thickness(0, 4, 0, 0);
                    about.Children.Add(more);
                }

                if (row.Progress != null) {
                    var track = Track(row, hue, i);
                    track.Margin = new Thickness(0, 12, 0, 2);
                    about.Children.Add(track);
                }

                cards.Children.Add(Enter(Tinted(about, hue, new Thickness(18, 15, 18, 16), 12)));
            }

            return cards;
        }

        private FrameworkElement Outro(HubSlide slide) {
            var text = Heading(slide with { Overline = string.Empty });
            text.Children.Add(Enter(Line(slide.Overline, FitWords(slide.Overline, 46, Available), true, below: 4)));
            text.Children.Add(Enter(Line(slide.Title, 16, isMuted: true, below: 12)));
            if (slide.Cards.Count > 0) {
                text.Children.Add(CardGrid(slide));
            }

            if (slide.Pictures.Count > 0) {
                var covers = new WrapPanel { Margin = new Thickness(0, 20, 0, 0) };
                for (var i = 0; i < Math.Min(5, slide.Pictures.Count); i++) {
                    var cover = Cover(slide.Pictures[i], Math.Min(96, (Available / 5) - 15), slide.Hue + i);
                    cover.Margin = new Thickness(0, 0, 14, 0);
                    covers.Children.Add(Enter(cover));
                }

                text.Children.Add(covers);
            }

            return text;
        }

        private FrameworkElement Question(HubQuiz quiz) {
            var content = new StackPanel();
            var mark = Icon("\uE9CE", 34);
            mark.Foreground = Hue(Data!.Hue);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            mark.Margin = new Thickness(0, 0, 0, 12);
            content.Children.Add(Enter(mark));
            var question = Line(quiz.Question, FitWords(quiz.Question, 34, Available), true, below: 26);
            question.TextAlignment = TextAlignment.Center;
            content.Children.Add(Enter(question));
            var options = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var width = Math.Min(210, (Available / 3) - 18);
            if (width < 130 && quiz.Pictures.Count == 0) {
                width = Math.Min(280, Available - 16);
            }

            for (var i = 0; i < quiz.Options.Count; i++) {
                var index = i;
                var option = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                if (i < quiz.Pictures.Count) {
                    var cover = Cover(quiz.Pictures[i], Math.Min(130, width - 28), i);
                    cover.Margin = new Thickness(0, 0, 0, 12);
                    option.Children.Add(cover);
                }

                var name = Line(quiz.Options[i], quiz.Pictures.Count > 0 ? 14.5 : 22, true);
                name.TextAlignment = TextAlignment.Center;
                option.Children.Add(name);
                var button = HubBuild.Plain(Tinted(option, i, new Thickness(14, 18, 14, 18), 12), () => OnAnswer?.Invoke(index), quiz.Options[i]);
                button.Width = width;
                button.Margin = new Thickness(8);
                Highlight(button);
                options.Children.Add(Enter(button));
            }

            content.Children.Add(options);
            var skip = new Button { Content = Loc.hub_story_skip(), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
            skip.SetResourceReference(StyleProperty, "ActionButton");
            skip.Click += (_, _) => OnAnswer?.Invoke(-1);
            content.Children.Add(Enter(skip));
            return content;
        }

        /// <summary>Shows on a button without a frame that it can be pressed.</summary>
        private static void Highlight(Button button) {
            void Update() => ((UIElement)button.Content).Opacity = button.IsMouseOver || button.IsKeyboardFocused ? 1 : 0.86;
            button.MouseEnter += (_, _) => Update();
            button.MouseLeave += (_, _) => Update();
            button.IsKeyboardFocusedChanged += (_, _) => Update();
            Update();
        }
    }
}
