#nullable enable annotations
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GsPlugin.Infrastructure;
using Playnite;

namespace GsPlugin.View {
    /// <param name="Name">What the user chooses it by.</param>
    /// <param name="File">Its part of the file's name.</param>
    internal sealed record HubPictureSlide(string Name, string File, HubSlide Slide);

    /// <summary>Slides to share as images, one at a time, in a size for where they are posted.</summary>
    /// <param name="File">What every file's name starts with.</param>
    /// <param name="Footer">Printed below each slide.</param>
    internal sealed record HubPicture(IReadOnlyList<HubPictureSlide> Slides, string File, string Footer) : IHubCovers {
        public IEnumerable<HubRow> Covers => Slides.SelectMany(s => s.Slide.Covers);
    }

    /// <summary>The user's profile as one image.</summary>
    internal sealed record HubProfileCard(string Name, string Text, IReadOnlyList<HubTile> Tiles, IReadOnlyList<HubRow> Games) : IHubCovers {
        public IEnumerable<HubRow> Covers => Games;
    }

    /// <summary>Makes image files from what is on screen.</summary>
    internal static class HubImage {
        internal static TimeSpan CoverTimeout = TimeSpan.FromSeconds(5);
        private static readonly Brush DarkBackdrop = HubPaint.Solid("#1B1D22");

        /// <summary>What to put behind a theme's own backgrounds, which can be transparent.</summary>
        public static Brush Backdrop(FrameworkElement owner) => HubPlotPen.IsDark(owner) ? DarkBackdrop : Brushes.White;

        /// <summary>Call on the UI thread, for an element that is filled up to its edges.</summary>
        public static BitmapSource Draw(FrameworkElement element, double scale) {
            element.UpdateLayout();
            var size = new Size(element.ActualWidth, element.ActualHeight);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen()) {
                context.DrawRectangle(new VisualBrush(element), null, new Rect(size));
            }

            var picture = new RenderTargetBitmap((int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(visual);
            picture.Freeze();
            return picture;
        }

        public static byte[] Encode(BitmapSource picture) {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            using var file = new MemoryStream();
            encoder.Save(file);
            return file.ToArray();
        }

        public static BitmapSource Decode(byte[] file) {
            using var stream = new MemoryStream(file);
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = stream;
            picture.EndInit();
            picture.Freeze();
            return picture;
        }

        /// <summary>Waits until the covers are there, or it takes too long. Call on the UI thread.</summary>
        public static async Task WaitForAsync(IEnumerable<HubRow> rows, CancellationToken cancellationToken) {
            var covers = rows.ToList();
            foreach (var row in covers) {
                // Reading it starts the download.
                _ = row.Image;
            }

            var timeout = Task.Delay(CoverTimeout, cancellationToken);
            while (covers.Select(r => r.Loading).Where(l => !l.IsCompleted).ToList() is { Count: > 0 } loads
                && await Task.WhenAny(loads.Append(timeout)) != timeout) {
                // A better cover can have been found meanwhile, which has a load of its own.
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        /// <summary>Only the drawing itself holds up the window. Null when it failed.</summary>
        public static async Task<byte[]?> ReadAsync(Func<CancellationToken, Task<BitmapSource>> draw, CancellationToken cancellationToken) {
            try {
                var picture = await draw(cancellationToken);
                return await Task.Run(() => Encode(picture), cancellationToken);
            }
            catch (Exception ex) when (IsFailure(ex)) {
                GsLogger.Warn($"Could not make a dashboard image: {ex.Message}");
                return null;
            }
        }

        /// <summary>What Windows throws for an image it has no memory for or cannot read.</summary>
        public static bool IsFailure(Exception ex) =>
            ex is ExternalException or OutOfMemoryException or InvalidOperationException or ArithmeticException or ArgumentException or FormatException or NotSupportedException or IOException;

        /// <summary>Saves or copies the image. Both read it when they are used.</summary>
        public static WrapPanel Buttons(UIElement from, Func<CancellationToken, Task<BitmapSource>> draw, Func<string> file) {
            var buttons = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            Button Add(string style, HubAction action, Func<HubAction> read) {
                var button = new Button { Content = action.Label, Margin = new Thickness(0, 0, 8, 0) };
                button.SetResourceReference(FrameworkElement.StyleProperty, style);
                button.Click += (_, _) => HubRequestArgs.Raise(from, read());
                buttons.Children.Add(button);
                return button;
            }

            HubAction Save() => GsHubShell.SaveImage(Loc.hub_card_save(), draw, file());
            HubAction Copy() => GsHubShell.CopyImage(ct => ReadAsync(draw, ct), Loc.hub_error_image());
            Add("PrimaryButton", GsHubShell.SaveImage(Loc.hub_card_save(), draw, ""), Save);
            Add("ActionButton", Copy(), Copy);
            return buttons;
        }
    }

    /// <summary>Shows a <see cref="HubPicture"/> the way it will be saved.</summary>
    internal sealed class HubPictureView : UserControl {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubPicture), typeof(HubPictureView), new PropertyMetadata(null, (o, _) => ((HubPictureView)o).Build()));

        private const double PreviewHeight = 560;
        private const int MaxFits = 8;

        private static readonly (string id, int width, int height, double layout)[] Formats = [
            ("wide", 1920, 1080, 960),
            ("story", 1080, 1920, 540),
            ("post", 1080, 1350, 540)
        ];

        private readonly Viewbox _preview = new() {
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            MaxHeight = PreviewHeight,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsHitTestVisible = false
        };

        private readonly WrapPanel _choices = new() { Margin = new Thickness(0, 0, 0, 4) };
        private readonly StackPanel _gameChoice;
        private Grid _stage = new();
        private bool _isFilling;

        public HubPictureView() {
            var choices = _choices;
            choices.Children.Add(Choice(Loc.hub_picture_slide(), Slides, () => {
                FillGames();
                Show();
            }));
            choices.Children.Add(Choice(Loc.hub_picture_size(), Sizes, Show));
            _gameChoice = Choice(Loc.hub_picture_game(), Games, Show);
            choices.Children.Add(_gameChoice);

            // Its covers are not links here.
            KeyboardNavigation.SetTabNavigation(_preview, KeyboardNavigationMode.None);
            var content = new StackPanel();
            content.Children.Add(choices);
            content.Children.Add(_preview);
            content.Children.Add(HubImage.Buttons(this, DrawAsync, () => FileName));
            Content = content;
        }

        public HubPicture? Data {
            get => (HubPicture?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        internal ComboBox Slides { get; } = new();
        internal ComboBox Sizes { get; } = new();

        /// <summary>The game whose cover comes first, where there are several.</summary>
        internal ComboBox Games { get; } = new();
        internal string FileName => $"{Data!.File}-{Chosen.File}-{Format.id}.png";

        private HubPictureSlide Chosen => Data!.Slides[Math.Max(0, Slides.SelectedIndex)];
        private (string id, int width, int height, double layout) Format => Formats[Math.Max(0, Sizes.SelectedIndex)];

        private void Build() {
            if (Data is not { Slides.Count: > 0 } data) {
                return;
            }

            Fill(Slides, data.Slides.Select(s => s.Name).ToList());
            Fill(Sizes, [Loc.hub_picture_wide(), Loc.hub_picture_story(), Loc.hub_picture_post()]);
            FillGames();
            Show();
        }

        private StackPanel Choice(string label, ComboBox box, Action changed) {
            var choice = new StackPanel { Margin = new Thickness(0, 0, 12, 12) };
            var name = HubBuild.Text(label, 12, true);
            name.Margin = new Thickness(0, 0, 0, 4);
            choice.Children.Add(name);
            box.MinWidth = 160;
            box.MinHeight = 32;
            AutomationProperties.SetName(box, label);
            box.SelectionChanged += (_, _) => {
                if (!_isFilling) {
                    changed();
                }
            };
            choice.Children.Add(box);
            return choice;
        }

        private void Fill(ComboBox box, List<string> options) {
            _isFilling = true;
            box.ItemsSource = options;
            box.SelectedIndex = options.Count > 0 ? 0 : -1;
            _isFilling = false;
        }

        private void FillGames() {
            var slide = Chosen.Slide;
            List<string> names = slide.Scene == HubScene.Outro ? slide.Pictures.Select(p => p.Title).ToList() : [];
            Fill(Games, names);
            _gameChoice.Visibility = names.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Show() {
            var slide = Chosen.Slide;
            if (Games.SelectedIndex > 0) {
                var first = slide.Pictures[Games.SelectedIndex];
                slide = slide with { Pictures = [first, .. slide.Pictures.Where(p => !ReferenceEquals(p, first))] };
            }

            var (_, pixelWidth, pixelHeight, layout) = Format;
            var ratio = (double)pixelHeight / pixelWidth;
            var scene = new HubSceneView { Corner = 0, Inset = new Thickness(44, 40, 44, 64), Width = layout, Data = slide };

            // A slide with more on it gets more room, which makes everything on the image smaller.
            for (var i = 0; i < MaxFits; i++) {
                scene.Measure(new Size(scene.Width, double.PositiveInfinity));
                if (scene.DesiredSize.Height <= scene.Width * ratio) {
                    break;
                }

                scene.Width = Math.Round(scene.Width * 1.15);
                scene.Build(false);
            }

            var stage = new Grid { Width = scene.Width, Height = Math.Round(scene.Width * ratio), ClipToBounds = true, Background = HubImage.Backdrop(this) };
            stage.Children.Add(scene);
            var footer = HubBuild.Text(Data!.Footer, 15, isBold: true);
            footer.VerticalAlignment = VerticalAlignment.Bottom;
            footer.Margin = new Thickness(44, 0, 44, 24);
            stage.Children.Add(footer);
            _stage = stage;
            _preview.Child = stage;
            AutomationProperties.SetName(_preview, Chosen.Name);
        }

        internal async Task<BitmapSource> DrawAsync(CancellationToken cancellationToken) {
            // The file is already named after what is chosen now.
            _choices.IsEnabled = false;
            try {
                await HubImage.WaitForAsync(Chosen.Slide.Covers, cancellationToken);
                return Draw();
            }
            finally {
                _choices.IsEnabled = true;
            }
        }

        internal BitmapSource Draw() => HubImage.Draw(_stage, Format.width / _stage.Width);
    }

    /// <summary>Shows a <see cref="HubProfileCard"/>. It looks the same in every theme.</summary>
    internal sealed class HubProfileCardView : UserControl {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubProfileCard), typeof(HubProfileCardView), new PropertyMetadata(null, (o, _) => ((HubProfileCardView)o).Build()));

        private const double CardWidth = 520;
        private const double Scale = 2;
        private static readonly Brush Text = Brushes.White;
        private static readonly Brush Muted = HubPaint.Solid("#B4BDD3");
        private static readonly Brush Tile = HubPaint.Solid("#26FFFFFF");

        private Border _card = new();

        public HubProfileCard? Data {
            get => (HubProfileCard?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        private static TextBlock Line(string text, double size, Brush color, bool isBold = false, double above = 0) => new() {
            Text = text,
            FontSize = size,
            Foreground = color,
            FontWeight = isBold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, above, 0, 0)
        };

        private void Build() {
            if (Data is not { } data) {
                Content = null;
                return;
            }

            var card = new StackPanel();
            card.Children.Add(Line("GameScrobbler", 14, Muted, true));
            card.Children.Add(Line(data.Name, 28, Text, true, 16));
            card.Children.Add(Line(data.Text, 14, Muted, above: 4));
            var tiles = new UniformGrid { Columns = 2, Margin = new Thickness(-5, 15, -5, 0) };
            foreach (var tile in data.Tiles) {
                var figure = new StackPanel();
                figure.Children.Add(Line(tile.Value, 22, Text, true));
                figure.Children.Add(Line(tile.Label, 12.5, Muted, above: 2));
                tiles.Children.Add(new Border { Background = Tile, CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 11), Margin = new Thickness(5), Child = figure });
            }

            card.Children.Add(tiles);
            if (data.Games.Count > 0) {
                card.Children.Add(Line(Loc.native_dashboard_most_played(), 14, Text, true, 18));
                var games = new UniformGrid { Columns = 3, Margin = new Thickness(-5, 8, -5, 0) };
                foreach (var row in data.Games) {
                    games.Children.Add(Game(row));
                }

                card.Children.Add(games);
            }

            card.Children.Add(Line("gamescrobbler.com", 13, Muted, true, 20));
            _card = new Border {
                Width = CardWidth,
                Padding = new Thickness(28, 24, 28, 24),
                Background = new LinearGradientBrush(Color.FromRgb(0x23, 0x2A, 0x4D), Color.FromRgb(0x12, 0x14, 0x20), 60),
                Child = card
            };
            AutomationProperties.SetName(this, Loc.hub_profile_share());
            var content = new StackPanel();
            content.Children.Add(new Viewbox { Child = _card, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
            content.Children.Add(HubImage.Buttons(this, DrawAsync, () => "game-scrobbler-profile.png"));
            Content = content;
        }

        private static StackPanel Game(HubRow row) {
            var cover = new Grid { Height = 190 };
            cover.Children.Add(new Border {
                CornerRadius = new CornerRadius(8),
                Background = Tile,
                Child = new TextBlock { Text = row.Initial, FontSize = 44, FontWeight = FontWeights.Bold, Foreground = Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
            cover.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = HubSceneView.CoverBrush(row) });
            var name = Line(row.Title, 13, Text, true, 7);
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var game = new StackPanel { Margin = new Thickness(5) };
            game.Children.Add(cover);
            game.Children.Add(name);
            game.Children.Add(Line(row.Value ?? string.Empty, 12.5, Muted));
            return game;
        }

        internal async Task<BitmapSource> DrawAsync(CancellationToken cancellationToken) {
            await HubImage.WaitForAsync(Data?.Games ?? [], cancellationToken);
            return HubImage.Draw(_card, Scale);
        }
    }
}
