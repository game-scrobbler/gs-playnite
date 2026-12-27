using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using Playnite;

namespace GsPlugin.View {
    /// <summary>What a page of the native dashboard shows. The view has one template per block type.</summary>
    internal sealed class HubContent {
        public List<HubFilter> Filters { get; } = [];
        public List<object> Blocks { get; } = [];

        /// <summary>Position in a paged list. <see cref="Total"/> is 0 when the page has none.</summary>
        public int Offset { get; init; }
        public int PageSize { get; init; }
        public long Total { get; init; }
    }

    internal delegate Task<HubContent> HubLoader(IGsHubClient hub, HubQuery query, CancellationToken cancellationToken);

    /// <summary>What the user has selected on a page, and the detail page opened from it.</summary>
    internal sealed class HubQuery {
        private readonly Dictionary<string, string> _values = [];
        private HubQuery? _parent;
        private HubQuery? _detail;

        /// <summary>Set on a detail page. A tab uses its <see cref="HubPage"/> instead.</summary>
        public string? Title { get; private init; }
        public HubLoader? Load { get; private init; }
        public bool HasSearch { get; private init; }

        /// <summary>The page to show: the last opened one.</summary>
        public HubQuery Current => _detail?.Current ?? this;
        public bool IsDetail => _parent != null;

        public void Open(string title, HubLoader load, bool hasSearch = false) =>
            _detail = new HubQuery { Title = title, Load = load, HasSearch = hasSearch, _parent = this };

        /// <summary>Returns to the page this one was opened from.</summary>
        public void Close() {
            if (_parent != null) {
                _parent._detail = null;
            }
        }

        public int Offset { get; set; }
        public string Search { get; set; } = string.Empty;

        public string Get(string key, string fallback = "") => _values.GetValueOrDefault(key, fallback);

        /// <summary>Another selection starts at the first page. Returns whether it changed.</summary>
        public bool Set(string key, string value, string fallback = "") {
            if (Get(key, fallback) == value) {
                return false;
            }

            _values[key] = value;
            Offset = 0;
            return true;
        }
    }

    internal sealed record HubOption(string Value, string Label);

    /// <summary>A selection above the content. <paramref name="Selected"/> is the current value.</summary>
    internal sealed record HubFilter(string Key, string Label, string Selected, IReadOnlyList<HubOption> Options);

    /// <summary>Something the user can do.</summary>
    /// <param name="Run">Returns an error to show, or null.</param>
    /// <param name="Confirm">A question to ask first, for what cannot be undone or becomes public.</param>
    /// <param name="Done">Shown afterwards. Without it the page is reloaded.</param>
    internal sealed record HubAction(string Label, Func<CancellationToken, Task<string?>> Run, string? Confirm = null, string? Done = null);

    /// <summary>An input. <see cref="Text"/> follows what the user enters.</summary>
    internal sealed class HubField(string label, string text = "") {
        public string Label { get; } = label;
        public string Text { get; set; } = text;
        public int MaxLength { get; init; } = 200;
        public bool IsMultiline { get; init; }
        public bool IsSecret { get; init; }

        /// <summary>Turns the input into a selection of these.</summary>
        public IReadOnlyList<HubOption>? Options { get; init; }

        /// <summary>What the drop-down binds to, so an unused one cannot clear the text.</summary>
        public string? Choice {
            get => Text;
            set {
                if (IsChoice && value != null) {
                    Text = value;
                }
            }
        }

        public bool IsChoice => Options != null;
        public bool IsText => !IsChoice && !IsSecret;
        public double MinHeight => IsMultiline ? 90 : 0;
        public TextWrapping Wrapping => IsMultiline ? TextWrapping.Wrap : TextWrapping.NoWrap;
    }

    internal sealed record HubForm(string? Title, IReadOnlyList<HubField> Fields, HubAction Submit);

    /// <summary>A circle of the universe graph, placed on a canvas of <see cref="HubGraph.Width"/>.</summary>
    internal sealed record HubNode(double X, double Y, double Size, string Label, string Tooltip, bool IsGroup, bool ShowsLabel, HubAction? Open) {
        public double Left => X - (Size / 2);
        public double Top => Y - (Size / 2);
    }

    internal sealed record HubGraph(Geometry Links, IReadOnlyList<HubNode> Nodes) {
        internal const double Width = 1100;
        internal const double Height = 800;
    }

    internal sealed record HubTile(string Label, string Value);

    internal sealed record HubTiles(IReadOnlyList<HubTile> Tiles);

    /// <summary>A labelled bar. <paramref name="Share"/> is its size next to the largest one, 0 to 1.</summary>
    internal sealed record HubBar(string Name, string Value, double Share) {
        // Laid out as a proportion because a fixed width gets clipped in a narrow window, which
        // makes different values look the same.
        public GridLength Filled => new(Share, GridUnitType.Star);
        public GridLength Rest => new(1 - Share, GridUnitType.Star);
    }

    internal sealed record HubBars(string Title, IReadOnlyList<HubBar> Bars);

    /// <summary>Bar lists side by side.</summary>
    internal sealed record HubBarGroup(IReadOnlyList<HubBars> Lists);

    internal sealed record HubColumn(string Label, string Value, string Tooltip, double BarHeight);

    internal sealed record HubChart(string Title, IReadOnlyList<HubColumn> Columns, string EmptyText) {
        public bool HasData => Columns.Any(c => c.BarHeight > 0);
    }

    internal sealed record HubRow(string Title, string? Detail = null, string? Value = null, string? ImageUrl = null, IReadOnlyList<HubAction>? Actions = null, HubAction? Open = null) {
        private ImageSource? _image;

        /// <summary>Loaded when the row is bound, which is on the UI thread.</summary>
        public ImageSource? Image => _image ??= LoadImage();
        public bool HasLink => Open != null;
        public bool HasImage => IsWebImage(ImageUrl);

        internal static bool IsWebImage(string? url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

        private ImageSource? LoadImage() {
            if (!HasImage) {
                return null;
            }

            try {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(ImageUrl!);
                image.DecodePixelWidth = 72;
                image.EndInit();

                // Without a handler a failed download is raised on the dispatcher.
                image.DownloadFailed += (_, _) => { };
                image.DecodeFailed += (_, _) => { };
                return image;
            }
            catch (Exception ex) {
                GsLogger.Warn($"Could not load a dashboard image: {ex.Message}");
                return null;
            }
        }
    }

    internal sealed record HubRows(string? Title, IReadOnlyList<HubRow> Rows, string EmptyText) {
        public bool IsEmpty => Rows.Count == 0;
    }

    internal sealed record HubText(string? Title, string Text);

    internal sealed record HubButtons(IReadOnlyList<HubAction> Actions);

    /// <summary>Text for figures, in the user's culture.</summary>
    internal static class HubFormat {
        /// <summary>Height in pixels of a chart's longest bar.</summary>
        internal const double MaxBarHeight = 110;

        public static string Number(double? value) =>
            (value ?? 0).ToString("N0", CultureInfo.CurrentCulture);

        public static string Percent(double? value) =>
            Loc.hub_percent((value ?? 0).ToString("0.#", CultureInfo.CurrentCulture));

        public static string Date(DateTimeOffset? value) =>
            value?.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) ?? string.Empty;

        public static string DateAndTime(DateTimeOffset? value) =>
            value?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;

        public static string Hours(double? hours) => Duration((hours ?? 0) * 3600);

        public static string Duration(double? value) {
            var seconds = (long)Math.Round(value ?? 0);
            if (seconds is > 0 and < 60) {
                return Loc.native_dashboard_under_a_minute();
            }

            var hours = seconds / 3600;
            var minutes = (seconds % 3600) / 60;
            if (hours == 0) {
                return Loc.native_dashboard_minutes(Number(minutes));
            }

            // Minutes stop meaning anything next to a three-digit number of hours.
            return minutes == 0 || hours >= 100
                ? Loc.native_dashboard_hours(Number(hours))
                : Loc.native_dashboard_hours_minutes(Number(hours), Number(minutes));
        }

        /// <summary>The server names platforms by id, such as "steam".</summary>
        public static string Platform(string? id) => id?.ToLowerInvariant() switch {
            null => string.Empty,
            "gog" => "GOG",
            "playstation" => "PlayStation",
            "battlenet" => "Battle.net",
            "itch" => "itch.io",
            _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id.Replace('_', ' '))
        };

        /// <summary>The largest entries first, each next to the largest one.</summary>
        public static IReadOnlyList<HubBar> Bars(IEnumerable<(string? name, double value)> items, Func<double?, string> format, int limit = 10) {
            var list = items
                .Where(i => i.value > 0 && !string.IsNullOrEmpty(i.name))
                .OrderByDescending(i => i.value)
                .Take(limit)
                .ToList();
            return list.Select(i => new HubBar(i.name!, format(i.value), i.value / list[0].value)).ToList();
        }

        /// <summary>Only the tallest column is labelled; the others say it in the tooltip.</summary>
        public static IReadOnlyList<HubColumn> Columns(IReadOnlyList<(string label, string name, double value)> items, Func<double?, string> format) {
            var max = items.Count > 0 ? items.Max(i => i.value) : 0;
            var labelled = false;
            return items.Select(i => {
                var isTallest = !labelled && i.value > 0 && i.value >= max;
                labelled |= isTallest;
                return new HubColumn(
                    i.label,
                    isTallest ? format(i.value) : string.Empty,
                    $"{i.name}: {format(i.value)}",

                    // Anything above zero stays visible, however small next to the maximum.
                    i.value <= 0 ? 0 : Math.Max(2, MaxBarHeight * i.value / max));
            }).ToList();
        }

        /// <summary>AI texts are Markdown, which is shown as plain text.</summary>
        public static string PlainText(string? markdown) =>
            string.Join("\n", (markdown ?? string.Empty)
                .Replace("\r", string.Empty)
                .Split('\n')
                .Select(line => line.TrimStart('#', ' ').Replace("**", string.Empty)))
            .Trim();
    }
}
