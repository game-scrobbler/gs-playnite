#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.View {
    /// <summary>
    /// The native dashboard: the hub's tabs as WPF pages in the user's Playnite theme. The
    /// alternative to the web hub in <see cref="MySidebarView"/>, chosen in settings.
    ///
    /// <see cref="GsHubPages"/> decides what a page shows. Every page can also be switched to its
    /// web version.
    /// </summary>
    internal partial class GsNativeDashboardView : UserControl, IGsDashboardContent, IDisposable {
        private const double NarrowWidth = 900;

        private readonly IGsHubClient _hub;
        private readonly Func<string, FrameworkElement> _createWebTab;
        private readonly Action _syncLibrary;
        private readonly Action _openSettings;
        private readonly Func<string, IReadOnlyList<string>?, string?>? _findCover;
        private readonly GsLocalGames? _localGames;
        private readonly GsWebCovers _webCovers;
        private readonly DispatcherTimer _searchDelay = new() { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly Dictionary<string, HubQuery> _queries = [];
        private readonly HashSet<string> _webTabs = [];
        private CancellationTokenSource? _load;

        /// <summary>Lives as long as the content on screen, which stays while a refresh runs or after it failed.</summary>
        private CancellationTokenSource? _shownContent;
        private HubQuery? _shown;
        private HubAction? _pendingAction;
        private HubContent? _content;

        /// <summary>Set while an action runs, and completed when it ends.</summary>
        private TaskCompletionSource<bool>? _busy;

        /// <param name="hub">Reads and changes the hub's data.</param>
        /// <param name="createWebTab">Creates the web version of the tab with this id.</param>
        /// <param name="syncLibrary">Starts a library sync.</param>
        /// <param name="openSettings">Opens the plugin settings.</param>
        /// <param name="findCover">Finds the cover file of a game by its title and, when they are known, its Playnite IDs.</param>
        /// <param name="localGames">Plays, installs and shows games in Playnite, and knows their Playnite IDs.</param>
        public GsNativeDashboardView(IGsHubClient hub, Func<string, FrameworkElement> createWebTab, Action syncLibrary, Action openSettings, Func<string, IReadOnlyList<string>?, string?>? findCover = null, GsLocalGames? localGames = null) {
            InitializeComponent();
            SizeChanged += View_SizeChanged;
            AddHandler(HubRequestArgs.Event, new RoutedEventHandler((_, e) => Request(((HubRequestArgs)e).Action)));
            _hub = new ListWatch(this, hub);
            _createWebTab = createWebTab;
            _syncLibrary = syncLibrary;
            _openSettings = openSettings;
            _findCover = findCover;
            _localGames = localGames;
            _webCovers = new GsWebCovers(hub);
            IsOnScreen = () => IsVisible;
            _searchDelay.Tick += (_, _) => Search();
            StartChat();
            StartShell();
            Navigation.SelectedIndex = 0;
            Navigation.SelectionChanged += (_, _) => {
                Observe(ShowPageAsync());
                Observe(RecordVisitAsync());
            };
        }

        public bool IsDisposed { get; private set; }

        internal HubPage Page => (HubPage)Navigation.SelectedItem;

        /// <summary>The selection of the page that is open in the current tab.</summary>
        internal HubQuery Query => QueryOf(Page.Id);

        private HubQuery QueryOf(string pageId) {
            if (!_queries.TryGetValue(pageId, out var query)) {
                _queries[pageId] = query = new HubQuery();
            }

            return query.Current;
        }

        private bool ShowsWeb => _webTabs.Contains(Page.Id);

        /// <summary>The conversation itself, rather than the saved ones or a page opened from it.</summary>
        private bool ShowsChat => Page.IsChat && !Query.IsDetail && Query.Get(GsHubPages.ChatView) != GsHubPages.ChatHistory;

        /// <summary>Reloads every time the dashboard is shown.</summary>
        public async Task OnActivatedAsync() {
            _statusTimer.Start();
            await Task.WhenAll(RefreshAdultImagesAsync(), ShowPageAsync(), RefreshPinsAsync(), RefreshStatusAsync());
            await RecordVisitAsync();
        }

        public void Dispose() {
            IsDisposed = true;
            _searchDelay.Stop();
            _load?.Cancel();
            StopImages();
            _chatRequest?.Cancel();
            StopGenerations();
            CloseWebTab();
            StopShell();
        }

        /// <summary>For content that leaves the screen.</summary>
        private void StopImages() {
            _shownContent?.Cancel();
            _shownContent?.Dispose();
            _shownContent = null;
        }

        internal void Navigate(string pageId) =>
            Navigation.SelectedItem = Navigation.Items.Cast<HubPage>().First(p => p.Id == pageId);

        private static void Observe(Task task) => _ = task.LogFaults("Loading a native dashboard page failed");

        internal async Task ShowPageAsync() {
            _load?.Cancel();
            if (IsDisposed) {
                return;
            }

            var load = _load = new CancellationTokenSource();
            _loadingAdultImageChanges = null;
            var page = Page;
            var query = Query;
            var web = ShowsWeb;
            var chat = ShowsChat;
            var key = KeyOf(page.Id, query);

            var hasSearch = !web && !chat && (query.IsDetail ? query.HasSearch : page.HasSearch);
            if (_shown != query || !hasSearch) {
                SearchPanel.Visibility = Visible(hasSearch);
            }

            if (_shown != query) {
                // Never leave another page's content under this page's title.
                _shown = query;
                StopImages();
                DataContext = _content = null;
                Scroller.ScrollToTop();
            }

            ShowLinkBanner();

            // The web version is always the tab itself, also over a page opened from it.
            PageTitle.Text = web ? page.Title : query.Title ?? page.Title;
            SyncStatusText.Text = LastSync();
            BackButton.Visibility = Visible(query.IsDetail && !web);
            _searchDelay.Stop();
            if (SearchBox.Text.Trim() != query.Search) {
                SearchBox.Text = query.Search;
            }

            NativeActions.Visibility = Visible(!web);
            RefreshButton.Visibility = Visible(!chat);
            NewChatButton.Visibility = Visible(chat);
            ChatHistoryButton.Visibility = Visible(page.IsChat && !query.IsDetail);
            ChatHistoryButton.Content = chat ? Loc.hub_chat_history() : Loc.hub_chat_current();
            ToggleWebButton.Content = web ? Loc.hub_native_version() : Loc.hub_web_version();
            Scroller.Visibility = Visible(!web && !chat);
            ChatPanel.Visibility = Visible(!web && chat);
            WebHost.Visibility = Visible(web);
            CancelConfirmation();
            ShowMessage(null);

            if (web) {
                await OpenWebTabAsync(page.Id);
                return;
            }

            CloseWebTab();
            if (chat) {
                await ShowConversationAsync(query, load.Token);
                return;
            }

            // What is on screen stays, dimmed, so a refresh or another filter does not make the page jump.
            Scroller.Opacity = DataContext == null ? 1 : 0.6;
            ShowMessage(DataContext == null ? Loc.native_dashboard_loading() : IsGenerating(key) ? Loc.hub_generating() : null);
            string? message = null;
            HubContent? content = null;
            var adultImageChanges = 0;
            try {
                await _adultImages;
                load.Token.ThrowIfCancellationRequested();
                _loadingAdultImageChanges = adultImageChanges = _adultImageChanges;
                content = await (query.Load ?? page.Load)(_hub, query, load.Token);
            }
            catch (OperationCanceledException) when (load.IsCancellationRequested) {
                return;
            }
            catch (HubException ex) {
                message = ex.Message;
            }
            catch (Exception ex) {
                message = Loc.native_dashboard_failed();
                GsLogger.Error($"Failed to load the native dashboard page {page.Id}", ex);
                GsSentry.CaptureException(ex, "Failed to load a native dashboard page");
            }

            // A newer load is running and will show its own result.
            if (load != _load) {
                return;
            }

            _loadingAdultImageChanges = null;
            Scroller.Opacity = 1;

            // After a failed refresh the previous content stays, below the message.
            if (content != null) {
                _shownAdultImageChanges = adultImageChanges;
                content.WithoutLinks();
                StopImages();
                _shownContent = new CancellationTokenSource();
                foreach (var row in content.Covers) {
                    row.Shown = _shownContent.Token;
                    row.LocalCover = FindCover(row);
                }

                // Not awaited, because the page is complete without them.
                Observe(ShowLocalGamesAsync(content.Covers));

                SearchPanel.Visibility = Visible(hasSearch && !content.HidesSearch);
                SearchLabel.Text = content.SearchLabel ?? Loc.hub_search_hint();
                ShowPager(content);
                _content = content;
                if (content.FirstRun is { } firstRun && MayStart(key)) {
                    // Not awaited, because Playnite waits for the page.
                    Observe(GenerateAsync(firstRun));
                    if (load != _load) {
                        return;
                    }
                }
            }

            if (key != null && _failed.TryGetValue(key, out var failure) && _failed.Remove(key)) {
                message = failure;
            }

            ShowContent(message);
            if (content != null) {
                // Not awaited, because the page is complete without them.
                Observe(_webCovers.ShowAsync(content.Covers, load.Token));
            }
        }

        /// <summary>By Playnite ID once the server's answer is there, and by title until then.</summary>
        private string? FindCover(HubRow row) => row.IsGame && !row.IsForOthers && row.Game.Length > 0
            ? _findCover?.Invoke(row.Game, row.LocalGameId is { } id ? _localGames?.IdsOf(id) : null)
            : null;

        /// <summary>Adds what the user can do with each game in Playnite and corrects its cover, once its entries are known.</summary>
        private async Task ShowLocalGamesAsync(IEnumerable<HubRow> rows) {
            if (_localGames is not { } localGames) {
                return;
            }

            var games = rows.Where(r => r.LocalGameId != null).ToList();
            void Show() => games.ForEach(r => {
                r.ShowLocalActions(localGames.ActionsFor(r.LocalGameId!.Value));
                r.ShowLocalCover(FindCover(r));
            });
            if (games.Count == 0) {
                return;
            }

            // The answer can be there at once, so ask before showing what is known.
            var refresh = localGames.RefreshAsync();
            Show();
            if (!refresh.IsCompleted) {
                await refresh;
                Show();
            }
        }

        /// <summary>Shows what was loaded last. While a result is made there is no button to make one.</summary>
        private void ShowContent(string? message) {
            var isGenerating = IsGenerating(KeyOf(Page.Id, Query));
            if (_content != null) {
                DataContext = isGenerating ? _content.WhileGenerating() : _content;
            }

            ShowMessage(message ?? (isGenerating ? Loc.hub_generating() : null));
        }

        private void ShowPager(HubContent content) {
            var last = Math.Min(content.Offset + content.PageSize, content.Total);
            Pager.Visibility = Visible(content.Total > content.PageSize && content.PageSize > 0);
            PreviousButton.IsEnabled = content.Offset > 0;
            NextButton.IsEnabled = last < content.Total;
            PagePosition.Text = Loc.hub_page_position(HubFormat.Number(content.Offset + 1), HubFormat.Number(last), HubFormat.Number(content.Total));
        }

        private void ShowMessage(string? message) {
            MessageText.Text = message ?? string.Empty;
            MessageText.Visibility = Visible(message != null);
        }

        private static Visibility Visible(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

        private void Refresh_Click(object sender, RoutedEventArgs e) => Observe(ShowPageAsync());

        private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e) {
            // Also raised when a loaded page selects its current values, which changes nothing.
            // SelectedValue can still be the previous one here on .NET Framework, unlike SelectedItem.
            if (sender is Selector { DataContext: HubFilter filter, SelectedItem: HubOption option }
                && Query.Set(filter.Key, option.Value, filter.Selected)) {
                Observe(ShowPageAsync());
            }
        }

        private void Search_Click(object sender, RoutedEventArgs e) => Search();

        private void SearchBox_KeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Enter) {
                Search();
            }
        }

        /// <summary>Searches once the user stops typing.</summary>
        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) {
            _searchDelay.Stop();
            if (SearchBox.Text.Trim() != Query.Search) {
                _searchDelay.Start();
            }
        }

        private void Search() {
            _searchDelay.Stop();
            Query.Search = SearchBox.Text.Trim();
            Query.Offset = 0;
            Observe(ShowPageAsync());
        }

        private void Previous_Click(object sender, RoutedEventArgs e) => MoveBy(-1);

        private void Next_Click(object sender, RoutedEventArgs e) => MoveBy(1);

        private void MoveBy(int pages) {
            if (DataContext is HubContent content) {
                Query.Offset = Math.Max(0, content.Offset + (pages * content.PageSize));
                Scroller.ScrollToTop();
                Observe(ShowPageAsync());
            }
        }

        private void Action_Click(object sender, RoutedEventArgs e) {
            if (sender is FrameworkElement { DataContext: HubAction action }) {
                Request(action);
            }
        }

        /// <summary>A cover has no room for buttons, so its actions are in a menu.</summary>
        private void CoverMenu_Click(object sender, RoutedEventArgs e) {
            e.Handled = true;
            ShowCoverMenu(sender);
        }

        private void Cover_RightClick(object sender, MouseButtonEventArgs e) {
            e.Handled = true;
            ShowCoverMenu(sender);
        }

        private void ShowCoverMenu(object sender) {
            if (sender is FrameworkElement { DataContext: HubRow { HasActions: true } row } target) {
                var menu = CoverMenu(row);
                menu.PlacementTarget = target;
                menu.IsOpen = true;
            }
        }

        internal ContextMenu CoverMenu(HubRow row) {
            var menu = new ContextMenu();
            foreach (var action in row.AllActions) {
                var item = new MenuItem { Header = action.Label };
                item.Click += (_, _) => Request(action);
                menu.Items.Add(item);
            }

            return menu;
        }

        private void Cover_Click(object sender, RoutedEventArgs e) => OpenRow(sender);

        /// <summary>The whole row opens it. A click on one of its buttons does not get here.</summary>
        private void Row_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => OpenRow(sender);

        private void OpenRow(object sender) {
            if (sender is FrameworkElement { DataContext: HubRow row }) {
                if (row.Open is { } open) {
                    Request(open);
                }
                else if (row.CanExpand) {
                    Observe(ExpandAsync(row));
                }
            }
        }

        private void Expand_Click(object sender, RoutedEventArgs e) {
            if (sender is FrameworkElement { DataContext: HubRow row }) {
                Observe(ExpandAsync(row));
            }
        }

        internal async Task ExpandAsync(HubRow row) {
            var load = _load;
            try {
                var isNew = row.Children.Count == 0;
                await row.ToggleAsync(FindCover, load?.Token ?? default);
                if (isNew) {
                    Observe(_webCovers.ShowAsync(row.Children, load?.Token ?? default));
                    Observe(ShowLocalGamesAsync(row.Children));
                }
            }
            catch (OperationCanceledException) when (load?.IsCancellationRequested == true) {
            }
            catch (HubException ex) {
                ShowMessage(ex.Message);
            }
        }

        /// <summary>In a narrow window the tabs show only their icons.</summary>
        private void View_SizeChanged(object sender, SizeChangedEventArgs e) {
            var isNarrow = e.NewSize.Width < NarrowWidth;
            Brand.Visibility = Visible(!isNarrow);
            NavigationColumn.Width = new GridLength(isNarrow ? 66 : 204);
        }

        /// <summary>Runs an action, after a confirmation if it asks for one.</summary>
        internal void Request(HubAction action) {
            CancelConfirmation();
            if (action.Local is { } local) {
                local();
                return;
            }

            if (action.Confirm == null) {
                Observe(RunActionAsync(action));
                return;
            }

            _pendingAction = action;
            ConfirmText.Text = action.Confirm;
            ConfirmButton.Content = action.Label;
            ConfirmPanel.Visibility = Visibility.Visible;
        }

        private void Confirm_Click(object sender, RoutedEventArgs e) {
            if (_pendingAction is { } action) {
                CancelConfirmation();
                Observe(RunActionAsync(action));
            }
        }

        private void CancelConfirm_Click(object sender, RoutedEventArgs e) => CancelConfirmation();

        private void CancelConfirmation() {
            _pendingAction = null;
            ConfirmPanel.Visibility = Visibility.Collapsed;
        }

        private void Secret_PasswordChanged(object sender, RoutedEventArgs e) {
            if (sender is PasswordBox { DataContext: HubField field } box) {
                field.Text = box.Password;
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e) {
            Query.Close();
            Observe(ShowPageAsync());
        }

        /// <summary>One at a time, so a second click cannot repeat a change. A generation does not count, because it takes minutes.</summary>
        internal async Task RunActionAsync(HubAction action) {
            if (action.IsGeneration) {
                await GenerateAsync(action);
                return;
            }

            if (_busy != null || _load is not { } load) {
                return;
            }

            var shown = _shown;
            var busy = _busy = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            string? error;
            try {
                ShowMessage(Loc.native_dashboard_loading());
                error = await action.Run(load.Token);
            }
            catch (OperationCanceledException) when (load.IsCancellationRequested) {
                return;
            }
            catch (Exception ex) {
                error = Loc.hub_error_change_failed();
                GsLogger.Error("A native dashboard action failed", ex);
                GsSentry.CaptureException(ex, "A native dashboard action failed");
            }
            finally {
                _busy = null;
                busy.SetResult(true);
            }

            if (load != _load) {
                return;
            }

            if (error == null && action.Tab is { } tab) {
                if (_queries.TryGetValue(tab.PageId, out var root)) {
                    root.CloseDetails();
                }

                OpenTab(tab.PageId, tab.Prepare);
                return;
            }

            if (error == null && action.ChangesTabs) {
                Observe(RefreshPinsAsync());
            }

            if (error != null || action.Done != null) {
                if (error == null && action.Reloads) {
                    await ShowPageAsync();
                    if (_shown != shown || MessageText.Visibility == Visibility.Visible) {
                        return;
                    }
                }

                ShowMessage(error ?? action.Done);
                return;
            }

            var query = Query;
            var next = query.TakeNext();
            await ShowPageAsync();
            if (next != null && query == Query) {
                await RunActionAsync(next);
            }
        }

        private void ToggleWeb_Click(object sender, RoutedEventArgs e) {
            if (!_webTabs.Remove(Page.Id)) {
                _webTabs.Add(Page.Id);
            }

            Observe(ShowPageAsync());
        }

        private async Task OpenWebTabAsync(string pageId) {
            // The web view shuts itself down when Playnite shows another view.
            if (WebHost.Content is not FrameworkElement { Tag: string shown } current
                || shown != pageId
                || current is IGsDashboardContent { IsDisposed: true }) {
                CloseWebTab();
                var tab = _createWebTab(pageId);
                tab.Tag = pageId;
                WebHost.Content = tab;
            }

            if (WebHost.Content is IGsDashboardContent content) {
                await content.OnActivatedAsync();
            }
        }

        private void CloseWebTab() {
            var content = WebHost.Content;
            WebHost.Content = null;
            (content as IDisposable)?.Dispose();
        }

        private void Sync_Click(object sender, RoutedEventArgs e) => _syncLibrary();

        private void OpenSettings_Click(object sender, RoutedEventArgs e) => _openSettings();
    }
}
