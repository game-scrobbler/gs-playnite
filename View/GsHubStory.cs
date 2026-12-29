#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>A question to answer before the slide shows. <paramref name="Answer"/> is the right option's index.</summary>
    internal sealed record HubQuiz(string Question, IReadOnlyList<string> Options, int Answer);

    internal sealed record HubSlide(string Overline, string Title) {
        /// <summary>A figure shown larger than the title.</summary>
        public string? Figure { get; init; }
        public string? Text { get; init; }
        public IReadOnlyList<HubRow> Pictures { get; init; } = [];
        public IReadOnlyList<HubBar> Bars { get; init; } = [];
        public HubQuiz? Quiz { get; init; }
    }

    /// <summary>Slides to go through one by one.</summary>
    internal sealed record HubStory(string? Title, IReadOnlyList<HubSlide> Slides) : IHubCovers {
        public IEnumerable<HubRow> Covers => Slides.SelectMany(s => s.Pictures);
    }

    /// <summary>Shows a <see cref="HubStory"/>. It plays by itself only after the user presses Play.</summary>
    internal sealed class HubStoryView : UserControl {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubStory), typeof(HubStoryView), new PropertyMetadata(null, (o, _) => ((HubStoryView)o).Build()));

        private static readonly TimeSpan SlideTime = TimeSpan.FromSeconds(7);

        private readonly DispatcherTimer _timer = new() { Interval = SlideTime };
        private readonly HashSet<int> _answered = [];
        private readonly Border _stage = new() { MinHeight = 380, Padding = new Thickness(28), CornerRadius = new CornerRadius(8), ClipToBounds = true };
        private readonly WrapPanel _dots = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _position = HubBuild.Text(string.Empty, 12, true);
        private readonly Button _play;
        private string? _result;

        public HubStoryView() {
            Focusable = true;
            _timer.Tick += (_, _) => Advance();
            Unloaded += (_, _) => Play(false);
            IsVisibleChanged += (_, _) => {
                if (!IsVisible) {
                    Play(false);
                }
            };

            var back = Glyph("\uE76B", Loc.hub_story_back(), () => Move(-1));
            var next = Glyph("\uE76C", Loc.hub_story_next(), () => Move(1));
            _play = Glyph("\uE768", Loc.hub_story_play(), () => Play(!_timer.IsEnabled));
            var bar = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var (part, side) in new (FrameworkElement, Dock)[] { (back, Dock.Left), (next, Dock.Right), (_play, Dock.Right), (_position, Dock.Right) }) {
                DockPanel.SetDock(part, side);
                bar.Children.Add(part);
            }

            _position.VerticalAlignment = VerticalAlignment.Center;
            _position.Margin = new Thickness(12, 0, 8, 0);
            bar.Children.Add(_dots);
            var content = new StackPanel();
            var frame = new Grid();
            var tint = new Border { CornerRadius = new CornerRadius(8), Opacity = 0.14 };
            tint.SetResourceReference(Border.BackgroundProperty, "GlyphBrush");
            frame.Children.Add(tint);
            frame.Children.Add(_stage);
            content.Children.Add(frame);
            content.Children.Add(bar);
            Content = content;
        }

        public HubStory? Data {
            get => (HubStory?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        internal int Position { get; private set; }

        internal bool AsksQuestion => Slide is { Quiz: not null } && !_answered.Contains(Position);

        internal bool IsPlaying => _timer.IsEnabled;

        private HubSlide? Slide => Data != null && Position < Data.Slides.Count ? Data.Slides[Position] : null;

        private static Button Glyph(string glyph, string name, Action click) {
            var button = new Button { Content = glyph, ToolTip = name };
            button.SetResourceReference(StyleProperty, "IconButton");
            button.Click += (_, _) => click();
            return button;
        }

        internal void Play(bool plays) {
            _timer.IsEnabled = plays;
            _play.Content = plays ? "\uE769" : "\uE768";
            _play.ToolTip = plays ? Loc.hub_story_pause() : Loc.hub_story_play();
            if (plays && Data != null && Position == Data.Slides.Count - 1) {
                Go(0);
            }
        }

        private void Advance() {
            // A question waits for its answer.
            if (AsksQuestion) {
                return;
            }

            if (Data == null || Position >= Data.Slides.Count - 1) {
                Play(false);
                return;
            }

            Go(Position + 1);
        }

        internal void Move(int by) {
            if (_timer.IsEnabled) {
                _timer.Stop();
                _timer.Start();
            }

            Go(Position + by);
        }

        private void Go(int position) {
            if (Data == null || position < 0 || position >= Data.Slides.Count) {
                return;
            }

            Position = position;
            _result = null;
            Show();
        }

        private void Build() {
            Position = 0;
            _answered.Clear();
            _result = null;
            Show();
        }

        /// <param name="option">The index of the option, or -1 to skip the question.</param>
        internal void Answer(int option) {
            if (Slide?.Quiz is not { } quiz) {
                return;
            }

            _answered.Add(Position);
            _result = option < 0 ? null : option == quiz.Answer ? Loc.hub_story_right() : Loc.hub_story_wrong(quiz.Options[option]);
            Show();
        }

        private void Show() {
            if (Data == null || Slide is not { } slide) {
                return;
            }

            _stage.Child = AsksQuestion ? Question(slide.Quiz!) : Page(slide);
            AutomationProperties.SetName(this, Data.Title ?? slide.Title);
            _position.Text = Loc.hub_story_position(HubFormat.Number(Position + 1), HubFormat.Number(Data.Slides.Count));
            _dots.Children.Clear();
            for (var i = 0; i < Data.Slides.Count; i++) {
                var index = i;
                var dot = new Border { Height = 6, Width = i == Position ? 24 : 9, CornerRadius = new CornerRadius(3), Opacity = i == Position ? 1 : 0.35 };
                dot.SetResourceReference(Border.BackgroundProperty, i == Position ? "GlyphBrush" : "TextBrush");
                var button = HubBuild.Plain(dot, () => Go(index), Loc.hub_story_position(HubFormat.Number(i + 1), HubFormat.Number(Data.Slides.Count)));
                button.Padding = new Thickness(3, 8, 3, 8);
                _dots.Children.Add(button);
            }

            if (IsVisible && SystemParameters.ClientAreaAnimation) {
                _stage.Child.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            }
        }

        private StackPanel Question(HubQuiz quiz) {
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var question = HubBuild.Text(quiz.Question, 26, false, true);
            question.TextAlignment = TextAlignment.Center;
            question.Margin = new Thickness(0, 0, 0, 24);
            content.Children.Add(question);
            var options = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            for (var i = 0; i < quiz.Options.Count; i++) {
                var index = i;
                options.Children.Add(Choice(quiz.Options[i], "PrimaryButton", () => Answer(index)));
            }

            options.Children.Add(Choice(Loc.hub_story_skip(), "ActionButton", () => Answer(-1)));
            content.Children.Add(options);
            return content;
        }

        private static Button Choice(string text, string style, Action click) {
            var button = new Button { Content = text, Margin = new Thickness(5), MinHeight = 38 };
            button.SetResourceReference(StyleProperty, style);
            button.Click += (_, _) => click();
            return button;
        }

        private StackPanel Page(HubSlide slide) {
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 860 };
            void Add(string? text, double size, bool isBold, string brush, double below) {
                if (string.IsNullOrEmpty(text)) {
                    return;
                }

                var block = HubBuild.Text(text, size, false, isBold);
                block.SetResourceReference(TextBlock.ForegroundProperty, brush);
                block.TextAlignment = TextAlignment.Center;
                block.Margin = new Thickness(0, 0, 0, below);
                content.Children.Add(block);
            }

            Add(_result, 15, true, "GlyphBrush", 14);
            Add(slide.Overline, 14, true, "GlyphBrush", 8);
            Add(slide.Figure, 54, true, "TextBrush", 0);
            if (slide.Pictures.Count > 0) {
                var pictures = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 12) };
                foreach (var picture in slide.Pictures) {
                    pictures.Children.Add(Picture(picture, slide.Pictures.Count == 1 ? 150 : 108));
                }

                content.Children.Add(pictures);
            }

            Add(slide.Title, slide.Title.Length > 90 ? 18 : slide.Figure == null ? 30 : 19, true, "TextBrush", 10);
            Add(slide.Text, 15, false, "TextBrushDarker", 0);
            if (slide.Bars.Count > 0) {
                var bars = new StackPanel { Width = 480, Margin = new Thickness(0, 14, 0, 0) };
                foreach (var bar in slide.Bars) {
                    bars.Children.Add(Bar(bar));
                }

                content.Children.Add(bars);
            }

            return content;
        }

        private static StackPanel Bar(HubBar bar) {
            var text = new DockPanel();
            var value = HubBuild.Text(bar.Value, 13, true);
            DockPanel.SetDock(value, Dock.Right);
            text.Children.Add(value);
            text.Children.Add(HubBuild.Text(bar.Name, 13.5));
            var track = new Grid { Height = 7, Margin = new Thickness(0, 4, 0, 11) };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = bar.Filled });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = bar.Rest });
            var fill = new Border { CornerRadius = new CornerRadius(3.5) };
            fill.SetResourceReference(Border.BackgroundProperty, "GlyphBrush");
            track.Children.Add(fill);
            var row = new StackPanel();
            row.Children.Add(text);
            row.Children.Add(track);
            return row;
        }

        private static Button Picture(HubRow row, double width) {
            var frame = new Border { Width = width, Height = width * 4 / 3, CornerRadius = new CornerRadius(6) };
            var initial = HubBuild.Text(row.Initial, width / 3, true, true);
            initial.HorizontalAlignment = HorizontalAlignment.Center;
            initial.VerticalAlignment = VerticalAlignment.Center;
            void Show() {
                if (row.Image is { } image) {
                    frame.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                    frame.Child = null;
                }
                else {
                    frame.SetResourceReference(Border.BackgroundProperty, "NormalBrush");
                    frame.Child = initial;
                }
            }

            row.PropertyChanged += (_, _) => Show();
            Show();
            var button = HubBuild.Plain(frame, static () => { }, row.Title);
            button.Margin = new Thickness(6);
            button.IsHitTestVisible = row.Open != null;
            button.Click += (_, _) => HubRequestArgs.Raise(button, row.Open);
            return button;
        }

        protected override void OnKeyDown(KeyEventArgs e) {
            switch (e.Key) {
                case Key.Left:
                    Move(-1);
                    break;
                case Key.Right:
                    Move(1);
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }
    }
}
