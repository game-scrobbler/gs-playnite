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
using System.Windows.Input;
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
    /// web version, which covers the tabs and features that exist only there.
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

        private readonly IGsHubClient _hub;
        private readonly Func<string, FrameworkElement> _createWebTab;
        private readonly Action _syncLibrary;
        private readonly Action _openSettings;
        private readonly Dictionary<string, HubQuery> _queries = [];
        private readonly HashSet<string> _webTabs = [];
        private readonly ObservableCollection<ChatMessage> _chat = [];
        private CancellationTokenSource? _load;
        private CancellationTokenSource? _chatRequest;
        private string? _conversationId;
        private string? _shownPageId;
        private bool _busy;

        /// <param name="hub">Reads and changes the hub's data.</param>
        /// <param name="createWebTab">Creates the web version of the tab with this id.</param>
        /// <param name="syncLibrary">Starts a library sync.</param>
        /// <param name="openSettings">Opens the plugin settings.</param>
        public GsNativeDashboardView(IGsHubClient hub, Func<string, FrameworkElement> createWebTab, Action syncLibrary, Action openSettings) {
            InitializeComponent();
            _hub = hub;
            _createWebTab = createWebTab;
            _syncLibrary = syncLibrary;
            _openSettings = openSettings;
            ChatList.ItemsSource = _chat;
            Navigation.ItemsSource = GsHubPages.Create();
            Navigation.SelectedIndex = 0;
            Navigation.SelectionChanged += (_, _) => Observe(ShowPageAsync());
        }

        public bool IsDisposed { get; private set; }

        internal HubPage Page => (HubPage)Navigation.SelectedItem;

        private HubQuery Query {
            get {
                if (!_queries.TryGetValue(Page.Id, out var query)) {
                    _queries[Page.Id] = query = new HubQuery();
                }

                return query;
            }
        }

        private bool ShowsWeb => _webTabs.Contains(Page.Id) || (Page.Load == null && !Page.IsChat);

        /// <summary>Reloads every time the dashboard is shown.</summary>
        public Task OnActivatedAsync() => ShowPageAsync();

        public void Dispose() {
            IsDisposed = true;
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

            if (_shownPageId != page.Id) {
                // Never leave another page's content under this page's title.
                _shownPageId = page.Id;
                DataContext = null;
                Scroller.ScrollToTop();
            }

            PageTitle.Text = page.Title;
            SyncStatusText.Text = GsPluginSettingsViewModel.LastSyncStatus;
            SearchPanel.Visibility = Visible(page.HasSearch && !web);
            SearchBox.Text = query.Search;
            NativeActions.Visibility = Visible(!web);
            RefreshButton.Visibility = Visible(!page.IsChat);
            NewChatButton.Visibility = Visible(page.IsChat);
            ToggleWebButton.Visibility = Visible(page.Load != null || page.IsChat);
            ToggleWebButton.Content = web ? Loc.hub_native_version() : Loc.hub_web_version();
            Scroller.Visibility = Visible(!web && !page.IsChat);
            ChatPanel.Visibility = Visible(!web && page.IsChat);
            WebHost.Visibility = Visible(web);
            ShowMessage(null);

            if (web) {
                await OpenWebTabAsync(page.Id);
                return;
            }

            CloseWebTab();
            if (page.Load == null) {
                return;
            }

            ShowMessage(Loc.native_dashboard_loading());
            string? message = null;
            HubContent? content = null;
            try {
                content = await page.Load(_hub, query, load.Token);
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

            // After a failed refresh the previous content stays, below the message.
            if (content != null) {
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
            if (sender is ComboBox { DataContext: HubFilter filter, SelectedValue: string value }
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

        private void Search() {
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
                Observe(RunActionAsync(action));
            }
        }

        /// <summary>One at a time, so a second click cannot repeat a change or a paid generation.</summary>
        internal async Task RunActionAsync(HubAction action) {
            if (_busy || _load is not { } load) {
                return;
            }

            _busy = true;
            string? error;
            try {
                ShowMessage(action.Label == Loc.hub_generate() ? Loc.hub_generating() : Loc.native_dashboard_loading());
                error = await action.Run(load.Token);
            }
            catch (OperationCanceledException) when (load.IsCancellationRequested) {
                return;
            }
            finally {
                _busy = false;
            }

            if (load != _load) {
                return;
            }

            if (error != null) {
                ShowMessage(error);
                return;
            }

            await ShowPageAsync();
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
            _chatRequest?.Cancel();
            _chatRequest = null;
            _conversationId = null;
            _chat.Clear();
            ShowMessage(null);
        }

        internal async Task SendChatAsync() {
            var text = ChatBox.Text.Trim();
            if (text.Length == 0 || _chatRequest != null) {
                return;
            }

            var request = _chatRequest = new CancellationTokenSource();
            var answer = new ChatMessage(false, "…");
            _chat.Add(new ChatMessage(true, text));
            _chat.Add(answer);
            ChatBox.Clear();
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

                if (Page.IsChat) {
                    ShowMessage(error);
                }
            }
        }

        private void Sync_Click(object sender, RoutedEventArgs e) => _syncLibrary();

        private void OpenSettings_Click(object sender, RoutedEventArgs e) => _openSettings();
    }
}
