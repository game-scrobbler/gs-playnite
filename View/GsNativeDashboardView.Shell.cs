#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;

namespace GsPlugin.View {
    /// <summary>What surrounds the pages: pinned tabs, dots, banners, notifications and the quick search.</summary>
    internal partial class GsNativeDashboardView {
        private static readonly TimeSpan _statusInterval = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan _syncingInterval = TimeSpan.FromSeconds(10);

        private readonly ObservableCollection<HubPage> _pages = new(GsHubPages.Create());
        private readonly ObservableCollection<HubFind> _found = [];
        private readonly DispatcherTimer _statusTimer = new() { Interval = _statusInterval };
        private readonly DispatcherTimer _findDelay = new() { Interval = TimeSpan.FromMilliseconds(250) };
        private static readonly TimeSpan _adultImagesWait = TimeSpan.FromSeconds(1);
        private Task _adultImages = Task.CompletedTask;

        /// <summary>How often the choice changed, and up to which change the page on screen follows it.</summary>
        private int _adultImageChanges;
        private int _shownAdultImageChanges;

        /// <summary>The same for the page that is being loaded. Null while there is none.</summary>
        private int? _loadingAdultImageChanges;
        private CancellationTokenSource? _status;
        private CancellationTokenSource? _find;
        private Task<IReadOnlyList<HubFind>>? _lists;
        private JsonElement _activity;
        private bool _isSyncing;
        private bool _hidesLinkBanner;

        /// <summary>How often the user's lists were added to from here, and up to which one that counts as seen.</summary>
        private int _listChanges;
        private int _seenListChanges;

        private const string ListsTab = "lists";

        /// <summary>
        /// Notices when the user adds to a list, because their own change is no news to them.
        /// While there is other news on that tab, the dot stays until they open it.
        /// </summary>
        private sealed class ListWatch(GsNativeDashboardView view, IGsHubClient hub) : IGsHubClient {
            public event EventHandler? AccountChanged {
                add => hub.AccountChanged += value;
                remove => hub.AccountChanged -= value;
            }

            public HubProfile? Profile => hub.Profile;

            public async Task<HubResponse> SendAsync(HttpMethod method, string path, object? body = null, CancellationToken cancellationToken = default) {
                var isPreview = method == HttpMethod.Post && GsHubPages.IsImportPreview(path);
                var isChange = method == HttpMethod.Post && !isPreview && GsHubPages.IsAboutLists(path);

                // Until the last own change is recorded as seen, the news can be that change.
                var hadNews = isChange && view._listChanges == view._seenListChanges && HubNews.Has(view._activity, ListsTab);
                if (isPreview) {
                    view._lastPreviewId = null;
                }

                var response = await hub.SendAsync(method, path, body, cancellationToken);
                if (isPreview) {
                    view._lastPreviewId = GsHubPages.Data(response.Body).Str("previewId");
                }

                if (isChange && !hadNews && response.IsSuccess) {
                    view._listChanges++;
                }

                return response;
            }

            public IAsyncEnumerable<JsonElement> StreamAsync(string path, object body, CancellationToken cancellationToken = default) => hub.StreamAsync(path, body, cancellationToken);

            public Task<byte[]?> DownloadAsync(string path, CancellationToken cancellationToken = default) => hub.DownloadAsync(path, cancellationToken);
        }

        /// <summary>Words the time like the rest of the dashboard, unlike the settings page.</summary>
        private static string LastSync() {
            var data = GsDataManager.Data;
            if (data.LastSyncAt is not { } syncedAt || data.LastSyncGameCount is not { } count) {
                return Loc.never_synced();
            }

            var ago = HubFormat.Ago(new DateTimeOffset(DateTime.SpecifyKind(syncedAt, DateTimeKind.Utc)));
            return count == 1 ? Loc.last_synced_one(ago) : Loc.last_synced_format(HubFormat.Number(count), ago);
        }

        private void StartShell() {
            Navigation.ItemsSource = _pages;
            FindList.ItemsSource = _found;
            _statusTimer.Tick += (_, _) => {
                if (IsVisible) {
                    Observe(RefreshStatusAsync());
                    Observe(ShowAdultImagesChoiceAsync());
                }
                else {
                    // Started again when the dashboard is shown.
                    _statusTimer.Stop();
                }
            };
            _findDelay.Tick += (_, _) => Observe(FindGamesAsync());
            PreviewKeyDown += Shell_PreviewKeyDown;
            GsAccountLinkingService.LinkingStatusChanged += Account_Changed;
            _hub.AccountChanged += Account_Changed;
            GsDataManager.DiagnosticsStateChanged += Data_Changed;
        }

        private void StopShell() {
            GsAccountLinkingService.LinkingStatusChanged -= Account_Changed;
            _hub.AccountChanged -= Account_Changed;
            GsDataManager.DiagnosticsStateChanged -= Data_Changed;
            _statusTimer.Stop();
            _findDelay.Stop();
            _status?.Cancel();
            _find?.Cancel();
        }

        /// <summary>Everything on screen belongs to the previous account.</summary>
        private void Account_Changed(object? sender, EventArgs e) => _ = Dispatcher.InvokeAsync(() => {
            if (IsDisposed) {
                return;
            }

            _queries.Clear();
            GsAdultImages.Forget();
            StopGenerations();
            ToggleFind(false);
            _lists = null;
            _found.Clear();
            _shown = null;
            _activity = default;
            _seenListChanges = _listChanges;
            _chatData = new GsHubPages.ChatData();
            _chatDataVersion++;
            StartConversation(null);
            RemoveChatFile();
            Observe(OnActivatedAsync());
        });

        /// <summary>Opens a tab, after changing what it shows.</summary>
        private void OpenTab(string pageId, Action<HubQuery>? prepare = null) {
            _webTabs.Remove(pageId);
            prepare?.Invoke(QueryOf(pageId));
            if (Page.Id == pageId) {
                Observe(ShowPageAsync());
            }
            else {
                Navigate(pageId);
            }
        }

        internal async Task RefreshPinsAsync() {
            var response = await _hub.SendAsync(HttpMethod.Get, GsHubPages.PlanningUrl(GsHubPages.NavigationSection), null, CancellationToken.None);
            if (!response.IsSuccess || IsDisposed) {
                return;
            }

            var pinned = GsHubPages.PinnedTabs(response.Body.At("value"));
            var order = GsHubPages.Create().Select(p => p.Id).ToList();
            var target = pinned.Where(order.Contains).Distinct().Concat(order.Except(pinned)).ToList();
            for (var i = 0; i < target.Count; i++) {
                var page = _pages.First(p => p.Id == target[i]);
                page.IsPinned = pinned.Contains(page.Id);

                // Moving keeps the selection, unlike a new list.
                if (_pages.IndexOf(page) is var from && from != i) {
                    _pages.Move(from, i);
                }
            }
        }

        /// <summary>Unseen results, unread notifications and running syncs. Leaves everything as it is when that fails.</summary>
        internal async Task RefreshStatusAsync() {
            _status?.Cancel();
            using var status = new CancellationTokenSource();
            _status = status;
            bool isLatest;
            var listChanges = _listChanges;
            var activityTask = _hub.SendAsync(HttpMethod.Get, GsHubPages.TabActivityUrl, null, status.Token);
            var syncTask = _hub.SendAsync(HttpMethod.Get, GsHubPages.SyncStatusUrl, null, status.Token);
            var unreadTask = _hub.SendAsync(HttpMethod.Get, GsHubPages.UnreadUrl, null, status.Token);
            try {
                await Task.WhenAll(activityTask, syncTask, unreadTask);
            }
            catch (OperationCanceledException) {
                return;
            }
            finally {
                // Nothing may cancel it once it is disposed.
                isLatest = status == _status;
                if (isLatest) {
                    _status = null;
                }
            }

            if (!isLatest || IsDisposed) {
                return;
            }

            if (activityTask.Result.IsSuccess) {
                _activity = activityTask.Result.Body;
                foreach (var page in _pages) {
                    page.HasNews = page != Page && HubNews.Has(_activity, page.Id);
                }

                // A change that ends while this is running is left for the next time.
                if (listChanges != _seenListChanges && HubNews.Has(_activity, ListsTab)) {
                    Observe(RecordListChangesAsync(listChanges));
                }
                else {
                    _seenListChanges = listChanges;
                }
            }

            if (unreadTask.Result.IsSuccess) {
                var count = unreadTask.Result.Body.Num("count") ?? 0;
                UnreadBadge.Visibility = Visible(count > 0);
                UnreadCount.Text = count > 99 ? "99+" : HubFormat.Number(count);
            }

            if (syncTask.Result.IsSuccess) {
                await ShowSyncAsync(syncTask.Result.Body);
            }
        }

        private async Task ShowSyncAsync(JsonElement body) {
            var wasSyncing = _isSyncing;
            _isSyncing = body.Flag("syncing");
            _statusTimer.Interval = _isSyncing ? _syncingInterval : _statusInterval;
            SyncBanner.Visibility = Visible(_isSyncing);
            if (_isSyncing) {
                var names = body.Items("providers").Select(p => p.Str("providerId")).Where(p => p is not (null or "hub")).Select(HubFormat.Platform).Distinct().ToList();
                SyncBannerText.Text = names.Count == 0 ? Loc.hub_sync_running() : Loc.hub_sync_running_names(string.Join(", ", names));
            }

            if (wasSyncing && !_isSyncing && CanReload) {
                await ShowPageAsync();
            }
        }

        /// <summary>Not while the user is in the middle of something.</summary>
        private bool CanReload => !Query.IsDetail && IsIdle;

        /// <summary>Whether nothing the user has started is lost when the page is loaded again.</summary>
        private bool IsIdle => !ShowsWeb && !ShowsChat && _busy == null && _pendingAction == null && Query.Picked.Count == 0
            && _content?.Blocks.OfType<HubForm>().Any(f => f.Fields.Any(i => i.IsChanged)) != true;

        /// <summary>
        /// Reads whether to show adult images. The first page waits a moment for it, so that it
        /// is not loaded twice. Later the page on screen is only replaced after a change.
        /// </summary>
        private async Task RefreshAdultImagesAsync() {
            var isKnown = GsAdultImages.IsKnown;
            var refresh = GsAdultImages.RefreshAsync(_hub, CancellationToken.None);
            var wait = Task.WhenAny(refresh, Task.Delay(isKnown ? TimeSpan.Zero : _adultImagesWait, CancellationToken.None));
            _adultImages = isKnown ? Task.CompletedTask : wait;
            var hasChanged = await refresh;
            var isInTime = !isKnown && await wait == refresh;
            if (hasChanged && !isInTime) {
                _adultImageChanges++;
                await ShowAdultImagesChoiceAsync();
            }
        }

        /// <summary>
        /// Loads the page again when it still follows the previous choice. Later, if the user is busy with it.
        /// A load that already follows the new one is left to finish, however long it takes.
        /// </summary>
        internal Task ShowAdultImagesChoiceAsync() =>
            _adultImageChanges != _shownAdultImageChanges && _adultImageChanges != _loadingAdultImageChanges && !IsDisposed && IsIdle
                ? ShowPageAsync()
                : Task.CompletedTask;

        /// <summary>Records that the user has seen this tab, which clears its dot on every device.</summary>
        private Task RecordVisitAsync() => RecordVisitAsync(Page);

        /// <summary>Tries again with the next refresh when it fails.</summary>
        private async Task RecordListChangesAsync(int changes) {
            if (await RecordVisitAsync(_pages.First(p => p.Id == ListsTab))) {
                _seenListChanges = Math.Max(_seenListChanges, changes);
            }
        }

        /// <returns>Whether nothing is left to record.</returns>
        private async Task<bool> RecordVisitAsync(HubPage page) {
            page.HasNews = false;
            if (HubNews.Visit(_activity, page.Id) is not { } visit) {
                return true;
            }

            var response = await _hub.SendAsync(HttpMethod.Put, GsHubPages.TabActivityUrl, visit, CancellationToken.None);
            if (response.IsSuccess && response.Body.At("seen").ValueKind == JsonValueKind.Object && _activity.At("current").ValueKind == JsonValueKind.Object) {
                // The answer leaves out what is current, and that has not changed.
                _activity = JsonSerializer.SerializeToElement(new { seen = response.Body.At("seen"), current = _activity.At("current") });
            }

            return response.IsSuccess;
        }

        /// <summary>
        /// The full message is only on Home. Everywhere else, also after "Not now", a button below
        /// the tabs is enough. The web version has neither, because the site has its own message.
        /// </summary>
        private void ShowLinkBanner() {
            var asks = !GsDataManager.IsAccountLinked && !ShowsWeb;
            var isFull = asks && !_hidesLinkBanner && !Query.IsDetail && Page.Id == "home";
            LinkBanner.Visibility = Visible(isFull);
            LinkButton.Visibility = Visible(asks && !isFull);
        }

        private void Link_Click(object sender, RoutedEventArgs e) => Request(GsHubShell.Link());

        private void HideLinkBanner_Click(object sender, RoutedEventArgs e) {
            _hidesLinkBanner = true;
            ShowLinkBanner();
        }

        private void Notifications_Click(object sender, RoutedEventArgs e) {
            _webTabs.Remove(Page.Id);
            Query.Open(Loc.hub_notifications(), GsHubPages.LoadNotificationsAsync);
            Observe(ShowPageAsync());
        }

        private void Shell_PreviewKeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control) {
                e.Handled = true;
                ToggleFind(FindPanel.Visibility != Visibility.Visible);
            }
        }

        private void OpenFind_Click(object sender, RoutedEventArgs e) => ToggleFind(true);

        private void FindBackdrop_Click(object sender, MouseButtonEventArgs e) => ToggleFind(false);

        internal void ToggleFind(bool isOpen) {
            _findDelay.Stop();
            _find?.Cancel();
            FindPanel.Visibility = Visible(isOpen);
            if (!isOpen) {
                return;
            }

            FindBox.Text = string.Empty;
            _lists = GsHubPages.ReadListsAsync(_hub, CancellationToken.None);
            ShowFound([]);
            _ = Dispatcher.InvokeAsync(FindBox.Focus, DispatcherPriority.Input, CancellationToken.None);
        }

        private void FindBox_TextChanged(object sender, TextChangedEventArgs e) {
            _findDelay.Stop();

            // Its games are for the text before.
            _find?.Cancel();
            if (FindPanel.Visibility == Visibility.Visible) {
                ShowFound([]);
                _findDelay.Start();
            }
        }

        /// <summary>Pages and lists are known at once, games follow from the server.</summary>
        private void ShowFound(IReadOnlyList<HubFind> games) {
            var text = FindBox.Text.Trim();
            var lists = _lists is { Status: TaskStatus.RanToCompletion } read ? read.Result : [];
            _found.Clear();
            foreach (var item in GsHubPages.FindPages(_pages, text).Concat(lists.Where(l => l.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase))).Concat(games)) {
                _found.Add(item);
            }

            FindList.SelectedIndex = _found.Count > 0 ? 0 : -1;
        }

        internal async Task FindGamesAsync() {
            _findDelay.Stop();
            _find?.Cancel();
            using var find = new CancellationTokenSource();
            _find = find;
            bool isLatest;
            var games = GsHubPages.FindGamesAsync(_hub, FindBox.Text.Trim(), find.Token);
            try {
                await Task.WhenAll(games, _lists ?? Task.CompletedTask);
            }
            catch (OperationCanceledException) {
                return;
            }
            finally {
                isLatest = find == _find;
                if (isLatest) {
                    _find = null;
                }
            }

            if (isLatest && !find.IsCancellationRequested) {
                ShowFound(games.Result);
            }
        }

        private void FindBox_KeyDown(object sender, KeyEventArgs e) {
            switch (e.Key) {
                case Key.Escape:
                    ToggleFind(false);
                    break;
                case Key.Enter:
                    OpenFound(FindList.SelectedItem as HubFind);
                    break;
                case Key.Down or Key.Up when _found.Count > 0:
                    var step = e.Key == Key.Down ? 1 : _found.Count - 1;
                    FindList.SelectedIndex = (FindList.SelectedIndex + step) % _found.Count;
                    FindList.ScrollIntoView(FindList.SelectedItem);
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }

        private void Found_Click(object sender, MouseButtonEventArgs e) => OpenFound((sender as FrameworkElement)?.DataContext as HubFind);

        internal void OpenFound(HubFind? found) {
            if (found == null) {
                return;
            }

            ToggleFind(false);
            if (found.PageId is { } page) {
                OpenTab(page, found.Prepare);
            }
            else if (found.Browse is { } browse) {
                Request(browse);
            }
        }
    }
}
