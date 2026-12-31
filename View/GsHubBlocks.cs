#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GsPlugin.Api;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>What a page of the native dashboard shows. The view has one template per block type.</summary>
    internal sealed class HubContent {
        public List<HubFilter> Filters { get; } = [];
        public IEnumerable<HubFilter> Tabs => Filters.Where(f => f.IsTabs);
        public IEnumerable<HubFilter> Choices => Filters.Where(f => !f.IsTabs);
        public List<object> Blocks { get; } = [];

        /// <summary>Position in a paged list. <see cref="Total"/> is 0 when the page has none.</summary>
        public int Offset { get; init; }
        public int PageSize { get; init; }
        public long Total { get; init; }

        /// <summary>For a view of a page that the page's search does not narrow down.</summary>
        public bool HidesSearch { get; set; }

        /// <summary>What the search looks for, when it is not a game's name.</summary>
        public string? SearchLabel { get; init; }

        /// <summary>
        /// The generation to start by itself, because the page has no result yet. Whoever shows
        /// the page decides whether it still may.
        /// </summary>
        public HubAction? FirstRun { get; init; }

        /// <summary>The same page while a generation runs, without the buttons that start one.</summary>
        public HubContent WhileGenerating() {
            static List<HubAction> Others(IEnumerable<HubAction> actions) => actions.Where(a => !a.IsGeneration).ToList();
            var content = new HubContent();
            content.Filters.AddRange(Filters);
            content.Blocks.AddRange(Blocks.Select(b => b switch {
                HubStart start => start with { Actions = Others(start.Actions) },
                HubButtons buttons => new HubButtons(Others(buttons.Actions)),
                _ => b
            }));
            return content.WithoutEmptyBlocks();
        }

        /// <summary>Leaves out the page's own offers to link this PC, because there is always one around the page.</summary>
        public HubContent WithoutLinks() {
            static List<HubAction> Others(IEnumerable<HubAction> actions) => actions.Where(a => a.Label != Loc.hub_link_open()).ToList();
            static object Strip(object block) => block switch {
                HubStart start => start with { Actions = Others(start.Actions) },
                HubButtons buttons => new HubButtons(Others(buttons.Actions)),
                HubPanels panels => new HubPanels(panels.Items.Select(Strip).ToList()),

                // Other lists stay the same object, because a page can hold on to its rows.
                HubRows rows when rows.Rows.Any(r => r.Actions?.Any(a => a.Label == Loc.hub_link_open()) == true) =>
                    new HubRows(rows.Title, rows.Rows.Select(r => r with { Actions = Others(r.Actions ?? []) }).ToList(), rows.EmptyText, rows.Layout),
                _ => block
            };
            for (var i = 0; i < Blocks.Count; i++) {
                Blocks[i] = Strip(Blocks[i]);
            }

            Blocks.RemoveAll(b => b is HubButtons { Actions.Count: 0 });
            return this;
        }

        /// <summary>Every list on the page, also those beside others.</summary>
        public IEnumerable<HubRows> Lists => Blocks.Concat(Blocks.OfType<HubPanels>().SelectMany(p => p.Items)).OfType<HubRows>();

        /// <summary>Everything that can show a cover Playnite has.</summary>
        public IEnumerable<HubRow> Covers => Lists.SelectMany(l => l.Rows).Concat(Blocks.OfType<IHubCovers>().SelectMany(b => b.Covers));

        private static bool HasSomething(object block) => block switch {
            HubRows rows => !rows.IsEmpty,
            HubChart chart => chart.HasData,
            HubPlotData plot => plot.HasData,
            HubTable table => table.HasData,
            HubBars bars => bars.Bars.Count > 0,
            HubBarGroup group => group.Lists.Any(l => l.Bars.Count > 0),
            HubPanels panels => panels.Items.Count > 0,
            HubTiles tiles => tiles.Tiles.Count > 0,
            HubButtons buttons => buttons.Actions.Count > 0,
            HubText text => !string.IsNullOrEmpty(text.Title) || text.Text.Length > 0,
            _ => true
        };

        /// <summary>Leaves out the lists and charts that have nothing to show.</summary>
        public HubContent WithoutEmptyBlocks() {
            for (var i = Blocks.Count - 1; i >= 0; i--) {
                if (Blocks[i] is HubPanels panels) {
                    Blocks[i] = new HubPanels(panels.Items.Where(HasSomething).ToList());
                }
            }

            Blocks.RemoveAll(b => !HasSomething(b));
            return this;
        }
    }

    internal delegate Task<HubContent> HubLoader(IGsHubClient hub, HubQuery query, CancellationToken cancellationToken);

    /// <summary>What the user has selected on a page, and the detail page opened from it.</summary>
    internal sealed class HubQuery {
        private readonly Dictionary<string, string> _values = [];
        private HubQuery? _parent;
        private HubQuery? _detail;
        private HubAction? _next;
        private string _search = string.Empty;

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
        public void Close() => Close(null);

        /// <summary>Returns to this page from everything that was opened from it.</summary>
        public void CloseDetails() => _detail = null;

        /// <summary>Returns to the page this one was opened from, and continues there with an action.</summary>
        public void Close(HubAction? next) {
            if (_parent != null) {
                _parent._detail = null;
                _parent._next = next;
            }
        }

        /// <summary>The action to continue with, once.</summary>
        public HubAction? TakeNext() {
            var next = _next;
            _next = null;
            return next;
        }

        public int Offset { get; set; }

        public string Search {
            get => _search;
            set {
                if (_search != value) {
                    _search = value;
                    Picked.Clear();
                }
            }
        }

        /// <summary>What the chat is asked about, instead of a platform.</summary>
        public HubChatScope? Scope { get; set; }

        /// <summary>The games to change at once. Another selection of games starts over.</summary>
        public HashSet<string> Picked { get; } = [];

        public string Get(string key, string fallback = "") => _values.GetValueOrDefault(key, fallback);

        /// <summary>Another selection starts at the first page. Returns whether it changed.</summary>
        public bool Set(string key, string value, string fallback = "") {
            if (Get(key, fallback) == value) {
                return false;
            }

            _values[key] = value;
            Offset = 0;
            Picked.Clear();
            return true;
        }

        /// <summary>Like <see cref="Set"/>, for what does not change which games are shown.</summary>
        public void Pick(string key, string value) {
            _values[key] = value;
            Picked.Clear();
        }
    }

    internal sealed record HubOption(string Value, string Label);

    /// <summary>A selection above the content. <paramref name="Selected"/> is the current value.</summary>
    internal sealed record HubFilter(string Key, string Label, string Selected, IReadOnlyList<HubOption> Options) {
        /// <summary>Shows every option at once. For a page's main selection.</summary>
        public bool IsTabs { get; init; }
    }

    /// <summary>A tab to open. <paramref name="Prepare"/> changes what it shows.</summary>
    internal sealed record HubTab(string PageId, Action<HubQuery> Prepare);

    /// <summary>Something the user can do.</summary>
    /// <param name="Run">Returns an error to show, or null.</param>
    /// <param name="Confirm">A question to ask first, for what cannot be undone or becomes public.</param>
    /// <param name="Done">Shown afterwards. Without it the page is reloaded.</param>
    internal sealed record HubAction(string Label, Func<CancellationToken, Task<string?>> Run, string? Confirm = null, string? Done = null) {
        /// <summary>The main thing to do on the page.</summary>
        public bool IsPrimary { get; init; }

        /// <summary>Takes minutes, which the user is told meanwhile.</summary>
        public bool IsGeneration { get; init; }

        /// <summary>The platform a generation is for.</summary>
        public string? Source { get; init; }

        /// <summary>Reloads the page also when <see cref="Done"/> is shown.</summary>
        public bool Reloads { get; init; }

        /// <summary>Says more than a short label.</summary>
        public string? Hint { get; init; }

        /// <summary>The game whose page this opens.</summary>
        public long? GameId { get; init; }

        /// <summary>Changes which tabs are kept at the top.</summary>
        public bool ChangesTabs { get; init; }

        /// <summary>Opens another tab afterwards.</summary>
        public HubTab? Tab { get; init; }

        /// <summary>Only changes what is on screen, so nothing is loaded again.</summary>
        public Action? Local { get; init; }

        public static HubAction OnScreen(string label, Action run) => new(label, _ => Task.FromResult<string?>(null)) { Local = run };
    }

    /// <summary>An input. <see cref="Text"/> follows what the user enters.</summary>
    internal sealed class HubField(string label, string text = "") {
        private readonly string _original = text;

        public string Label { get; } = label;
        public string Text { get; set; } = text;

        /// <summary>Whether the user entered something, which a reload would lose.</summary>
        public bool IsChanged => Text != _original;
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

    internal sealed record HubTile(string Label, string Value, string? Note = null) {
        public HubMark? Mark { get; init; }

        /// <summary>Opens where the figure comes from.</summary>
        public HubAction? Info { get; init; }

        /// <summary>In full, because a narrow tile cuts it off.</summary>
        public string Tooltip => string.IsNullOrEmpty(Note) ? $"{Label}: {Value}" : $"{Label}: {Value}, {Note}";
    }

    internal sealed record HubTiles(IReadOnlyList<HubTile> Tiles) {
        public string? Title { get; init; }
    }

    /// <summary>A labelled bar. <paramref name="Share"/> is its size next to the largest one, 0 to 1.</summary>
    internal sealed record HubBar(string Name, string Value, double Share) {
        // Laid out as a proportion because a fixed width gets clipped in a narrow window, which
        // makes different values look the same.
        public GridLength Filled => new(Share, GridUnitType.Star);

        /// <summary>Keeps a small value visible. Nothing is drawn for 0.</summary>
        public double MinFilled => Share > 0 ? 6 : 0;
        public GridLength Rest => new(1 - Share, GridUnitType.Star);
    }

    internal sealed record HubBars(string Title, IReadOnlyList<HubBar> Bars);

    /// <summary>Bar lists side by side.</summary>
    internal sealed record HubBarGroup(IReadOnlyList<HubBars> Lists);

    internal sealed record HubColumn(string Label, string Value, string Tooltip, double BarHeight);

    internal sealed record HubChart(string Title, IReadOnlyList<HubColumn> Columns, string EmptyText) {
        public bool HasData => Columns.Any(c => c.BarHeight > 0);
    }

    internal sealed record HubPlatform(string Name, Geometry? Icon);

    /// <summary>A short mark on a cover. <paramref name="Glyph"/> is from the icon font.</summary>
    internal sealed record HubBadge(string? Glyph, string? Text, string Tooltip);

    /// <summary>A colored symbol in place of an image. <paramref name="Hue"/> is a number of <see cref="HubHue"/>.</summary>
    internal sealed record HubMark(string Glyph, int Hue);

    /// <param name="IsGame">The title is a game's, and the image its cover.</param>
    internal sealed record HubRow(
        string Title,
        string? Detail = null,
        string? Value = null,
        string? ImageUrl = null,
        IReadOnlyList<HubAction>? Actions = null,
        HubAction? Open = null,
        bool IsGame = false) : INotifyPropertyChanged {
        private const int CoverWidth = 300;
        private const int ThumbnailWidth = 80;
        private const int MaxSideActions = 3;

        private ImageSource? _image;
        private bool _isRequested;
        private int _loads;
        private bool _isSelected;
        private bool _isExpanded;

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>The cover file Playnite already has. Preferred over <see cref="ImageUrl"/>.</summary>
        public string? LocalCover { get; set; }

        /// <summary>
        /// For an image to share, whose cover was checked for that. The one in Playnite was not, because the user can have chosen any.
        /// </summary>
        public bool IsForOthers { get; init; }

        /// <summary>Cancelled once the row is no longer on screen, so that its image does not hold up those that are.</summary>
        public CancellationToken Shown { get; set; }

        /// <summary>The game whose cover to show, when it is not the title.</summary>
        public string? CoverTitle { get; init; }
        public string Game => CoverTitle ?? Title;

        /// <summary>The server's cover, for a game that has none in Playnite or in the page's own data.</summary>
        public string? FoundCover { get; private set; }
        public bool NeedsCover => IsGame && LocalCover == null && (!HasImage || IsImageGuess) && FoundCover == null && Game.Length > 0;

        /// <summary>There may be nothing at <see cref="ImageUrl"/>.</summary>
        public bool IsImageGuess { get; init; }

        /// <summary>A cover that could be for adults, so only shown once the server was asked and did not say so.</summary>
        public string? FallbackCover { get; init; }

        /// <summary>Call on the UI thread. The row can already show another cover.</summary>
        internal void ShowLocalCover(string? path) {
            if (path == LocalCover) {
                return;
            }

            // Not kept until the new one is there, because it can be another game's.
            var isWrong = LocalCover != null && _image != null;
            LocalCover = path;
            if (isWrong) {
                _image = null;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image)));
            }

            if (_isRequested) {
                Loading = LoadAsync().LogFaults("Showing a local cover failed");
            }
        }

        /// <summary>Call on the UI thread.</summary>
        internal void ShowFoundCover(string url) {
            FoundCover = url;

            // The local cover can have been found while the server was asked.
            if (_isRequested && LocalCover == null) {
                Loading = LoadAsync().LogFaults("Showing a found cover failed");
            }
        }

        /// <summary>Reads what the row shows below itself once the user expands it.</summary>
        public Func<CancellationToken, Task<IReadOnlyList<HubRow>>>? Expand { get; init; }
        public bool CanExpand => Expand != null;
        public ObservableCollection<HubRow> Children { get; } = [];

        public bool IsExpanded {
            get => _isExpanded;
            private set {
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }

        /// <summary>For a page that changes several games at once.</summary>
        public bool IsSelected {
            get => _isSelected;
            set {
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        /// <summary>From 0 to 1, shown as a bar below the text.</summary>
        public double? Progress { get; init; }
        public GridLength Filled => new(GsNetPolyfills.Clamp(Progress ?? 0, 0, 1), GridUnitType.Star);
        public GridLength Rest => new(1 - GsNetPolyfills.Clamp(Progress ?? 0, 0, 1), GridUnitType.Star);

        public HubMark? Mark { get; init; }

        /// <summary>A dot in this color next to the value. -1 is none.</summary>
        public int ValueHue { get; init; } = -1;
        public bool HasValueHue => ValueHue >= 0;

        internal async Task ToggleAsync(Func<HubRow, string?>? findCover, CancellationToken cancellationToken) {
            if (IsExpanded || Expand == null) {
                IsExpanded = false;
                return;
            }

            if (Children.Count == 0) {
                var rows = await Expand(cancellationToken);
                if (Children.Count == 0) {
                    foreach (var row in new HubRows(null, rows, string.Empty).Rows) {
                        row.LocalCover = findCover?.Invoke(row);
                        row.Shown = Shown;
                        Children.Add(row);
                    }
                }
            }

            IsExpanded = true;
        }

        /// <summary>The last load of <see cref="Image"/>.</summary>
        internal Task Loading { get; private set; } = Task.CompletedTask;

        /// <summary>Null until it is loaded, which starts when the row is bound.</summary>
        public ImageSource? Image {
            get {
                if (!_isRequested) {
                    _isRequested = true;
                    Loading = LoadAsync().LogFaults("Showing a dashboard image failed");
                }

                return _image;
            }
        }

        public bool HasLink => Open != null;
        public bool HasImage => IsWebImage(ImageUrl);
        public bool IsFavorite { get; init; }

        /// <summary>Stands in for the image, for a platform.</summary>
        public Geometry? Icon { get; init; }

        /// <summary>Shown on the cover, next to <see cref="Badges"/> and <see cref="Playtime"/>.</summary>
        public IReadOnlyList<HubPlatform> Platforms { get; init; } = [];
        public IReadOnlyList<HubBadge> Badges { get; init; } = [];
        public string? Playtime { get; init; }

        /// <summary>Shown under a cover instead of <see cref="Value"/>.</summary>
        public string? Caption { get; init; }
        public string? CoverCaption => Caption ?? Value;

        /// <summary>The game this is about, when nothing here opens its page.</summary>
        public long? GameId { get; init; }

        /// <summary>The game to look for in Playnite. Null for a row that only mentions one.</summary>
        public long? LocalGameId => IsGame ? GameId ?? Open?.GameId ?? Actions?.Select(a => a.GameId).FirstOrDefault(i => i != null) : null;

        /// <summary>What the user can do with the game in Playnite.</summary>
        public IReadOnlyList<HubAction> LocalActions { get; private set; } = [];

        /// <summary>Call on the UI thread. The row can already be on screen.</summary>
        internal void ShowLocalActions(IReadOnlyList<HubAction> actions) {
            if (actions.Count == 0 && LocalActions.Count == 0) {
                return;
            }

            LocalActions = actions;
            foreach (var name in new[] { nameof(HasActions), nameof(HasMenu), nameof(LowerActions), nameof(HeroActions) }) {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        public IReadOnlyList<HubAction> AllActions => [.. LocalActions, .. Actions ?? []];
        public bool HasActions => AllActions.Count > 0;

        /// <summary>Beside the text, or below it where they would leave no room for it.</summary>
        public IReadOnlyList<HubAction>? SideActions => IsCard || Actions?.Count > MaxSideActions ? null : Actions;

        /// <summary>A list has a row for every session or achievement, so what Playnite can do stays in the menu.</summary>
        public bool HasMenu => !IsCard && (LocalActions.Count > 0 || Actions?.Count > MaxSideActions);
        public IReadOnlyList<HubAction>? LowerActions => IsCard ? AllActions : null;
        public bool IsCard { get; internal set; }

        /// <summary>More about the game, for the tooltip.</summary>
        public string? About { get; init; }

        /// <summary>Set by the list, so that all its rows line up when only some have an image.</summary>
        public bool ShowsImage { get; internal set; }
        public string Initial => Title.FirstOrDefault(char.IsLetterOrDigit) is var c && c != default ? char.ToUpper(c, CultureInfo.CurrentCulture).ToString() : string.Empty;
        public string CoverTooltip => string.Join("\n", new[] { Title, About, Detail, Value }.Where(t => !string.IsNullOrEmpty(t)));

        /// <summary>A banner has no link of its own, so opening it becomes a button.</summary>
        public IEnumerable<HubAction> HeroActions => Open == null
            ? AllActions
            : [.. LocalActions, Open with { Label = Loc.hub_open_game(), IsPrimary = !LocalActions.Any(a => a.IsPrimary) }, .. Actions ?? []];

        internal static bool IsWebImage(string? url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

        /// <summary>Shows the first image that can be loaded. Until then, and if there is none, the row keeps what it shows.</summary>
        private async Task LoadAsync() {
            var load = ++_loads;
            BitmapImage? image = null;
            if (LocalCover is { } file) {
                image = await Task.Run(() => Decode(file), CancellationToken.None);
                if (file != LocalCover) {
                    return;
                }
            }

            if (image == null && FoundCover is { } found) {
                image = await DownloadAsync(found);
            }

            var own = HasImage ? ImageUrl : FoundCover != null && FoundCover != FallbackCover ? FallbackCover : null;
            if (image == null && _image == null && IsWebImage(own) && load == _loads) {
                image = await DownloadAsync(own!);
            }

            // A cover that was found in the meantime has its own load, but may not be there yet, or fail.
            if (image != null && (load == _loads || _image == null)) {
                _image = image;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image)));
            }
        }

        private Task<BitmapImage?> DownloadAsync(string url) => GsWebImages.LoadAsync(url, IsGame ? CoverWidth : ThumbnailWidth, Shown);

        private static BitmapImage? Decode(string path) {
            try {
                using var file = File.OpenRead(path);
                return GsWebImages.Decode(file, CoverWidth);
            }
            catch (Exception ex) {
                GsLogger.Warn($"Could not read a local cover: {ex.Message}");
                return null;
            }
        }
    }

    internal enum HubLayout {
        List,

        /// <summary>A grid of game covers.</summary>
        Covers,

        /// <summary>One row of game covers, as many as fit.</summary>
        Shelf,

        /// <summary>A card for each row, for longer texts.</summary>
        Cards,

        /// <summary>A banner.</summary>
        Hero
    }

    internal sealed class HubRows {
        public HubRows(string? title, IReadOnlyList<HubRow> rows, string emptyText, HubLayout layout = HubLayout.List) {
            Title = title;
            Rows = rows;
            EmptyText = emptyText;
            Layout = layout;
            var showsImages = rows.Any(r => r.HasImage || r.IsGame || r.Icon != null || r.Mark != null);
            foreach (var row in rows) {
                row.ShowsImage = showsImages;
                row.IsCard = layout == HubLayout.Cards;
            }
        }

        public string? Title { get; }
        public IReadOnlyList<HubRow> Rows { get; }
        public string EmptyText { get; }
        public HubLayout Layout { get; }
        public bool IsEmpty => Rows.Count == 0;
    }

    internal sealed record HubText(string? Title, string Text) {
        private const int ArticleLength = 240;

        /// <summary>A short statement to stand out.</summary>
        public bool IsHeadline { get; init; }
        public string? Note { get; init; }
        public bool IsArticle => !IsHeadline && Text.Length > ArticleLength;
    }

    /// <summary>In place of a page's content while there is none: what will be here and how to get it.</summary>
    internal sealed record HubStart(string Glyph, string Title, string Text, IReadOnlyList<HubAction> Actions);

    internal sealed record HubButtons(IReadOnlyList<HubAction> Actions);

    /// <summary>Text for figures, in the user's culture.</summary>
    internal static class HubFormat {
        /// <summary>Height in pixels of a chart's longest bar.</summary>
        internal const double MaxBarHeight = 124;

        public static string Number(double? value) =>
            (value ?? 0).ToString("N0", CultureInfo.CurrentCulture);

        public static string Games(double? count) => Count(count, Loc.hub_games_one, Loc.hub_games_count);

        public static string Days(double? count) => Count(count, Loc.hub_days_one, Loc.hub_days_count);

        /// <summary>Languages have different plurals, but all of these have a text of their own for one.</summary>
        public static string Count(double? count, Func<string> one, Func<object, string> many) =>
            (long)Math.Round(count ?? 0, MidpointRounding.AwayFromZero) == 1 ? one() : many(Number(count));

        public static string Percent(double? value) =>
            Loc.hub_percent((value ?? 0).ToString("0.#", CultureInfo.CurrentCulture));

        public static string Date(DateTimeOffset? value) =>
            value?.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) ?? string.Empty;

        public static string DateAndTime(DateTimeOffset? value) =>
            value?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;

        /// <summary>How long ago, up to a month. An older time is a date.</summary>
        public static string Ago(DateTimeOffset? value) {
            if (value is not { } time) {
                return string.Empty;
            }

            var days = (DateTime.Now.Date - time.ToLocalTime().Date).Days;
            return (DateTimeOffset.Now - time) switch {
                { TotalMinutes: < 1 } => Loc.hub_ago_now(),
                { TotalMinutes: < 60 } ago => Loc.hub_ago_minutes(Number(Math.Floor(ago.TotalMinutes))),
                { TotalHours: < 12 } ago => Loc.hub_ago_hours(Number(Math.Floor(ago.TotalHours))),
                _ => days switch {
                    0 => Loc.hub_ago_today(),
                    1 => Loc.hub_ago_yesterday(),
                    <= 30 => Loc.hub_ago_days(Number(days)),
                    _ => Date(value)
                }
            };
        }

        public static string Time(DateTimeOffset? value) =>
            value?.ToLocalTime().ToString("t", CultureInfo.CurrentCulture) ?? string.Empty;

        public static string Hours(double? hours) => Duration((hours ?? 0) * 3600);

        /// <summary>Whole hours from the first hour on, for where there is little room.</summary>
        public static string ShortDuration(double? value) =>
            value >= 3600 ? Loc.native_dashboard_hours(Number(Math.Floor(value.Value / 3600))) : Duration(value);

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
