#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>Slides to go through one by one.</summary>
    internal sealed record HubStory(string? Title, IReadOnlyList<HubSlide> Slides) : IHubCovers {
        public IEnumerable<HubRow> Covers => Slides.SelectMany(s => s.Covers);
    }

    /// <summary>Shows a <see cref="HubStory"/>. It plays by itself only after the user presses Play.</summary>
    internal sealed class HubStoryView : UserControl {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubStory), typeof(HubStoryView), new PropertyMetadata(null, (o, _) => ((HubStoryView)o).Build()));

        private const int Sparks = 48;
        private static readonly TimeSpan SlideTime = TimeSpan.FromSeconds(7);

        private readonly DispatcherTimer _timer = new() { Interval = SlideTime };
        private readonly HashSet<int> _answered = [];
        private readonly HubSceneView _scene = new() { MinHeight = 540, Inset = new Thickness(48, 52, 48, 76) };
        private readonly Canvas _sparks = new() { IsHitTestVisible = false, ClipToBounds = true };
        private readonly UniformGrid _steps = new() { Rows = 1, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(18, 10, 18, 0) };
        private readonly TextBlock _position = HubBuild.Text(string.Empty, 12.5, true);
        private readonly Button _play;

        public HubStoryView() {
            Focusable = true;
            FocusVisualStyle = null;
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
            var bar = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(18, 0, 14, 16), LastChildFill = false };
            foreach (var (part, side) in new (FrameworkElement, Dock)[] { (_play, Dock.Left), (_position, Dock.Left), (next, Dock.Right), (back, Dock.Right) }) {
                DockPanel.SetDock(part, side);
                bar.Children.Add(part);
            }

            _position.VerticalAlignment = VerticalAlignment.Center;
            _position.Margin = new Thickness(8, 0, 0, 0);
            var frame = new Grid();
            foreach (var part in new UIElement[] { _scene, _steps, bar, _sparks }) {
                frame.Children.Add(part);
            }

            Content = frame;
        }

        public HubStory? Data {
            get => (HubStory?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        internal int Position { get; private set; }

        internal bool AsksQuestion => Slide is { Quiz: not null } && !_answered.Contains(Position);

        internal bool IsPlaying => _timer.IsEnabled;

        private HubSlide? Slide => Data != null && Position < Data.Slides.Count ? Data.Slides[Position] : null;

        private bool CanAnimate => IsVisible && SystemParameters.ClientAreaAnimation;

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
            else {
                ShowSteps();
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

        internal void Move(int by) => Go(Position + by);

        /// <summary>Gives the slide that shows now its full time.</summary>
        private void RestartTimer() {
            if (_timer.IsEnabled) {
                _timer.Stop();
                _timer.Start();
            }
        }

        private void Go(int position) {
            if (Data == null || position < 0 || position >= Data.Slides.Count) {
                return;
            }

            Position = position;
            _scene.Result = null;
            Show();
        }

        private void Build() {
            Position = 0;
            _answered.Clear();
            _scene.Result = null;
            Show();
        }

        /// <param name="option">The index of the option, or -1 to skip the question.</param>
        internal void Answer(int option) {
            if (Slide?.Quiz is not { } quiz) {
                return;
            }

            _answered.Add(Position);
            _scene.IsRight = option == quiz.Answer;
            _scene.Result = option < 0 ? null : _scene.IsRight ? Loc.hub_story_right() : Loc.hub_story_wrong(quiz.Options[option]);
            Show();
            if (_scene.IsRight) {
                Celebrate();
            }
        }

        private void Show() {
            if (Data == null || Slide is not { } slide) {
                return;
            }

            RestartTimer();
            _sparks.Children.Clear();
            _scene.OnAnswer = AsksQuestion ? Answer : null;
            if (_scene.Data != slide) {
                _scene.Data = slide;
            }

            _scene.Build(true);
            AutomationProperties.SetName(this, Data.Title ?? slide.Title);
            _position.Text = Loc.hub_story_position(HubFormat.Number(Position + 1), HubFormat.Number(Data.Slides.Count));
            ShowSteps();
        }

        /// <summary>A segment for each slide. The current one fills up while the story plays.</summary>
        private void ShowSteps() {
            _steps.Children.Clear();
            for (var i = 0; i < Data?.Slides.Count; i++) {
                var index = i;
                var step = new Grid { Height = 4 };
                var track = new Border { CornerRadius = new CornerRadius(2), Opacity = 0.22 };
                track.SetResourceReference(Border.BackgroundProperty, "TextBrush");
                step.Children.Add(track);
                if (i <= Position) {
                    var fill = new Border { CornerRadius = new CornerRadius(2) };
                    fill.SetResourceReference(Border.BackgroundProperty, "TextBrush");
                    step.Children.Add(fill);
                    if (i == Position && IsPlaying && !AsksQuestion && CanAnimate) {
                        var scale = new ScaleTransform(1, 1);
                        fill.RenderTransform = scale;
                        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, SlideTime));
                    }
                }

                var button = HubBuild.Plain(step, () => Go(index), Loc.hub_story_position(HubFormat.Number(i + 1), HubFormat.Number(Data!.Slides.Count)));
                button.Padding = new Thickness(2, 8, 2, 8);
                _steps.Children.Add(button);
            }
        }

        /// <summary>Confetti for a right answer.</summary>
        private void Celebrate() {
            if (!CanAnimate) {
                return;
            }

            for (var i = 0; i < Sparks; i++) {
                // Steps of the golden angle look scattered without any random numbers.
                var angle = i * 2.39996;
                var distance = 150 + ((i * 53) % 330);
                var spark = new Border { Width = 7, Height = 12, CornerRadius = new CornerRadius(2), Background = HubPlotPen.Hue(this, i) };
                var move = new TranslateTransform();
                var spin = new RotateTransform();
                spark.RenderTransform = new TransformGroup { Children = { spin, move } };
                Canvas.SetLeft(spark, ActualWidth / 2);
                Canvas.SetTop(spark, ActualHeight * 0.45);
                _sparks.Children.Add(spark);

                var time = TimeSpan.FromMilliseconds(1300 + ((i * 37) % 500));
                move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, Math.Cos(angle) * distance, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                var fall = new DoubleAnimationUsingKeyFrames { Duration = time };
                fall.KeyFrames.Add(new EasingDoubleKeyFrame((Math.Sin(angle) * distance * 0.6) - 60, KeyTime.FromPercent(0.4), new CubicEase { EasingMode = EasingMode.EaseOut }));
                fall.KeyFrames.Add(new EasingDoubleKeyFrame((Math.Sin(angle) * distance * 0.6) + 190, KeyTime.FromPercent(1), new CubicEase { EasingMode = EasingMode.EaseIn }));
                move.BeginAnimation(TranslateTransform.YProperty, fall);
                spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360 + (i * 40), time));
                spark.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
            }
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
