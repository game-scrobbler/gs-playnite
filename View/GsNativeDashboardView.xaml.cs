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
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// The native dashboard: the hub's tabs as WPF pages in the user's Playnite theme. The
    /// alternative to the web hub in <see cref="MySidebarView"/>, chosen in settings.
    ///
    /// <see cref="GsHubPages"/> decides what a page shows. Every page can also be switched to its
    /// web version.
    /// </summary>
    internal partial class GsNativeDashboardView : UserControl, IGsDashboardContent, IDisposable {
        /// <summary>One message of the chat. The answer grows while it arrives.</summary>
        internal sealed class ChatMessage(bool isUser, string text) : INotifyPropertyChanged {
            private string _text = text;

            public event PropertyChangedEventHandler? PropertyChanged;

            public bool IsUser { get; } = isUser;

            public string Text {
                get => _text;
                set {
                    _text = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
                }
            }
        }

        private const double NarrowWidth = 900;

        private readonly IGsHubClient _hub;
        private readonly Func<string, FrameworkElement> _createWebTab;
        private readonly Action _syncLibrary;
        private readonly Action _openSettings;
        private readonly Func<string, string?>? _findCover;
        private readonly DispatcherTimer _searchDelay = new() { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly Dictionary<string, HubQuery> _queries = [];
        private readonly HashSet<string> _webTabs = [];
        private readonly ObservableCollection<ChatMessage> _chat = [];
        private CancellationTokenSource? _load;
        private CancellationTokenSource? _chatRequest;
        private string? _conversationId;
        private HubQuery? _shown;
        private HubAction? _pendingAction;
        private bool _busy;

        /// <param name="hub">Reads and changes the hub's data.</param>
        /// <param name="createWebTab">Creates the web version of the tab with this id.</param>
        /// <param name="syncLibrary">Starts a library sync.</param>
        /// <param name="openSettings">Opens the plugin settings.</param>
        /// <param name="findCover">Finds the cover file of a game by its title.</param>
        public GsNativeDashboardView(IGsHubClient hub, Func<string, FrameworkElement> createWebTab, Action syncLibrary, Action openSettings, Func<string, string?>? findCover = null) {
            InitializeComponent();
            SizeChanged += View_SizeChanged;
            AddHandler(HubRequestArgs.Event, new RoutedEventHandler((_, e) => Request(((HubRequestArgs)e).Action)));
            _hub = hub;
            _createWebTab = createWebTab;
            _syncLibrary = syncLibrary;
            _openSettings = openSettings;
            _findCover = findCover;
            _searchDelay.Tick += (_, _) => Search();
            ChatList.ItemsSource = _chat;
            ChatPrompts.ItemsSource = GsHubPages.PickChatPrompts();
            Navigation.ItemsSource = GsHubPages.Create();
            Navigation.SelectedIndex = 0;
            Navigation.SelectionChanged += (_, _) => Observe(ShowPageAsync());
        }

        public bool IsDisposed { get; private set; }

        internal HubPage Page => (HubPage)Navigation.SelectedItem;

        /// <summary>The selection of the page that is open in the current tab.</summary>
        internal HubQuery Query {
            get {
                if (!_queries.TryGetValue(Page.Id, out var query)) {
                    _queries[Page.Id] = query = new HubQuery();
                }

                return query.Current;
            }
        }

        private bool ShowsWeb => _webTabs.Contains(Page.Id);

        /// <summary>The conversation itself, rather than the saved ones or a page opened from it.</summary>
        private bool ShowsChat => Page.IsChat && !Query.IsDetail && Query.Get(GsHubPages.ChatView) != GsHubPages.ChatHistory;

        /// <summary>Reloads every time the dashboard is shown.</summary>
        public Task OnActivatedAsync() => ShowPageAsync();

        public void Dispose() {
            IsDisposed = true;
            _searchDelay.Stop();
            _load?.Cancel();
            _chatRequest?.Cancel();
            CloseWebTab();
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
            var page = Page;
            var query = Query;
            var web = ShowsWeb;
            var chat = ShowsChat;

            var hasSearch = !web && !chat && (query.IsDetail ? query.HasSearch : page.HasSearch);
            if (_shown != query || !hasSearch) {
                SearchPanel.Visibility = Visible(hasSearch);
            }

            if (_shown != query) {
                // Never leave another page's content under this page's title.
                _shown = query;
                DataContext = null;
                Scroller.ScrollToTop();
            }

            PageTitle.Text = query.Title ?? page.Title;
            SyncStatusText.Text = GsPluginSettingsViewModel.LastSyncStatus;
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
            ShowMessage(DataContext == null ? Loc.native_dashboard_loading() : null);
            string? message = null;
            HubContent? content = null;
            try {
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

            Scroller.Opacity = 1;

            // After a failed refresh the previous content stays, below the message.
            if (content != null) {
                foreach (var row in content.Covers.Where(r => r.IsGame)) {
                    row.LocalCover = _findCover?.Invoke(row.Game);
                }

                SearchPanel.Visibility = Visible(hasSearch && !content.HidesSearch);
                DataContext = content;
                ShowPager(content);
            }

            ShowMessage(message);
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
            if (sender is Selector { DataContext: HubFilter filter, SelectedValue: string value }
                && Query.Set(filter.Key, value, filter.Selected)) {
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
            foreach (var action in row.Actions ?? []) {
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
                await row.ToggleAsync(_findCover, load?.Token ?? default);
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

        /// <summary>One at a time, so a second click cannot repeat a change or a paid generation.</summary>
        internal async Task RunActionAsync(HubAction action) {
            if (_busy || _load is not { } load) {
                return;
            }

            _busy = true;
            string? error;
            try {
                ShowMessage(action.IsGeneration ? Loc.hub_generating() : Loc.native_dashboard_loading());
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
                _busy = false;
            }

            if (load != _load) {
                return;
            }

            if (error != null || action.Done != null) {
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

        private void Send_Click(object sender, RoutedEventArgs e) => Observe(SendChatAsync());

        private void ChatBox_KeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Enter) {
                Observe(SendChatAsync());
            }
        }

        private void NewChat_Click(object sender, RoutedEventArgs e) {
            Query.Set(GsHubPages.ChatConversation, string.Empty);
            StartConversation(null);
            ShowMessage(null);
        }

        private void ChatHistory_Click(object sender, RoutedEventArgs e) {
            Query.Set(GsHubPages.ChatView, ShowsChat ? GsHubPages.ChatHistory : string.Empty);
            Observe(ShowPageAsync());
        }

        private void StartConversation(string? id) {
            _chatRequest?.Cancel();
            _chatRequest = null;
            _conversationId = id;
            _chat.Clear();
            ChatPrompts.ItemsSource = GsHubPages.PickChatPrompts();
            MorePromptsButton.Visibility = Visibility.Visible;
        }

        private void Prompt_Click(object sender, RoutedEventArgs e) =>
            Observe(SendChatAsync((string)((FrameworkElement)sender).DataContext));

        private void MorePrompts_Click(object sender, RoutedEventArgs e) {
            ChatPrompts.ItemsSource = GsHubPages.ChatPrompts().SelectMany(p => p).ToList();
            MorePromptsButton.Visibility = Visibility.Collapsed;
        }

        /// <summary>Loads a saved conversation once it was chosen from the saved ones.</summary>
        private async Task ShowConversationAsync(HubQuery query, CancellationToken cancellationToken) {
            var id = query.Get(GsHubPages.ChatConversation);
            if (id == GsHubPages.ChatDeleted) {
                query.Set(GsHubPages.ChatConversation, string.Empty);
                StartConversation(null);
                return;
            }

            if (id.Length == 0 || id == _conversationId) {
                return;
            }

            ShowMessage(Loc.native_dashboard_loading());
            var response = await _hub.SendAsync(HttpMethod.Get, GsHubPages.ConversationUrl(id), null, cancellationToken);
            if (cancellationToken.IsCancellationRequested) {
                return;
            }

            query.Set(GsHubPages.ChatConversation, string.Empty);
            if (!response.IsSuccess) {
                ShowMessage(GsHubPages.DescribeFailure(response));
                return;
            }

            StartConversation(id);
            foreach (var message in GsHubPages.Data(response.Body).Items("messages")) {
                var isUser = message.Str("role") == "user";
                var text = message.Str("content") ?? string.Empty;
                _chat.Add(new ChatMessage(isUser, isUser ? text : HubFormat.PlainText(text)));
            }

            ShowMessage(null);
            ChatScroller.ScrollToEnd();
        }

        /// <param name="prompt">A suggested question to send instead of what the user has typed.</param>
        internal async Task SendChatAsync(string? prompt = null) {
            var text = (prompt ?? ChatBox.Text).Trim();
            if (text.Length == 0 || _chatRequest != null) {
                return;
            }

            var request = _chatRequest = new CancellationTokenSource();
            var answer = new ChatMessage(false, "…");
            _chat.Add(new ChatMessage(true, text));
            _chat.Add(answer);
            if (prompt == null) {
                ChatBox.Clear();
            }

            ShowMessage(null);

            var received = string.Empty;
            string? error = null;
            try {
                object body = _conversationId == null
                    ? new { message = text, locale = GsHubPages.Locale() }
                    : new { message = text, conversationId = _conversationId, locale = GsHubPages.Locale() };
                await foreach (var item in _hub.StreamAsync("hub/ai-chat/stream", body, request.Token)) {
                    switch (item.Str("type")) {
                        case "start":
                            _conversationId = item.Str("conversationId") ?? _conversationId;
                            break;
                        case "token":
                            received += item.Str("token");
                            answer.Text = HubFormat.PlainText(received);
                            ChatScroller.ScrollToEnd();
                            break;
                        case "error":
                            error = Loc.hub_chat_failed();
                            break;
                    }
                }
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) {
                return;
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Forbidden) {
                // Most likely the AI terms, which the user can read and accept on that page.
                _chat.Remove(answer);
                _chat.RemoveAt(_chat.Count - 1);
                ChatBox.Text = text;
                if (ShowsChat) {
                    var send = new HubAction(Loc.hub_chat_send(), _ => {
                        Observe(SendChatAsync());
                        return Task.FromResult<string?>(null);
                    });
                    Query.Open(Loc.hub_consent_title(), (hub, consent, ct) => GsHubPages.LoadConsentAsync(hub, consent, send, ct));
                    await ShowPageAsync();
                }

                return;
            }
            catch (HttpRequestException ex) {
                error = ex.StatusCode == HttpStatusCode.TooManyRequests ? Loc.hub_error_rate_limited() : Loc.hub_chat_failed();
            }
            catch (Exception ex) {
                error = Loc.hub_chat_failed();
                GsLogger.Warn($"Native dashboard chat failed: {ex.Message}");
            }
            finally {
                if (_chatRequest == request) {
                    _chatRequest = null;
                }
            }

            if (error == null && received.Length == 0) {
                error = Loc.hub_chat_failed();
            }

            if (error != null) {
                if (received.Length == 0) {
                    _chat.Remove(answer);
                }

                if (ShowsChat) {
                    ShowMessage(error);
                }
            }
        }

        private void Sync_Click(object sender, RoutedEventArgs e) => _syncLibrary();

        private void OpenSettings_Click(object sender, RoutedEventArgs e) => _openSettings();
    }
}
