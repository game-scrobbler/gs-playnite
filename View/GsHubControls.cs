#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>Formatted text from an AI.</summary>
    internal sealed record HubMarkdown(string? Title, string Text);

    /// <summary>A cell. <paramref name="Order"/> sorts the figures, and texts without one by themselves.</summary>
    internal sealed record HubCell(string Text, double? Order = null);

    internal sealed record HubLine(IReadOnlyList<HubCell> Cells, HubAction? Open = null);

    /// <summary>A table that sorts by the column the user selects. The first column takes the free space.</summary>
    internal sealed record HubTable(string? Title, IReadOnlyList<string> Columns, IReadOnlyList<HubLine> Lines) {
        public bool HasData => Lines.Count > 0;

        /// <summary>Otherwise a long table starts with its first lines.</summary>
        public bool ShowsAll { get; init; }
    }

    /// <summary>Colors of <see cref="HubPlotPen"/> for elements in XAML, by their number.</summary>
    internal static class HubHue {
        public static readonly DependencyProperty IndexProperty = DependencyProperty.RegisterAttached(
            "Index", typeof(int), typeof(HubHue), new PropertyMetadata(-1, Changed));

        public static int GetIndex(DependencyObject element) => (int)element.GetValue(IndexProperty);

        public static void SetIndex(DependencyObject element, int value) => element.SetValue(IndexProperty, value);

        private static void Changed(DependencyObject element, DependencyPropertyChangedEventArgs e) {
            if (e.NewValue is not int index || index < 0 || element is not FrameworkElement owner) {
                return;
            }

            var brush = HubPlotPen.Hue(owner, index);
            switch (element) {
                case TextBlock text:
                    text.Foreground = brush;
                    break;
                case Border border:
                    border.Background = brush;
                    break;
            }
        }
    }

    /// <summary>Elements built in code, in the theme's colors.</summary>
    internal static class HubBuild {
        public static TextBlock Text(string text, double size = 14, bool isMuted = false, bool isBold = false) {
            var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = isBold ? FontWeights.SemiBold : FontWeights.Normal };
            block.SetResourceReference(TextBlock.ForegroundProperty, isMuted ? "TextBrushDarker" : "TextBrush");
            return block;
        }

        /// <summary>A button without the theme's frame.</summary>
        public static Button Plain(object content, Action click, string? name = null) {
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            frame.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            frame.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var button = new Button {
                Content = content,
                Template = new ControlTemplate(typeof(Button)) { VisualTree = frame },
                Cursor = Cursors.Hand,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(0)
            };
            if (name != null) {
                button.ToolTip = name;
                System.Windows.Automation.AutomationProperties.SetName(button, name);
            }

            button.Click += (_, e) => {
                e.Handled = true;
                click();
            };
            return button;
        }

        public static Border Rule() {
            var line = new Border { Height = 1, Opacity = 0.5, SnapsToDevicePixels = true };
            line.SetResourceReference(Border.BackgroundProperty, "NormalBorderBrush");
            return line;
        }
    }

    /// <summary>
    /// Shows the Markdown that AI texts use. Only links to the website itself can be selected: a
    /// text from an AI can hold any address, so others show where they lead and stay text.
    /// </summary>
    internal sealed partial class HubMarkdownView : StackPanel {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            nameof(Text), typeof(string), typeof(HubMarkdownView), new PropertyMetadata(null, (view, _) => ((HubMarkdownView)view).Build()));

        public string? Text {
            get => (string?)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        /// <summary>The text of all blocks, for tests.</summary>
        internal string Shown => string.Join("\n", Blocks(this).Select(t => TextOf(t.Inlines)));

        /// <summary>The links of all blocks, for tests.</summary>
        internal IEnumerable<Hyperlink> Links => Blocks(this).SelectMany(t => LinksOf(t.Inlines));

        private static string TextOf(InlineCollection inlines) =>
            string.Concat(inlines.Select(i => i is Run run ? run.Text : i is Span span ? TextOf(span.Inlines) : string.Empty));

        private static IEnumerable<Hyperlink> LinksOf(InlineCollection inlines) =>
            inlines.OfType<Span>().SelectMany(s => s is Hyperlink link ? new[] { link } : LinksOf(s.Inlines));

        private static IEnumerable<TextBlock> Blocks(Panel panel) => panel.Children.Cast<UIElement>()
            .SelectMany(c => c is Panel inner ? Blocks(inner) : c is TextBlock text ? [text] : Enumerable.Empty<TextBlock>());

        private void Build() {
            Children.Clear();
            try {
                AddBlocks();
            }
            catch (RegexMatchTimeoutException) {
                // Nothing an AI would normally write. It can still be read without its formatting.
                Children.Clear();
                Children.Add(HubBuild.Text(Text ?? string.Empty, 14.5));
            }
        }

        private void AddBlocks() {
            var lines = (Text ?? string.Empty).Replace("\r", string.Empty).Split('\n');
            var paragraph = new List<string>();
            var table = new List<string>();

            void Flush() {
                if (paragraph.Count > 0) {
                    Add(string.Join("\n", paragraph), 14.5, new Thickness(0, 0, 0, 12));
                    paragraph.Clear();
                }

                if (table.Count > 0) {
                    AddTable(table);
                    table.Clear();
                }
            }

            foreach (var raw in lines) {
                var line = raw.Trim();
                if (line.StartsWith("|", StringComparison.Ordinal)) {
                    if (table.Count == 0) {
                        Flush();
                    }

                    table.Add(line);
                    continue;
                }

                if (table.Count > 0) {
                    Flush();
                }

                if (line.Length == 0) {
                    Flush();
                }
                else if (Heading.Match(line) is { Success: true } heading) {
                    Flush();
                    Add(heading.Groups[2].Value, heading.Groups[1].Length switch { 1 => 22, 2 => 19, _ => 16 }, new Thickness(0, Children.Count == 0 ? 0 : 10, 0, 8), isBold: true);
                }
                else if (RuleLine.IsMatch(line)) {
                    Flush();
                    var rule = HubBuild.Rule();
                    rule.Margin = new Thickness(0, 4, 0, 16);
                    Children.Add(rule);
                }
                else if (Item.Match(line) is { Success: true } item) {
                    Flush();
                    var depth = Math.Min(3, (raw.Length - raw.TrimStart().Length) / 2);
                    var row = new DockPanel { Margin = new Thickness(6 + (depth * 18), 0, 0, 6) };
                    var marker = HubBuild.Text(char.IsDigit(item.Groups[1].Value[0]) ? item.Groups[1].Value : "•", 14.5);
                    marker.SetResourceReference(TextBlock.ForegroundProperty, "GlyphBrush");
                    marker.Margin = new Thickness(0, 0, 10, 0);
                    row.Children.Add(marker);
                    row.Children.Add(Block(item.Groups[2].Value, 14.5, false));
                    Children.Add(row);
                }
                else if (line.StartsWith(">", StringComparison.Ordinal)) {
                    Flush();
                    var quote = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
                    var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 0, 12, 0) };
                    bar.SetResourceReference(Border.BackgroundProperty, "GlyphBrush");
                    quote.Children.Add(bar);
                    quote.Children.Add(Block(line.TrimStart('>', ' '), 14.5, false));
                    Children.Add(quote);
                }
                else {
                    paragraph.Add(line);
                }
            }

            Flush();
            if (Children.Count > 0 && Children[^1] is FrameworkElement last) {
                last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, 0, 0);
            }
        }

        private void Add(string text, double size, Thickness margin, bool isBold = false) {
            var block = Block(text, size, isBold);
            block.Margin = margin;
            Children.Add(block);
        }

        private void AddTable(IReadOnlyList<string> lines) {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            var rows = lines.Select(l => l.Trim('|').Split('|').Select(c => c.Trim()).ToList())
                .Where(r => !r.All(c => c.All(ch => ch is '-' or ':' or ' ')))
                .ToList();
            for (var i = 0; i < rows.Count; i++) {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (var j = 0; j < rows[i].Count; j++) {
                    if (grid.ColumnDefinitions.Count <= j) {
                        grid.ColumnDefinitions.Add(new ColumnDefinition());
                    }

                    var cell = Block(rows[i][j], 13.5, i == 0);
                    cell.Margin = new Thickness(0, 5, 14, 5);
                    Grid.SetRow(cell, i);
                    Grid.SetColumn(cell, j);
                    grid.Children.Add(cell);
                }
            }

            Children.Add(grid);
        }

        private static TextBlock Block(string text, double size, bool isBold) {
            var block = HubBuild.Text(string.Empty, size, isBold: isBold);
            block.LineHeight = size * 1.55;
            Append(block.Inlines, text);
            return block;
        }

        private static void Append(InlineCollection inlines, string text) {
            var last = 0;
            foreach (Match match in Token.Matches(text)) {
                inlines.Add(new Run(text[last..match.Index]));
                last = match.Index + match.Length;
                if (match.Groups["label"] is { Success: true } label) {
                    var isImage = match.Value[0] == '!';
                    AppendLink(inlines, label.Value, isImage ? string.Empty : match.Groups["url"].Value);
                }
                else if (match.Groups["bold"] is { Success: true } bold) {
                    var span = new Span { FontWeight = FontWeights.SemiBold };
                    Append(span.Inlines, bold.Value);
                    inlines.Add(span);
                }
                else if (match.Groups["thin"] is { Success: true } thin) {
                    var span = new Span { FontStyle = FontStyles.Italic };
                    Append(span.Inlines, thin.Value);
                    inlines.Add(span);
                }
                else {
                    inlines.Add(new Run(match.Groups["code"].Value) { FontFamily = new FontFamily("Consolas") });
                }
            }

            inlines.Add(new Run(text[last..]));
        }

        private static void AppendLink(InlineCollection inlines, string label, string url) {
            if (GsHubShell.OwnPage(url) is not { } page || GsHubShell.Browse(label, page) is not { } open) {
                Append(inlines, label);
                if (url.Length > 0 && url != label) {
                    inlines.Add(new Run(label.Length == 0 ? url : $" ({url})"));
                }

                return;
            }

            var link = new Hyperlink { ToolTip = page };
            link.SetResourceReference(TextElement.ForegroundProperty, "GlyphBrush");
            if (label.Length == 0) {
                link.Inlines.Add(new Run(page));
            }
            else {
                Append(link.Inlines, label);
            }

            link.Click += async (_, e) => {
                e.Handled = true;
                try {
                    if (await open.Run(CancellationToken.None) is { } error) {
                        MessageBox.Show(error, GsLocalization.Get("LOCGsPluginErrorDialogTitle", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                catch (Exception ex) {
                    // Nothing awaits this, so it would end Playnite.
                    GsLogger.Error("Opening a link from the dashboard failed", ex);
                }
            };
            inlines.Add(link);
        }

        /// <summary>Declared before the patterns, because static fields start in this order.</summary>
        private static readonly TimeSpan _patternTimeout = TimeSpan.FromSeconds(1);

        private static readonly Regex Heading = new(@"^(#{1,6})\s+(.*)$", RegexOptions.Compiled, _patternTimeout);

        private static readonly Regex Item = new(@"^([-*+]|\d{1,3}[.)])\s+(.*)$", RegexOptions.Compiled, _patternTimeout);

        private static readonly Regex RuleLine = new(@"^([-*_])\s*(\1\s*){2,}$", RegexOptions.Compiled, _patternTimeout);

        private static readonly Regex Token = new(@"!?\[(?<label>[^\]]*)\]\(\s*<?(?<url>[^)\s>]*)[^)]*\)|\*\*(?<bold>.+?)\*\*|(?<![\w*])\*(?<thin>[^*\s][^*]*?)\*(?![\w*])|`(?<code>[^`]+)`", RegexOptions.Compiled, _patternTimeout);
    }

    /// <summary>Shows a <see cref="HubTable"/>.</summary>
    internal sealed class HubTableView : Grid {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(HubTable), typeof(HubTableView), new PropertyMetadata(null, (view, _) => ((HubTableView)view).Reset()));

        private const int FirstLines = 12;
        private int _sorted = -1;
        private bool _isDescending;
        private bool _showsAll;

        public HubTable? Data {
            get => (HubTable?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        /// <summary>Sorts by a column, or turns the order around when it already does.</summary>
        internal void Sort(int column) {
            var isText = Data!.Lines.All(l => l.Cells[column].Order == null);
            _isDescending = _sorted == column ? !_isDescending : !isText;
            _sorted = column;
            Build();
        }

        internal IEnumerable<HubLine> Ordered() {
            var lines = Data!.Lines;
            if (_sorted < 0) {
                return lines;
            }

            var ordered = lines
                .OrderBy(l => l.Cells[_sorted].Order ?? double.MinValue)
                .ThenBy(l => l.Cells[_sorted].Text, StringComparer.CurrentCulture)
                .ToList();
            return _isDescending ? ordered.AsEnumerable().Reverse() : ordered;
        }

        private void Reset() {
            _sorted = -1;
            _showsAll = false;
            Build();
        }

        private void Build() {
            Children.Clear();
            RowDefinitions.Clear();
            ColumnDefinitions.Clear();
            if (Data is not { HasData: true } data) {
                return;
            }

            for (var i = 0; i < data.Columns.Count; i++) {
                ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto, MinWidth = i == 0 ? 90 : 0 });
                var column = i;
                var header = HubBuild.Text(data.Columns[i] + (_sorted != i ? string.Empty : _isDescending ? " ↓" : " ↑"), 12.5, isMuted: true, isBold: true);
                header.TextWrapping = TextWrapping.NoWrap;
                Place(HubBuild.Plain(header, () => Sort(column)), 0, i);
            }

            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var lines = Ordered().Take(_showsAll || data.ShowsAll ? int.MaxValue : FirstLines).ToList();
            foreach (var line in lines) {
                var row = RowDefinitions.Count;
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var rule = HubBuild.Rule();
                rule.VerticalAlignment = VerticalAlignment.Top;
                SetRow(rule, row);
                SetColumnSpan(rule, data.Columns.Count);
                Children.Add(rule);
                for (var i = 0; i < line.Cells.Count; i++) {
                    var text = HubBuild.Text(line.Cells[i].Text, 13);
                    text.TextWrapping = TextWrapping.NoWrap;
                    text.TextTrimming = TextTrimming.CharacterEllipsis;
                    text.ToolTip = i == 0 ? line.Cells[i].Text : null;
                    if (i == 0 && line.Open is { } open) {
                        text.SetResourceReference(TextBlock.ForegroundProperty, "GlyphBrush");
                        Place(HubBuild.Plain(text, () => HubRequestArgs.Raise(this, open)), row, i);
                    }
                    else {
                        Place(text, row, i);
                    }
                }
            }

            if (lines.Count < data.Lines.Count) {
                var more = HubBuild.Text(Loc.hub_table_all(data.Lines.Count.ToString("N0", CultureInfo.CurrentCulture)), 13);
                more.SetResourceReference(TextBlock.ForegroundProperty, "GlyphBrush");
                var button = HubBuild.Plain(more, () => {
                    _showsAll = true;
                    Build();
                });
                button.HorizontalAlignment = HorizontalAlignment.Left;
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                SetColumnSpan(button, data.Columns.Count);
                Place(button, RowDefinitions.Count - 1, 0);
            }
        }

        private void Place(FrameworkElement element, int row, int column) {
            element.Margin = new Thickness(column == 0 ? 0 : 22, 8, 0, 8);
            if (column > 0) {
                element.HorizontalAlignment = HorizontalAlignment.Right;
            }

            SetRow(element, row);
            SetColumn(element, column);
            Children.Add(element);
        }
    }
}
