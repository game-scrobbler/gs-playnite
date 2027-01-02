#nullable enable annotations
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
using Playnite.SDK.Models;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>
    /// Covers the choice between the web and the native dashboard, and the native one's pages.
    /// The texts are their own names here, so that a test does not depend on their wording.
    /// </summary>
    [Collection("StaticManagerTests")]
    public partial class GsDashboardTests : IDisposable {
        private readonly PlayniteLanguage _names = PlayniteLanguage.UseNames();

        public void Dispose() {
            _names.Dispose();
            GsAdultImages.Forget();
        }

        private sealed class FakeContent : FrameworkElement, IGsDashboardContent, IDisposable {
            public GsDashboardKind Kind { get; init; }
            public int Activations { get; private set; }
            public bool IsDisposed { get; private set; }

            public Task OnActivatedAsync() {
                Activations++;
                return Task.CompletedTask;
            }

            public void Dispose() => IsDisposed = true;
        }

        /// <summary>WPF elements need a single-threaded apartment, which xUnit does not provide.</summary>
        private static void RunOnSta(Func<Task> body) {
            Exception? failure = null;
            var thread = new Thread(() => {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.InvokeAsync(async () => {
                    try {
                        await body();
                    }
                    catch (Exception ex) {
                        failure = ex;
                    }
                    finally {
                        frame.Continue = false;
                    }
                });
                Dispatcher.PushFrame(frame);
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        private static void SetNative(bool native) {
            GsDataManager.MutateAndSave(d => d.UseNativeDashboard = native);
            GsDashboardSurface.NotifyPreferenceChanged();
        }

        private static Task DrainAsync() =>
            Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

        private static GsDashboardHost CreateView(List<FakeContent> created, bool keepsContent = true) => new(kind => {
            var content = new FakeContent { Kind = kind };
            created.Add(content);
            return content;
        }, keepsContent);

        [Fact]
        public void NativeDashboardIsTheDefault_AndPauseOverridesTheChoice() {
            using var temp = TempPluginDir.CreateWithDataManager();
            Assert.Equal(GsDashboardKind.Native, GsDashboardSurface.CurrentKind);

            SetNative(false);
            Assert.Equal(GsDashboardKind.Web, GsDashboardSurface.CurrentKind);

            GsDataManager.PerformOptOut();
            Assert.Equal(GsDashboardKind.OptedOut, GsDashboardSurface.CurrentKind);
        }

        [Fact]
        public void ADashboardThatIsNotKept_IsRebuiltWhenItIsShownAgain() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            using var view = CreateView(created, keepsContent: false);
            await view.ShowAsync();

            view.Hide();
            Assert.True(Assert.Single(created).IsDisposed);

            await view.ShowAsync();
            Assert.Same(created[1], view.Content);
            Assert.Equal(1, created[1].Activations);
        });

        [Fact]
        public void AFullscreenTheme_GetsTheBrushesItLacks() {
            var theme = new Dictionary<string, Brush> {
                ["TextBrush"] = Brushes.White,
                ["TextBrushDark"] = Brushes.Gray,
                ["ControlBackgroundDarkBrush"] = Brushes.Navy,
                ["NormalBrush"] = Brushes.Red
            };
            var resources = new ResourceDictionary();

            GsDashboardHost.AddMissingBrushes(resources, key => theme.TryGetValue(key, out var brush) ? brush : null);

            Assert.Same(Brushes.Navy, resources["TextBrushDark"]);
            Assert.Same(Brushes.Navy, resources["GridItemBackgroundBrush"]);
            Assert.Equal(178, ((SolidColorBrush)resources["TextBrushDarker"]).Color.A);
            Assert.False(resources.Contains("NormalBrush"));
        }

        [Fact]
        public void ADesktopTheme_KeepsItsOwnBrushes() {
            var resources = new ResourceDictionary();

            GsDashboardHost.AddMissingBrushes(resources, _ => Brushes.Gray);

            Assert.Empty(resources);
        }

        [Fact]
        public void Settings_RadioButtonsMirrorOneStoredChoice() {
            var settings = new GsPluginSettings();
            Assert.True(settings.UseNativeDashboard);

            var changed = new List<string?>();
            settings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            settings.UseWebDashboard = true;

            Assert.False(settings.UseNativeDashboard);
            Assert.Contains(nameof(GsPluginSettings.UseWebDashboard), changed);
            Assert.Contains(nameof(GsPluginSettings.UseNativeDashboard), changed);
        }

        [Fact]
        public void ChangingTheSetting_SwapsAnOpenDashboard() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            using var view = CreateView(created);
            await view.ShowAsync();

            SetNative(false);
            await DrainAsync();

            Assert.Equal([GsDashboardKind.Native, GsDashboardKind.Web], created.Select(c => c.Kind));
            Assert.True(created[0].IsDisposed);
            Assert.Same(created[1], view.Content);
            Assert.Equal(1, created[1].Activations);
        });

        [Fact]
        public void ChangingTheSetting_WhileAnotherViewIsShown_WaitsForActivation() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            using var view = CreateView(created);
            await view.ShowAsync();
            view.Hide();

            SetNative(false);
            await DrainAsync();
            Assert.Single(created);

            await view.ShowAsync();
            Assert.Equal(GsDashboardKind.Web, created.Last().Kind);
        });

        [Fact]
        public void ReturningToADisposedDashboard_RebuildsIt() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            using var view = CreateView(created);
            await view.ShowAsync();
            view.Hide();

            // What MySidebarView does to itself on Unloaded.
            created[0].Dispose();
            await view.ShowAsync();

            Assert.Equal(2, created.Count);
            Assert.Same(created[1], view.Content);
            Assert.Equal(1, created[1].Activations);

            // A usable one is kept.
            await view.ShowAsync();
            Assert.Equal(2, created.Count);
        });

        [Fact]
        public void OptingOut_ReplacesAnOpenNativeDashboard() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            SetNative(true);
            var created = new List<FakeContent>();
            using var view = CreateView(created);
            await view.ShowAsync();

            await Task.Run(GsDataManager.PerformOptOut);
            await DrainAsync();

            Assert.Equal(GsDashboardKind.OptedOut, created.Last().Kind);
        });

        [Fact]
        public void DisposedView_IgnoresLaterChanges() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            var view = CreateView(created);
            await view.ShowAsync();
            view.Dispose();

            SetNative(false);
            await DrainAsync();

            Assert.True(Assert.Single(created).IsDisposed);
        });

        /// <summary>Answers by path, without the query. Anything else is a 404.</summary>
        private sealed class FakeHub : IGsHubClient {
            public Dictionary<string, string> Answers { get; } = [];
            public List<(string request, string body)> Requests { get; } = [];
            public Func<string, Task<HubResponse>?>? Override { get; set; }
            public List<string> Events { get; } = [];
            public HubProfile? Profile { get; set; }

            public event EventHandler? AccountChanged;

            public void ChangeAccount() => AccountChanged?.Invoke(this, EventArgs.Empty);

            public Task<HubResponse> SendAsync(HttpMethod method, string path, object? body = null, CancellationToken cancellationToken = default) {
                Requests.Add(($"{method} {path}", body == null ? string.Empty : JsonSerializer.Serialize(body)));
                return Override?.Invoke(path) ?? Task.FromResult(Answers.TryGetValue(path.Split('?')[0], out var json)
                    ? new HubResponse(200, JsonDocument.Parse(json).RootElement)
                    : new HubResponse(404, default));
            }

            public HttpStatusCode? StreamFailure { get; set; }

            public Task<byte[]?> DownloadAsync(string path, CancellationToken cancellationToken = default) {
                Requests.Add(($"DOWNLOAD {path}", string.Empty));
                return Task.FromResult<byte[]?>(null);
            }

            public async IAsyncEnumerable<JsonElement> StreamAsync(string path, object body, [EnumeratorCancellation] CancellationToken cancellationToken = default) {
                if (StreamFailure is { } status) {
                    throw new HubRefusedException(status);
                }

                Requests.Add(($"STREAM {path}", JsonSerializer.Serialize(body)));
                foreach (var item in Events) {
                    await Task.Yield();
                    yield return JsonDocument.Parse(item).RootElement;
                }
            }
        }

        private const string StatsJson = """
            {"summary":{"totalGames":3,"totalPlaytime":7200,"totalSessions":41,"totalPlayCount":2,"currentStreak":5,"averageSessionDuration":12.5,
              "completionRate":40,"longestSessionDurationSec":null,"mostPlayedDayOfWeek":0,"oldestGameTitle":null},
             "playtime":[{"gameTitle":"Portal","playtime":3600,"gameId":7},{"gameTitle":"Hades","playtime":7200,"gameId":8}],
             "platforms":[{"name":"steam","playtime":100},{"name":"gog","playtime":400},{"name":"epic","playtime":0}],
             "playtimeByDate":[{"date":"2020-01-01","playtime":60},{"date":"nonsense","playtime":1}],
             "playerType":"dedicated","highlights":{"last7DaysPlaytime":0,"topGenre":{"name":"RPG"},"dailyInsight":{"code":"streak","days":5}},
             "completionStats":{"completionTiers":{"beaten":2},"topAlmostDone":[{"gameTitle":"Hades","gameId":8,"completionPct":91,"mainStoryHours":20}]},
             "imageAssets":{"8":{"vertical_poster":{"imageUrl":"https://127.0.0.1:1/8.jpg","source":"x"}}}}
            """;

        private const string NoConsent = """
            {"hasConsent":false,"disclosure":{"version":"v7","title":"AI","shareTitle":"Shared:","shareItems":["Library","Name"],"privacyNote":"Private.","oneTimeNote":"Once.","agreeLabel":"Agree"}}
            """;

        private static FakeHub Hub() => new() {
            Answers = {
                ["home/stats"] = StatsJson,
                ["library/sources"] = """{"sources":[{"source":"steam","gameCount":2},{"source":"gog","gameCount":1}]}""",
                ["picks"] = """{"suggestions":[{"gameId":7,"gameTitle":"Portal","reasons":["Short"],"mainStoryHours":3,"playtimeHours":0}]}""",
                ["home/sessions"] = """{"sessions":[{"id":"1","gameTitle":"Hades","platform":"steam","startedAt":"2026-03-20T10:00:00Z","duration":null,"isActive":true}],"pagination":{"total":1}}""",
                ["home/timeline"] = """
                    {"events":[{"type":"session","timestamp":"2026-03-20T10:00:00Z","platform":"steam","game":{"title":"Hades","gameId":"8"},"metadata":{"sessionDuration":3600}},
                     {"type":"achievement_unlocked","timestamp":"2026-03-20T10:00:00Z","platform":"steam","game":{"title":"Hades","gameId":"8"},"metadata":{"achievementName":"Escape","iconUrl":null}},
                     {"type":"something_new","game":{"title":"Odd"}}],"pagination":{"total":120,"offset":0,"limit":50,"hasMore":true}}
                    """,
                ["library"] = """
                    {"games":[{"id":"1","gameId":8,"imageGameId":8,"title":"Hades","totalPlaytime":7200,"igdbRating":92.6,"variants":{"count":2},"gameTypeLabel":"Main Game","genres":["RPG"],"isFavorite":true,"isHidden":false,"completionStatus":"in_progress",
                      "achievementsUnlocked":3,"achievementsTotal":10,"platformOwnership":[{"source":"playnite","subSource":"gog"},{"source":"steam","subSource":null}]},
                     {"id":"unmapped:steam:1","gameId":null,"imageGameId":null,"title":"Obscure","totalPlaytime":0,"platformOwnership":[]}],
                     "pagination":{"total":948,"offset":0,"limit":50,"hasMore":true},
                     "imageAssets":{"8":{"vertical_poster":{"imageUrl":"https://127.0.0.1:1/8.jpg","source":"x"}}}}
                    """,
                ["lists"] = """{"lists":[{"slug":"backlog","name":"Backlog","isSmart":true,"itemCount":1},{"slug":"wishlist","name":"Wishlist","isSmart":false,"itemCount":2}]}""",
                ["lists/backlog"] = """{"list":{"isSmart":true,"total":1,"items":[{"gameId":7,"title":"Portal","note":null,"playtimeSec":0}]}}""",
                ["lists/wishlist"] = """{"list":{"isSmart":false,"total":1,"items":[{"gameId":9,"title":"Celeste","note":"Sale"}]}}""",
                ["achievements"] = """
                    {"summary":{"totalUnlocked":12,"completionRate":40,"ultraRareCount":1},"view":"list",
                     "achievements":[{"id":"1","name":"Escape","gameName":"Hades","description":null,"rarity":"ultra_rare","globalPercentage":0.4,"unlockDate":"2026-03-20T10:00:00Z","iconUrl":null}],
                     "games":[{"gameName":"Hades","gameId":8,"platform":"steam","unlocked":3,"total":10,"completionPct":30}],
                     "tiers":[{"rarity":"rare","count":4}],"months":[{"month":"2026-03","count":4,"rarestName":"Escape"}],"pagination":{"total":1}}
                    """,
                ["ai/recommendations"] = """{"success":true,"data":{"profile_summary":"You like **roguelikes**.","recommendations":[{"title":"Dead Cells","reasoning":"Fast.","game_db_id":"55"},{"title":"Unknown","reasoning":""}]}}""",
                ["ai/dossier"] = "null",
                ["ai/roast"] = """{"success":true,"data":{"generatedAt":"2026-03-20T10:00:00Z","findings":[{"finding":"One more run?","related_game_ids":[8]}]}}""",
                ["recap"] = """
                    {"year":2026,"data":{"totalPlaytimeHours":10.5,"uniqueGamesPlayed":2,"topGames":[{"title":"Hades","playtimeHours":8}],
                     "monthlyPlaytime":[{"month":1,"playtimeHours":2},{"month":13,"playtimeHours":9}],"gamingPersonality":"Explorer"},"aiNarrative":null}
                    """,
                ["friends"] = """{"servers":{"items":[{"name":"Guild","joinedAt":null}]},"linkedAccounts":{"items":[{"connectionType":"steam","connectionName":"me"}]}}""",
                ["friends/games"] = """{"friends":[{"displayName":"Ana","sharedGames":4,"topGames":[{"title":"Hades","playtimeHours":null}]}],"games":[{"title":"Hades","friendNames":["Ana"],"avgPlaytimeHours":2}]}""",
                ["home/graph"] = """
                    {"graphData":{"nodes":[{"id":"gamer_1","type":"gamer","label":"Gamer","layer":0},{"id":"genre_RPG","type":"genre","label":"RPG","layer":1},{"id":"genre_Indie","type":"genre","label":"Indie","layer":1},
                      {"id":"genre_Empty","type":"genre","label":"Empty","layer":1},{"id":"game_8","type":"game","label":"Hades","genre":"RPG","timePlayed":2},{"id":"game_7","type":"game","label":"Portal","genre":"Indie","timePlayed":0},{"id":"game_9","type":"game","label":"Oxenfree","genre":"Adventure","timePlayed":0}],
                     "links":[{"source":"gamer_1","target":"genre_RPG","core":true},{"source":"game_8","target":"genre_RPG","core":false},{"source":"game_8","target":"genre_Indie","core":false},{"source":"game_7","target":"genre_Indie","core":false}]}}
                    """,
                ["ai/chat/conversations"] = """{"data":[{"conversationId":"c1","title":"Old chat","updatedAt":"2026-03-20T10:00:00Z","messageCount":2}]}""",
                ["ai/chat/conversations/c1"] = """{"data":{"messages":[{"role":"user","content":"Hi"},{"role":"assistant","content":"**Hello**"}]}}""",
                ["ai/consent"] = NoConsent,
                ["accounts"] = """{"connectedAccounts":[{"id":"a1","providerId":"steam","name":"me","label":null,"integration":{"is_primary":false,"health":"error","privacy_level":"public"}},{"id":"a2","providerId":"gog","name":"main","integration":{"is_primary":true}}]}""",
                ["accounts/available"] = """{"missingPlatforms":[{"id":"xbox","name":"Xbox","available":true},{"id":"x","name":"Later","available":false}]}""",
                ["game/8/state"] = """{"inLibrary":true,"userRating":8,"completionStatus":"in_progress","isFavorite":false,"isHidden":false}""",
                ["lists/membership"] = """{"membership":{"8":["wishlist"]}}""",
                ["deals"] = """{"deals":[{"gameId":8,"gameTitle":"Hades","storeName":"GOG","storeUrl":"https://store.example/h","currentPrice":5,"regularPrice":25,"discountPct":80,"currency":"EUR","isBestEver":true},{"gameTitle":"Odd","storeUrl":"file:///C:/x.exe"}]}""",
                ["friends/coop"] = """{"partySize":3,"games":[{"gameId":8,"title":"Hades","onlineCoop":true,"maxPlayers":4,"fitsParty":true}]}""",
                ["profile/handle"] = """{"handle":"me","canClaim":true}""",
                ["profile/sections"] = """{"enabled":true,"library":true}""",
                ["profile/now-playing"] = """{"enabled":true,"token":"t"}""",
            }
        };

        private static async Task<HubContent> LoadAsync(FakeHub hub, string page, HubQuery? query = null) =>
            await GsHubPages.Create().Single(p => p.Id == page).Load!(hub, query ?? new HubQuery(), CancellationToken.None);

        private static List<HubRow> Rows(HubContent content) =>
            content.Blocks.OfType<HubRows>().SelectMany(b => b.Rows).ToList();

        private static HubQuery Query(string key, string value) {
            var query = new HubQuery();
            query.Set(key, value);
            return query;
        }

        private static GsNativeDashboardView NativeView(FakeHub hub, Func<string, FrameworkElement>? web = null) =>
            new(hub, web ?? (_ => new FakeContent()), () => { }, () => { }) { IsOnScreen = () => true };

        /// <summary>Lays the view out, so that a broken template fails here rather than in Playnite.</summary>
        private static async Task RenderAsync(FrameworkElement view) {
            view.Measure(new Size(1000, 800));
            view.Arrange(new Rect(0, 0, 1000, 800));
            view.UpdateLayout();
            await DrainAsync();
        }

        [Fact]
        public void EveryHubTab_HasAPageThatRenders() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub(), _ => throw new InvalidOperationException("Opened the web version"));

            await view.OnActivatedAsync();
            foreach (var page in GsHubPages.Create()) {
                view.Navigate(page.Id);
                await DrainAsync();
                await RenderAsync(view);
                Assert.Equal(page.Title, view.PageTitle.Text);
                Assert.Equal(Visibility.Collapsed, view.MessageText.Visibility);
                Assert.Equal(!page.IsChat, view.DataContext is HubContent { Blocks.Count: > 0 });
            }

            Assert.Equal(
                ["home", "universe", "timeline", "wrapped", "dossier", "roast", "chat", "recommendations", "library", "lists", "achievements", "stats", "social", "settings"],
                GsHubPages.Create().Select(p => p.Id));
        });

        [Fact]
        public void Pages_SurviveEmptyAnswers() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = new FakeHub { Override = _ => Task.FromResult(new HubResponse(200, JsonDocument.Parse("{}").RootElement)) };
            foreach (var page in GsHubPages.Create()) {
                Assert.NotEmpty((await page.Load!(hub, new HubQuery(), CancellationToken.None)).Blocks);
            }
        });

        [Fact]
        public void FailedRefresh_KeepsTheContent_ButNeverAnotherPages() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            var shown = Assert.IsType<HubContent>(view.DataContext);

            hub.Override = _ => Task.FromResult(new HubResponse(0, default));
            await view.OnActivatedAsync();
            Assert.Same(shown, view.DataContext);
            Assert.Equal(nameof(Loc.native_dashboard_failed), view.MessageText.Text);

            view.Navigate("library");
            await DrainAsync();
            Assert.Null(view.DataContext);
            Assert.Equal(nameof(Loc.native_dashboard_failed), view.MessageText.Text);
        });

        [Fact]
        public void SlowPage_DoesNotReplaceTheOneOpenedAfterIt() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var slow = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path.StartsWith("home/stats") ? slow.Task : null;
            var view = NativeView(hub);
            var home = view.OnActivatedAsync();

            view.Navigate("library");
            await DrainAsync();
            var library = view.DataContext;
            slow.SetResult(new HubResponse(200, JsonDocument.Parse(StatsJson).RootElement));
            await home;

            Assert.NotNull(library);
            Assert.Same(library, view.DataContext);
        });

        [Fact]
        public void WebVersion_ReplacesAPage_AndIsRebuiltOnceDisposed() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            var view = NativeView(Hub(), _ => {
                created.Add(new FakeContent());
                return created[^1];
            });
            view.Navigate("universe");
            view.ToggleWebButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await DrainAsync();
            Assert.Equal(1, Assert.Single(created).Activations);

            // What MySidebarView does to itself when Playnite shows another view.
            created[0].Dispose();
            await view.OnActivatedAsync();
            Assert.Equal(2, created.Count);

            view.Navigate("home");
            await DrainAsync();
            Assert.True(created[1].IsDisposed);
            Assert.Equal(Visibility.Collapsed, view.WebHost.Visibility);
        });

        [Fact]
        public void WebVersion_HasTheTitleOfItsTab_NotOfThePageBelow() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub(), _ => new FakeContent());
            await view.OnActivatedAsync();
            var tab = view.PageTitle.Text;
            view.Query.Open("Notifications", GsHubPages.LoadNotificationsAsync);
            await view.ShowPageAsync();
            Assert.Equal("Notifications", view.PageTitle.Text);

            view.ToggleWebButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await DrainAsync();
            Assert.Equal(tab, view.PageTitle.Text);

            view.ToggleWebButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await DrainAsync();
            Assert.Equal("Notifications", view.PageTitle.Text);
        });

        [Fact]
        public void AnUnlinkedPc_IsAskedOnHome_AndRemindedElsewhere() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub());
            void AssertShown(bool isBanner, bool isButton) {
                Assert.Equal(isBanner, view.LinkBanner.Visibility == Visibility.Visible);
                Assert.Equal(isButton, view.LinkButton.Visibility == Visibility.Visible);
            }

            await view.OnActivatedAsync();
            AssertShown(true, false);
            view.Navigate("library");
            await DrainAsync();
            AssertShown(false, true);

            GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone");
            GsAccountLinkingService.OnLinkingStatusChanged();
            await DrainAsync();
            AssertShown(false, false);
        });

        [Fact]
        public async Task WhatNeedsTheWebsite_LinksThisPcFirst() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["friends"] = "{}";
            hub.Answers["friends/games"] = "{}";
            hub.Answers["accounts/available"] = """{"missingPlatforms":[{"id":"steam","name":"Steam","available":true}]}""";
            var opened = new List<string>();
            var previous = GsHubShell.OpenUrl;
            GsHubShell.OpenUrl = opened.Add;
            try {
                async Task<HubRow> SteamAsync() => (await LoadAsync(hub, "settings")).Blocks.OfType<HubRows>().SelectMany(r => r.Rows).Single(r => r.Title == "Steam" && r.Value == null);
                async Task OpenFirstAsync(string page) => await (await LoadAsync(hub, page)).Blocks.OfType<HubStart>().Single().Actions[0].Run(CancellationToken.None);

                await OpenFirstAsync("social");
                await OpenFirstAsync("settings");
                Assert.False(string.IsNullOrEmpty(GsDataManager.Data.InstallID));
                Assert.All(opened, url => Assert.Equal("https://gamescrobbler.com/link?install_id=" + Uri.EscapeDataString(GsDataManager.Data.InstallID), url));
                Assert.Equal(2, opened.Count);
                Assert.Empty((await SteamAsync()).Actions ?? []);

                GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone");
                await OpenFirstAsync("social");
                Assert.Equal("https://gamescrobbler.com/dashboard/hub/settings/accounts", opened[2]);
                Assert.Empty((await LoadAsync(hub, "settings")).Blocks.OfType<HubStart>());
                Assert.Equal(Loc.hub_connect(), Assert.Single((await SteamAsync()).Actions!).Label);
            }
            finally {
                GsHubShell.OpenUrl = previous;
            }
        }

        [Fact]
        public void WebVersion_LeavesTheLinkMessageToTheSite() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub(), _ => new FakeContent());
            await view.OnActivatedAsync();
            Assert.Equal(Visibility.Visible, view.LinkBanner.Visibility);

            view.ToggleWebButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await DrainAsync();
            Assert.Equal(Visibility.Collapsed, view.LinkBanner.Visibility);
            Assert.Equal(Visibility.Collapsed, view.LinkButton.Visibility);

            view.ToggleWebButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await DrainAsync();
            Assert.Equal(Visibility.Visible, view.LinkBanner.Visibility);
        });

        [Fact]
        public async Task Home_ShowsTheServersFigures() {
            var content = await LoadAsync(Hub(), "home");

            var tiles = content.Blocks.OfType<HubTiles>().First().Tiles;
            Assert.Equal(HubFormat.Duration(7200), tiles[0].Value);
            Assert.Equal(["3", "41", "5", "0"], tiles.Skip(2).Take(4).Select(t => t.Value));
            Assert.Equal("RPG", tiles.Single(t => t.Label == nameof(Loc.hub_tile_genre)).Value);
            var platforms = Panels(content).OfType<HubDonut>().Single();
            Assert.Equal(["GOG", "Steam"], platforms.Slices.Select(s => s.Name));
            var persona = content.Blocks.OfType<HubText>().First();
            Assert.Equal((nameof(Loc.hub_persona_dedicated), nameof(Loc.hub_insight_streak)), (persona.Title, persona.Note));

            var most = content.Lists.Single(l => l.Title == nameof(Loc.native_dashboard_most_played)).Rows;
            Assert.Equal(["Hades", "Portal"], most.Select(r => r.Title));
            Assert.Equal([1, 0.5], most.Select(r => r.Progress));
        }

        [Fact]
        public async Task CompletionRate_IsShownOnlyWhenTheTotalIsKnown() {
            var hub = Hub();
            foreach (var page in new[] { "home", "stats" }) {
                hub.Answers["home/stats"] = StatsJson;
                Assert.Contains((await LoadAsync(hub, page)).Blocks.OfType<HubTiles>().SelectMany(b => b.Tiles), t => t.Label == nameof(Loc.hub_achievements_completion));
                hub.Answers["home/stats"] = StatsJson.Replace("\"completionRate\":40", "\"completionRate\":40,\"achievementTotalKnown\":false");
                Assert.DoesNotContain((await LoadAsync(hub, page)).Blocks.OfType<HubTiles>().SelectMany(b => b.Tiles), t => t.Label == nameof(Loc.hub_achievements_completion));
            }
        }

        [Fact]
        public async Task Queue_IsHiddenWithTheContinueModule() {
            var hub = Hub();
            const string queue = "\"items\":[{\"gameId\":70,\"title\":\"Queued game\",\"slug\":null}]";
            hub.Answers["planning"] = "{\"revision\":1,\"value\":{\"version\":1," + queue + "}}";
            Assert.Contains(Rows(await LoadAsync(hub, "home")), r => r.Title == "Queued game");
            hub.Answers["planning"] = "{\"revision\":1,\"value\":{\"version\":1,\"hidden\":[\"continue\"]," + queue + "}}";
            Assert.DoesNotContain(Rows(await LoadAsync(hub, "home")), r => r.Title == "Queued game");
        }

        private static IEnumerable<object> Panels(HubContent content) =>
            content.Blocks.OfType<HubPanels>().SelectMany(p => p.Items);

        [Fact]
        public async Task Charts_CountGames_UntilSomethingWasPlayed() {
            var hub = Hub();
            hub.Answers["home/stats"] = """{"summary":{"totalGames":16,"totalPlaytime":0},"platforms":[{"name":"steam","gameCount":11,"playtime":0},{"name":"gog","gameCount":5,"playtime":0}]}""";
            foreach (var page in new[] { "home", "stats" }) {
                Assert.Equal([11.0, 5], Panels(await LoadAsync(hub, page)).OfType<HubDonut>().Single().Slices.Select(s => s.Value));
                Assert.Empty(Panels(await LoadAsync(hub, page, Query("measure", "playtime"))).OfType<HubDonut>());
            }
        }

        [Fact]
        public async Task Home_ShowsNoPersonaOrGoals_ThatAreNotInTheAnswer() {
            var hub = Hub();
            hub.Answers["home/stats"] = """{"summary":{"totalGames":3,"totalPlaytime":7200},"playerType":"something new"}""";
            hub.Answers["recap"] = """{"goals":null}""";
            var content = await LoadAsync(hub, "home");
            Assert.DoesNotContain(content.Blocks.OfType<HubText>(), t => t.IsHeadline);
            Assert.DoesNotContain(content.Lists, l => l.Title == nameof(Loc.hub_goals));

            hub.Answers["recap"] = """{"goals":[{"id":"a","title":"Play more","metric":"hours","value":5,"target":10,"progress":0.5,"isReached":false}]}""";
            Assert.Equal(0.5, (await LoadAsync(hub, "home")).Lists.Single(l => l.Title == nameof(Loc.hub_goals)).Rows.Single().Progress);
        }

        [Fact]
        public async Task PlayNext_WordsTheReasonsItKnows() {
            var hub = Hub();
            hub.Answers["picks"] = """
                {"suggestions":[{"gameId":7,"gameTitle":"Portal","playtimeHours":0,"reasons":["3h left","Never played","Brand new"],
                 "reasonDetails":[{"code":"hours_remaining","value":3},{"code":"never_played"},{"code":"brand_new"}]}]}
                """;
            var row = (await LoadAsync(hub, "home")).Lists.Single(l => l.Title == nameof(Loc.hub_play_next_title)).Rows[0];
            Assert.Equal($"{nameof(Loc.hub_library_not_played)}\nBrand new", row.Detail);
        }

        /// <summary>The changes to the plans that were sent.</summary>
        private static List<string> Edits(FakeHub hub) =>
            hub.Requests.Where(r => r.request == "POST planning/operations").Select(r => r.body).ToList();

        [Fact]
        public async Task PlayQueue_SendsOnlyWhatChanged() {
            var hub = Hub();
            hub.Answers["planning/operations"] = "{}";
            hub.Answers["planning"] = """{"revision":4,"value":{"version":1,"items":[{"gameId":9,"title":"Celeste","slug":null},{"gameId":8,"title":"Hades","slug":null}]}}""";
            var lists = (await LoadAsync(hub, "home")).Lists.ToList();
            Assert.Null(await lists.Single(l => l.Title == nameof(Loc.hub_play_next_title)).Rows[0].Actions!.Single().Run(CancellationToken.None));

            var queue = lists.Single(l => l.Title == nameof(Loc.hub_queue)).Rows;
            Assert.Null(await ActionOf(queue[0], "\u2193").Run(CancellationToken.None));
            Assert.Null(await ActionOf(queue[1], "\u2191").Run(CancellationToken.None));
            Assert.Null(await ActionOf(queue[1], nameof(Loc.hub_queue_remove)).Run(CancellationToken.None));
            Assert.Equal([
                """{"type":"queue.add","game":{"gameId":7,"title":"Portal","slug":null}}""",
                """{"type":"queue.move","gameId":9,"direction":"later"}""",
                """{"type":"queue.move","gameId":8,"direction":"earlier"}""",
                """{"type":"queue.remove","gameId":8}"""
            ], Edits(hub));
            Assert.Empty(Saved(hub));
        }

        [Theory]
        [InlineData(422, """{"limit":100}""", nameof(Loc.hub_queue_full))]
        [InlineData(429, "{}", nameof(Loc.hub_error_rate_limited))]
        [InlineData(500, "{}", nameof(Loc.hub_error_change_failed))]
        public async Task PlayQueue_SaysWhyAGameWasNotAdded(int status, string answer, string expected) {
            var hub = Hub();
            hub.Override = path => path == "planning/operations" ? Answer(status, answer) : null;
            var next = (await LoadAsync(hub, "home")).Lists.Single(l => l.Title == nameof(Loc.hub_play_next_title)).Rows[0];
            Assert.Equal(expected, await next.Actions!.Single().Run(CancellationToken.None));
        }

        [Fact]
        public async Task Timeline_ShowsOneRowPerGameAndDay_AndGroupsAdditions() {
            var hub = Hub();
            hub.Answers["home/timeline"] = """
                {"events":[{"type":"session","timestamp":"2026-03-20T12:00:00Z","platform":"steam","game":{"title":"Hades","gameId":"8"},"metadata":{"sessionDuration":3600}},
                 {"type":"session","timestamp":"2026-03-20T11:00:00Z","platform":"steam","game":{"title":"Hades","gameId":"8"},"metadata":{"sessionDuration":1800}},
                 {"type":"achievement_unlocked","timestamp":"2026-03-20T11:30:00Z","platform":"steam","game":{"title":"Hades","gameId":"8"},"metadata":{"achievementName":"Escape"}},
                 {"type":"game_added","timestamp":"2026-03-20T10:00:00Z","platform":"gog","game":{"title":"Portal","gameId":"7"}},
                 {"type":"game_added","timestamp":"2026-03-20T10:00:00Z","platform":"gog","game":{"title":"Celeste","gameId":"9"}}]}
                """;

            var rows = Rows(await LoadAsync(hub, "timeline"));
            Assert.Equal(["Hades", "Escape", nameof(Loc.hub_event_games_added)], rows.Select(r => r.Title));
            Assert.Equal(HubFormat.Duration(5400), rows[0].Value);
            Assert.Equal("Escape", rows[1].Open!.Label);
            await rows[2].ToggleAsync(null, CancellationToken.None);
            Assert.Equal(["Portal", "Celeste"], rows[2].Children.Select(r => r.Title));

            var query = Query("layout", "calendar");
            query.Set("month", "2026-03");
            var month = (await LoadAsync(hub, "timeline", query)).Blocks.OfType<HubMonth>().Single();
            Assert.Equal(3, Assert.Single(month.Days).Value.Count);
            await month.Open(new DateTime(2026, 3, 20)).Run(CancellationToken.None);
            Assert.Equal(3, Rows(await LoadAsync(hub, "timeline", query)).Count);
        }

        [Fact]
        public void Table_SortsByFigures() => RunOnSta(() => {
            var view = new HubTableView {
                Data = new HubTable(null, ["Name", "Hours"], [
                    new([new("b"), new("9 h", 9)]), new([new("a"), new("10 h", 10)]), new([new("c"), new("2 h", 2)])
                ])
            };
            IEnumerable<string> Names() => view.Ordered().Select(l => l.Cells[0].Text);

            Assert.Equal(["b", "a", "c"], Names());
            view.Sort(1);
            Assert.Equal(["a", "b", "c"], Names());
            view.Sort(1);
            Assert.Equal(["c", "b", "a"], Names());
            view.Sort(0);
            Assert.Equal(["a", "b", "c"], Names());
            return Task.CompletedTask;
        });

        [Fact]
        public void Markdown_ShowsNoMarkers() => RunOnSta(() => {
            var view = new HubMarkdownView { Text = "# Title\n\nSome **bold** and *thin* `code`, 2 * 3 * 4.\n- one\n2. two\n> said\n\n---\n| a | b |\n|---|---|\n| 1 | [x](https://e.example) |" };
            Assert.Equal("Title\nSome bold and thin code, 2 * 3 * 4.\n•\none\n2.\ntwo\nsaid\na\nb\n1\nx (https://e.example)", view.Shown);
            return Task.CompletedTask;
        });

        [Fact]
        public void Markdown_SurvivesALinkThatCannotBeOpened() => RunOnSta(async () => {
            var tries = 0;
            var previous = GsHubShell.OpenUrl;
            GsHubShell.OpenUrl = _ => {
                tries++;
                throw new InvalidOperationException("No browser");
            };
            try {
                var link = Assert.Single(new HubMarkdownView { Text = "[lists](/dashboard/hub/lists)" }.Links);
                link.RaiseEvent(new RoutedEventArgs(System.Windows.Documents.Hyperlink.ClickEvent, link));
                await DrainAsync();
                Assert.Equal(1, tries);
            }
            finally {
                GsHubShell.OpenUrl = previous;
            }
        });

        [Theory]
        [InlineData("https://gamescrobbler.com/dashboard/hub/lists", "https://gamescrobbler.com/dashboard/hub/lists")]
        [InlineData("https://docs.gamescrobbler.com/a", "https://docs.gamescrobbler.com/a")]
        [InlineData("/games/hades", "https://gamescrobbler.com/games/hades")]
        [InlineData("//evil.example/games", null)]
        [InlineData("/\\evil.example/games", null)]
        [InlineData("http://gamescrobbler.com/", null)]
        [InlineData("https://evilgamescrobbler.com/", null)]
        [InlineData("https://gamescrobbler.com.evil.example/", null)]
        [InlineData("https://gamescrobbler.com@evil.example/", null)]
        [InlineData("https://someone@gamescrobbler.com/", null)]
        [InlineData("javascript:alert", null)]
        public void Markdown_OpensOnlyLinksToTheWebsite(string url, string? page) => RunOnSta(() => {
            var opened = new List<string>();
            var previous = GsHubShell.OpenUrl;
            GsHubShell.OpenUrl = opened.Add;
            try {
                var view = new HubMarkdownView { Text = $"See **[your lists]({url})**." };
                Assert.Equal(page != null ? "See your lists." : $"See your lists ({url}).", view.Shown);
                foreach (var link in view.Links) {
                    link.RaiseEvent(new RoutedEventArgs(System.Windows.Documents.Hyperlink.ClickEvent, link));
                }

                Assert.Equal(page != null ? new[] { page } : Array.Empty<string>(), opened);
            }
            finally {
                GsHubShell.OpenUrl = previous;
            }

            return Task.CompletedTask;
        });

        [Fact]
        public void Markdown_StaysReadable_WhenItsPatternsAreTooSlow() => RunOnSta(() => {
            var text = new string('[', 200_000);
            Assert.Equal(text, new HubMarkdownView { Text = text }.Shown);
            return Task.CompletedTask;
        });

        [Theory]
        [InlineData("Beneath a Steel Sky (1994)", "Beneath a Steel Sky")]
        [InlineData("Beneath a Steel Sky (1994) ", "Beneath a Steel Sky")]
        [InlineData("Portal (beta)", "Portal (beta)")]
        [InlineData("Game (19945)", "Game (19945)")]
        [InlineData("1994", "1994")]
        [InlineData("", "")]
        public void Covers_IgnoreTheYearSomeStoresAdd(string title, string expected) =>
            Assert.Equal(expected, GsLocalCovers.WithoutYear(title));

        [Fact]
        public void Covers_ComeFromPlaynite_BeforeTheWeb() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var file = Path.Combine(temp.Path, "cover.png");
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(
                1, 1, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new byte[4], 4)));
            using (var stream = File.Create(file)) {
                encoder.Save(stream);
            }

            var covers = new GsLocalCovers(
                () => [
                    new Game { Name = "HADES™ (2020)", CoverImage = "hades/cover.png" },
                    new Game { Name = "Celeste", CoverImage = "http://img.example/celeste.png" },
                    new Game { Name = "Portal", Icon = "portal/icon.png" }
                ],
                path => path == "hades/cover.png" ? file : throw new InvalidOperationException(path));
            var view = new GsNativeDashboardView(Hub(), _ => new FakeContent(), () => { }, () => { }, covers.Find);
            view.Navigate("library");
            await view.OnActivatedAsync();

            var rows = Rows(Assert.IsType<HubContent>(view.DataContext));
            var hades = rows.Single(r => r.Title == "Hades");
            Assert.Equal(file, hades.LocalCover);
            Assert.All(rows.Where(r => r != hades), r => Assert.Null(r.LocalCover));

            var loaded = new TaskCompletionSource<bool>();
            hades.PropertyChanged += (_, _) => loaded.TrySetResult(true);
            Assert.Null(hades.Image);
            Assert.Same(loaded.Task, await Task.WhenAny(loaded.Task, Task.Delay(TimeSpan.FromSeconds(10))));
            Assert.NotNull(hades.Image);
        });

        [Theory]
        [InlineData(1000, 6)]
        [InlineData(700, 3)]
        [InlineData(100, 1)]
        public void Grid_HasNoNearlyEmptyLastRow(double width, int columns) => RunOnSta(() => {
            var grid = new HubGrid { MinItemWidth = 150, Fills = true };
            for (var i = 0; i < 6; i++) {
                grid.Children.Add(new System.Windows.Controls.Border { Height = 50 });
            }

            grid.Measure(new Size(width, double.PositiveInfinity));

            var rows = 6 / columns;
            Assert.Equal((rows * 50) + ((rows - 1) * 16), grid.DesiredSize.Height);
            return Task.CompletedTask;
        });

        [Fact]
        public async Task DailyChart_UsesUtcDays() {
            var hub = Hub();
            var today = DateTime.UtcNow.Date;
            hub.Answers["home/stats"] = $$"""
                {"playtimeByDate":[{"date":"{{today:yyyy-MM-dd}}","playtime":3600},{"date":"{{today.AddDays(-6):yyyy-MM-dd}}","playtime":1800},{"date":"{{today.AddDays(-7):yyyy-MM-dd}}","playtime":9000}]}
                """;

            var columns = (await LoadAsync(hub, "stats", Query("period", "7d"))).Blocks.OfType<HubChart>().Single().Columns;

            Assert.Equal(7, columns.Count);
            Assert.Equal(HubFormat.MaxBarHeight, columns[^1].BarHeight);
            Assert.Equal(HubFormat.MaxBarHeight / 2, columns[0].BarHeight);
            Assert.Single(columns, c => c.Value.Length > 0);
        }

        [Fact]
        public async Task Library_SendsTheSelection_AndOffersChangesOnlyForMatchedGames() {
            var hub = Hub();
            var query = Query("filter", "hidden");
            query.Set("sort", "name");
            query.Search = "a&b";
            query.Offset = 50;

            var rows = Rows(await LoadAsync(hub, "library", query));

            Assert.Contains(hub.Requests, r => r.request == "GET library?sort=name&sortDir=asc&filter=hidden&includeHidden=true&search=a%26b&limit=50&offset=50");
            Assert.True(rows[0].HasImage);
            Assert.StartsWith("★ · GOG, Steam", rows[0].Detail);
            Assert.Null(rows[1].Actions);

            Assert.Equal(nameof(Loc.hub_error_change_gone), await rows[0].Actions![0].Run(CancellationToken.None));
            Assert.Equal(("PATCH library/8/favorite", "{\"isFavorite\":false}"), hub.Requests[^1]);
            await rows[0].Actions![1].Run(CancellationToken.None);
            Assert.Equal(("PATCH library/8/hidden", "{\"isHidden\":true}"), hub.Requests[^1]);
        }

        [Fact]
        public async Task Lists_CompleteSmartOnesAndRemoveFromOthers() {
            var hub = Hub();
            hub.Override = path => path.Contains("/items/") || path.EndsWith("/complete") ? Task.FromResult(new HubResponse(200, default)) : null;

            Assert.Null(await Rows(await OpenListAsync(hub, "Backlog"))[0].Actions![1].Run(CancellationToken.None));
            Assert.Equal(("PATCH lists/backlog/7/complete", "{\"status\":\"completed\"}"), hub.Requests[^1]);

            Assert.Null(await Rows(await OpenListAsync(hub, "Wishlist"))[0].Actions![1].Run(CancellationToken.None));
            Assert.Equal("DELETE lists/wishlist/items/9", hub.Requests[^1].request);
        }

        [Fact]
        public void SelectionAndPaging_AreSentAndStartOver() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            view.Navigate("library");
            await DrainAsync();
            await RenderAsync(view);
            Assert.Equal(Visibility.Visible, view.Pager.Visibility);
            Assert.False(view.PreviousButton.IsEnabled);
            var loads = hub.Requests.Count(r => r.request.StartsWith("GET library?"));

            view.NextButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await DrainAsync();
            await RenderAsync(view);
            Assert.EndsWith("offset=50", hub.Requests.Last(r => r.request.StartsWith("GET library?")).request);

            var box = Descendants<System.Windows.Controls.ComboBox>(view).Single(c => c.DataContext is HubFilter { Key: "sort" });
            box.SelectedValue = "name";
            await DrainAsync();
            await RenderAsync(view);
            var last = hub.Requests.Last(r => r.request.StartsWith("GET library?")).request;
            Assert.Contains("sort=name", last);
            Assert.EndsWith("offset=0", last);

            // One load each: showing the current selection must not count as changing it.
            Assert.Equal(loads + 2, hub.Requests.Count(r => r.request.StartsWith("GET library?")));
        });

        private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject {
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++) {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child is T match) {
                    yield return match;
                }

                foreach (var item in Descendants<T>(child)) {
                    yield return item;
                }
            }
        }

        [Fact]
        public async Task Generate_PollsUntilTheNewResultArrives() {
            var hub = Hub();
            var polls = 0;
            hub.Override = path => {
                string? json = path switch {
                    "ai/dossier/generate" => """{"generating":true,"startedAt":"2026-03-20T10:00:00Z"}""",
                    _ when path.Contains("generationStartedAt") => ++polls < 2
                        ? """{"dossier":"old","generatedAt":"2026-03-01T00:00:00Z"}"""
                        : """{"dossier":"new","generatedAt":"2026-03-20T10:01:00Z"}""",
                    _ => null
                };
                return json == null ? null : Task.FromResult(new HubResponse(200, JsonDocument.Parse(json).RootElement));
            };
            var generate = (await LoadAsync(hub, "dossier")).Blocks.OfType<HubStart>().Single().Actions[0];

            var interval = GsHubPages.PollInterval;
            GsHubPages.PollInterval = TimeSpan.Zero;
            try {
                Assert.Null(await generate.Run(CancellationToken.None));
                Assert.Equal(2, polls);

                hub.Override = _ => Task.FromResult(new HubResponse(503, default));
                Assert.Equal(nameof(Loc.native_dashboard_failed), await generate.Run(CancellationToken.None));
            }
            finally {
                GsHubPages.PollInterval = interval;
            }
        }

        [Fact]
        public void Chat_ShowsTheAnswerAndKeepsTheConversation() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            const string Id = "6f9619ff-8b86-4d01-b42d-00cf4fc964ff";
            var hub = Hub();
            hub.Events.AddRange([$$"""{"type":"start","conversationId":"{{Id}}"}""", """{"type":"token","token":"Play "}""", """{"type":"token","token":"Hades"}""", """{"type":"done"}"""]);
            var view = NativeView(hub);
            view.Navigate("chat");
            await DrainAsync();

            view.ChatBox.Text = "What now?";
            await view.SendChatAsync();
            Assert.Equal(["What now?", "Play Hades"], view.ChatList.Items.Cast<GsNativeDashboardView.ChatMessage>().Select(m => m.Text));

            hub.Events.Clear();
            hub.Events.Add("""{"type":"error","error":"x"}""");
            view.ChatBox.Text = "And then?";
            await view.SendChatAsync();
            Assert.Contains(Id, hub.Requests[^1].body);
            Assert.Equal(3, view.ChatList.Items.Count);
            Assert.Equal(nameof(Loc.hub_chat_failed), view.MessageText.Text);
        });

        private static void Click(System.Windows.Controls.Primitives.ButtonBase button) =>
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        [Fact]
        public void EveryPage_AndWhatItOpens_Renders() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub());
            await view.OnActivatedAsync();
            var opened = 0;
            foreach (var (page, key, value) in new[] {
                ("home", "", ""), ("stats", "view", "charts"), ("stats", "view", "tables"), ("stats", "view", "sessions"), ("timeline", "layout", "calendar"), ("timeline", "layout", "covers"), ("library", "", ""), ("lists", "", ""), ("lists", "list", "wishlist"), ("universe", "", ""), ("social", "", ""),
                ("social", "view", "coop"), ("settings", "", ""), ("settings", "section", "profile"), ("settings", "section", "playing"),
                ("settings", "section", "ai"), ("settings", "section", "data"), ("wrapped", "", "")
            }) {
                view.Navigate(page);
                view.Query.Set(key, value);
                await view.ShowPageAsync();
                await RenderAsync(view);
                Assert.True(view.MessageText.Visibility == Visibility.Collapsed, $"{page} {value}: {view.MessageText.Text}");

                // Only actions that open a detail page send nothing, so every other one is left alone.
                var root = view.Query;
                var content = Assert.IsType<HubContent>(view.DataContext);
                var actions = content.Lists.SelectMany(b => b.Rows).SelectMany(r => (r.Actions ?? []).Append(r.Open))
                    .Concat(content.Blocks.OfType<HubButtons>().SelectMany(b => b.Actions))
                    .OfType<HubAction>()
                    .Where(a => a.Label is nameof(Loc.hub_edit) or nameof(Loc.hub_lists_new) or nameof(Loc.hub_lists_edit) or nameof(Loc.hub_lists_add_game) or nameof(Loc.hub_import) or nameof(Loc.hub_deals) or nameof(Loc.hub_tonight) or nameof(Loc.hub_home_customize) or nameof(Loc.hub_profile_share) or nameof(Loc.hub_share_save_card) or "Hades" or "Portal")
                    .ToList();
                foreach (var action in actions) {
                    await view.RunActionAsync(action);
                    Assert.True(view.Query.IsDetail, $"{page}: {action.Label}");
                    Assert.Equal(Visibility.Visible, view.BackButton.Visibility);
                    await RenderAsync(view);
                    Assert.True(view.MessageText.Visibility == Visibility.Collapsed, $"{page}, {action.Label}: {view.MessageText.Text}");
                    Assert.NotEmpty(Assert.IsType<HubContent>(view.DataContext).Blocks);
                    opened++;
                    Click(view.BackButton);
                    await DrainAsync();
                    Assert.Same(root, view.Query);
                }
            }

            Assert.True(opened >= 12, $"Only {opened} detail pages were opened");
        });

        [Fact]
        public void DestructiveActions_AskFirst() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub());
            await view.OnActivatedAsync();
            var runs = 0;
            var action = new HubAction("Delete", _ => {
                runs++;
                return Task.FromResult<string?>(null);
            }, "Sure?");

            view.Request(action);
            await DrainAsync();
            Assert.Equal(0, runs);
            Assert.Equal(Visibility.Visible, view.ConfirmPanel.Visibility);

            // Leaving the page takes the question back.
            view.Navigate("stats");
            await DrainAsync();
            Click(view.ConfirmButton);
            Assert.Equal(0, runs);

            view.Request(action);
            Click(view.ConfirmButton);
            await DrainAsync();
            Assert.Equal(1, runs);
            Assert.Equal(Visibility.Collapsed, view.ConfirmPanel.Visibility);
        });

        [Fact]
        public async Task ANewAccount_IsToldHowToFillEachPage() {
            using var temp = TempPluginDir.CreateWithDataManager();
            GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone");
            var hub = new FakeHub { Override = _ => Task.FromResult(new HubResponse(200, JsonDocument.Parse("{}").RootElement)) };
            async Task<HubStart> StartAsync(string page, string view = "") {
                var query = new HubQuery();
                if (view.Length > 0) {
                    query.Set("view", view);
                }

                var content = await LoadAsync(hub, page, query);
                Assert.Empty(content.Blocks.OfType<HubButtons>());
                return Assert.Single(content.Blocks.OfType<HubStart>());
            }

            Assert.Equal(nameof(Loc.hub_generate), Assert.Single((await StartAsync("dossier")).Actions).Label);
            Assert.Equal(nameof(Loc.hub_generate), Assert.Single((await StartAsync("roast")).Actions).Label);
            Assert.Empty((await StartAsync("wrapped")).Actions);
            Assert.Empty((await StartAsync("achievements")).Actions);
            Assert.Equal([nameof(Loc.hub_lists_new), nameof(Loc.hub_import)], (await StartAsync("lists")).Actions.Select(a => a.Label));
            foreach (var view in new[] { "friends", "leaderboard", "coop", "servers", "accounts" }) {
                Assert.Equal(nameof(Loc.hub_connect), (await StartAsync("social", view)).Actions[0].Label);
            }
        }

        [Fact]
        public async Task AnEmptyWrapped_ThatIsPublic_CanStillBeStopped() {
            var hub = Hub();
            hub.Answers["recap"] = """{"year":2026,"isPublic":true,"shareToken":"t","data":{}}""";
            Assert.Contains((await LoadAsync(hub, "wrapped")).Blocks.OfType<HubButtons>().Single().Actions, a => a.Label == nameof(Loc.hub_share_stop));
        }

        [Fact]
        public async Task Friends_AreSearchedByTheirOwnName() =>
            Assert.Equal(nameof(Loc.hub_search_name), (await LoadAsync(Hub(), "social")).SearchLabel);

        [Fact]
        public async Task EverythingThatDeletesOrPublishes_HasAConfirmation() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["recap"] = """{"year":2026,"isPublic":false,"data":{"totalPlaytimeHours":2}}""";
            var share = (await LoadAsync(hub, "wrapped")).Blocks.OfType<HubButtons>().First().Actions;
            Assert.NotNull(share.Single(a => a.Label == nameof(Loc.hub_share_create)).Confirm);

            hub.Answers["recap"] = """{"year":2026,"isPublic":true,"shareToken":"t","shortCode":"abc","data":{}}""";
            share = (await LoadAsync(hub, "wrapped")).Blocks.OfType<HubButtons>().First().Actions;
            Assert.NotNull(share.Single(a => a.Label == nameof(Loc.hub_share_stop)).Confirm);

            var query = new HubQuery();
            await Rows(await LoadAsync(hub, "lists", query))[1].Actions!.Single(a => a.Label == nameof(Loc.hub_lists_edit)).Run(CancellationToken.None);
            var edit = await query.Current.Load!(hub, query.Current, CancellationToken.None);
            Assert.NotNull(edit.Blocks.OfType<HubButtons>().Single().Actions.Single(a => a.Label == nameof(Loc.hub_delete)).Confirm);

            query = new HubQuery();
            var accounts = Rows(await LoadAsync(hub, "settings", query));
            await accounts[0].Actions![1].Run(CancellationToken.None);
            var account = await query.Current.Load!(hub, query.Current, CancellationToken.None);
            Assert.All(account.Blocks.OfType<HubButtons>().Single().Actions, a => Assert.NotNull(a.Confirm));
        }

        [Fact]
        public async Task Game_SavesStatusAndRating_AndOpensOnlySecureStoreLinks() {
            var hub = Hub();
            var query = new HubQuery();
            await Rows(await LoadAsync(hub, "library", query))[0].Open!.Run(CancellationToken.None);
            var game = await query.Current.Load!(hub, query.Current, CancellationToken.None);

            var form = game.Blocks.OfType<HubForm>().Single();
            Assert.Equal(["in_progress", "8", "0"], form.Fields.Select(f => f.Text));
            form.Fields[0].Choice = "beaten";
            form.Fields[1].Choice = string.Empty;
            await form.Submit.Run(CancellationToken.None);
            Assert.Equal(("PATCH game/8/state", """{"userRating":null,"backlogPriority":0,"completionStatus":"beaten"}"""), hub.Requests[^1]);

            // A rating alone leaves the status out, or it would count as set by hand.
            form.Fields[1].Choice = "9";
            await form.Submit.Run(CancellationToken.None);
            Assert.Equal(("PATCH game/8/state", """{"userRating":9,"backlogPriority":0}"""), hub.Requests[^1]);

            var deals = game.Lists.Single(r => r.Title == nameof(Loc.hub_deals)).Rows;
            Assert.Equal([1, 0], deals.Select(d => d.Actions!.Count));
        }

        [Fact]
        public async Task Lists_CreateSelectsTheNewList_AndAddSendsItsId() {
            var hub = Hub();
            var query = new HubQuery();
            await (await LoadAsync(hub, "lists", query)).Blocks.OfType<HubButtons>().Single().Actions[0].Run(CancellationToken.None);
            var form = (await query.Current.Load!(hub, query.Current, CancellationToken.None)).Blocks.OfType<HubForm>().Single();
            Assert.Equal(nameof(Loc.hub_lists_name_missing), await form.Submit.Run(CancellationToken.None));

            hub.Answers["lists"] = """{"list":{"slug":"new-one"}}""";
            form.Fields[0].Text = " New one ";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Equal(("POST lists", """{"name":"New one","description":""}"""), hub.Requests[^1]);
            Assert.False(query.Current.IsDetail);
            Assert.Equal("New one", query.TakeNext()?.Label);

            hub = Hub();
            hub.Answers["games/search"] = """{"suggestions":[{"id":"9","title":"Celeste","releaseYear":2018}]}""";
            query = new HubQuery();
            await (await OpenListAsync(hub, "Wishlist", query)).Blocks.OfType<HubButtons>().Single().Actions.Single(a => a.Label == nameof(Loc.hub_lists_add_game)).Run(CancellationToken.None);
            query = query.Current;
            query.Search = "cel";
            await Rows(await query.Current.Load!(hub, query.Current, CancellationToken.None))[0].Actions![0].Run(CancellationToken.None);
            Assert.Equal(("POST lists/wishlist/items", """{"gameIds":[9]}"""), hub.Requests[^1]);
        }

        [Fact]
        public async Task Import_ShowsAPreviewBeforeChangingAnything() {
            var hub = Hub();
            hub.Answers["list-services/steam/accounts"] = """{"success":true,"data":{"accounts":[{"id":"a1","name":"me"}]}}""";
            hub.Answers["lists/import/preview"] = """{"success":true,"data":{"previewId":"p1","lists":[{"key":"k","name":"Wishlist","matched":1,"items":[{"title":"Celeste","status":"matched"},{"title":"Gone","status":"unmapped"}]}]}}""";
            hub.Answers["lists/import/apply"] = "{}";
            var query = new HubQuery();
            await (await LoadAsync(hub, "lists", query)).Blocks.OfType<HubButtons>().Single().Actions.Single(a => a.Label == nameof(Loc.hub_import)).Run(CancellationToken.None);
            var import = query.Current;
            Assert.Null(await Rows(await import.Load!(hub, import, CancellationToken.None))[0].Actions![0].Run(CancellationToken.None));
            Assert.Equal(("POST lists/import/preview", """{"provider":"steam","accountId":"a1"}"""), hub.Requests[^1]);
            Assert.DoesNotContain(hub.Requests, r => r.request.EndsWith("/apply"));

            var preview = await query.Current.Load!(hub, query.Current, CancellationToken.None);
            Assert.Equal(["Celeste", "Gone"], Rows(preview).Select(r => r.Title));
            var apply = preview.Blocks.OfType<HubForm>().Single();
            Assert.Null(await apply.Submit.Run(CancellationToken.None));
            Assert.Equal(("POST lists/import/apply", """{"previewId":"p1","targets":[{"key":"k"}]}"""), hub.Requests[^1]);
            Assert.Equal(nameof(Loc.hub_import_done), query.Current.Title);
            apply.Fields[0].Text = "wishlist";
            await apply.Submit.Run(CancellationToken.None);
            Assert.EndsWith("""[{"key":"k","slug":"wishlist"}]}""", hub.Requests[^1].body);
        }

        [Fact]
        public async Task Coop_AsksOnlyOnceTwoFriendsAreSelected() {
            var hub = Hub();
            hub.Answers["friends/games"] = """{"friends":[{"steamId":"1","displayName":"Ana"},{"steamId":"2","displayName":"Ben"}]}""";
            var query = Query("view", "coop");
            await Rows(await LoadAsync(hub, "social", query))[0].Actions![0].Run(CancellationToken.None);
            var one = await LoadAsync(hub, "social", query);
            Assert.DoesNotContain(hub.Requests, r => r.request.Contains("/coop"));

            await Rows(one)[1].Actions![0].Run(CancellationToken.None);
            Assert.Equal("Hades", Rows(await LoadAsync(hub, "social", query))[0].Title);
            Assert.Contains(hub.Requests, r => r.request == "GET friends/coop?friends=1%2C2");
        }

        [Fact]
        public async Task Universe_LinksEachGameToItsGroups() {
            var universe = (await LoadAsync(Hub(), "universe")).Blocks.OfType<HubUniverse>().Single();
            foreach (var mode in Enum.GetValues(typeof(HubUniverseMode)).Cast<HubUniverseMode>()) {
                var nodes = HubUniverseLayout.Create(universe, new HubUniverseOptions { Mode = mode }).Nodes;
                Assert.Equal(["Adventure", "Hades", "Indie", "Oxenfree", "Portal", "RPG"], nodes.Where(n => !n.IsUser).Select(n => n.Name).OrderBy(i => i));
                Assert.All(nodes, n => Assert.True(!double.IsNaN(n.X + n.Y + n.Z) && !double.IsInfinity(n.X + n.Y + n.Z) && n.Neighbors.Count > 0));
                Assert.Equal(nodes.Count, nodes.Select(n => (Math.Round(n.X), Math.Round(n.Y), Math.Round(n.Z))).Distinct().Count());
                Assert.All(nodes.Where(n => !n.IsUser), n => Assert.NotNull(n.Open));

                // The graph counts in hours.
                Assert.Equal(HubFormat.Duration(7200), nodes.Single(n => n.Name == "Hades").Detail);
            }
        }

        [Fact]
        public async Task Universe_ShowsWhatTheControlsSelect() {
            var universe = (await LoadAsync(Hub(), "universe")).Blocks.OfType<HubUniverse>().Single();
            var top = HubUniverseLayout.Create(universe, new HubUniverseOptions { GameCount = 1 });
            Assert.Equal(1, top.GameCount);
            Assert.Equal(universe.Games[0].Row.Title, top.Nodes.Single(n => n.Game != null).Name);
            Assert.DoesNotContain(HubUniverseLayout.Create(universe, new HubUniverseOptions { ShowsGroups = false }).Nodes, n => n.Group != null);
            Assert.Single(HubUniverseLayout.Create(universe, new HubUniverseOptions { MinGroupSize = 50 }).Nodes);
        }

        [Fact]
        public void Universe_FindsAndSelectsANode() => RunOnSta(async () => {
            var universe = (await LoadAsync(Hub(), "universe")).Blocks.OfType<HubUniverse>().Single();
            var view = new HubUniverseView { Data = universe };
            Assert.Equal("Hades", Assert.Single(view.Find("hade")).Name);
            Assert.Empty(view.Find(" "));
            view.Map.Selected = view.Find("hades")[0];
            Assert.Equal("Hades", view.Map.Selected.Name);
        });

        [Fact]
        public async Task Universe_ShowsALibraryThatWasNeverPlayed() {
            var hub = Hub();
            hub.Answers["home/graph"] = """{"graphData":{"nodes":[{"id":"game_1","type":"game","label":"Portal","genre":"Puzzle","timePlayed":0}],"links":[]}}""";

            var universe = (await LoadAsync(hub, "universe")).Blocks.OfType<HubUniverse>().Single();
            Assert.Equal("Puzzle", Assert.Single(universe.Groups).Name);
            Assert.Equal("Portal", Assert.Single(universe.Games).Row.Title);

            var themes = await LoadAsync(hub, "universe", Query("group", "theme"));
            Assert.Equal(nameof(Loc.hub_universe_unplayed), themes.Blocks.OfType<HubText>().Single().Text);
        }

        [Fact]
        public async Task LibraryCovers_CarryTheirMarks() {
            var rows = Rows(await LoadAsync(Hub(), "library"));
            Assert.Equal(["GOG", "Steam"], rows[0].Platforms.Select(p => p.Name));
            Assert.All(rows[0].Platforms, p => Assert.NotNull(p.Icon));
            Assert.Equal(["2", "93"], rows[0].Badges.Select(b => b.Text));
            Assert.NotNull(rows[0].Playtime);

            Assert.Null(rows[1].Playtime);
            Assert.Equal(nameof(Loc.hub_library_not_played), rows[1].CoverCaption);
            Assert.Equal(nameof(Loc.hub_library_unmatched), Assert.Single(rows[1].Badges).Tooltip);
        }

        [Fact]
        public async Task Platforms_ShowTheirLogo() {
            using var temp = TempPluginDir.CreateWithDataManager();
            Assert.All(GsPlatformIcons.Ids, id => Assert.False(GsPlatformIcons.Find(id)!.Bounds.IsEmpty, id));
            Assert.Null(GsPlatformIcons.Find("something new"));
            Assert.Same(GsPlatformIcons.Find("itch"), GsPlatformIcons.Find("ItchIO"));

            var rows = (await LoadAsync(Hub(), "settings")).Blocks.OfType<HubRows>().Take(2).SelectMany(b => b.Rows).ToList();
            Assert.All(rows, r => Assert.NotNull(r.Icon));
            Assert.All(rows, r => Assert.True(r.ShowsImage));
        }

        [Fact]
        public async Task Home_LeavesOutWhatANewAccountHasNot() {
            var hub = Hub();
            hub.Override = _ => Task.FromResult(new HubResponse(200, JsonDocument.Parse("""{"summary":{"totalGames":16}}""").RootElement));

            var blocks = (await LoadAsync(hub, "home")).Blocks;
            Assert.Collection(blocks,
                b => Assert.Equal(nameof(Loc.hub_home_no_playtime), Assert.IsType<HubText>(b).Text),
                b => Assert.IsType<HubTiles>(b),
                b => Assert.IsType<HubButtons>(b),
                b => Assert.Equal(nameof(Loc.native_dashboard_scope), Assert.IsType<HubText>(b).Text));
        }

        [Fact]
        public void Generate_ContinuesOnceTheUserAgrees() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var agreed = false;
            hub.Override = path => path switch {
                "ai/dossier/generate" when !agreed => Task.FromResult(new HubResponse(403, JsonDocument.Parse("""{"error":"ai_consent_required"}""").RootElement)),
                "ai/dossier/generate" => Task.FromResult(new HubResponse(200, JsonDocument.Parse("{}").RootElement)),
                _ => null
            };
            var view = NativeView(hub);
            view.Navigate("dossier");
            await DrainAsync();
            await view.RunActionAsync(Assert.IsType<HubContent>(view.DataContext).Blocks.OfType<HubStart>().Single().Actions[0]);
            Assert.True(view.Query.IsDetail);
            Assert.Single(hub.Requests, r => r.request == "POST ai/dossier/generate");

            agreed = true;
            await view.RunActionAsync(Assert.IsType<HubContent>(view.DataContext).Blocks.OfType<HubButtons>().Single().Actions[0]);
            Assert.False(view.Query.IsDetail);
            Assert.Equal(2, hub.Requests.Count(r => r.request == "POST ai/dossier/generate"));
            Assert.Null(view.Query.TakeNext());
        });

        [Fact]
        public void Chat_SuggestsQuestions_AndSendsTheChosenOne() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            view.Navigate("chat");
            await DrainAsync();
            var prompts = view.ChatPrompts.Items.Cast<string>().ToList();
            Assert.Equal(4, prompts.Distinct().Count());

            view.MorePromptsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(20, view.ChatPrompts.Items.Cast<string>().Distinct().Count());

            view.ChatBox.Text = "A draft";
            await view.SendChatAsync(prompts[0]);
            Assert.Contains(prompts[0], Assert.Single(hub.Requests, r => r.request == "STREAM ai/chat").body);
            Assert.Equal("A draft", view.ChatBox.Text);
        });

        [Fact]
        public void Chat_WithoutConsent_ShowsTheTermsAndKeepsTheQuestion() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.StreamFailure = HttpStatusCode.Forbidden;
            var view = NativeView(hub);
            view.Navigate("chat");
            await DrainAsync();
            view.ChatBox.Text = "What now?";
            await view.SendChatAsync();

            var consent = Assert.IsType<HubContent>(view.DataContext);
            Assert.Empty(view.ChatList.Items);
            Assert.Equal("What now?", view.ChatBox.Text);
            Assert.DoesNotContain(hub.Requests, r => r.request == "POST ai/consent");

            hub.Events.Add("""{"type":"token","token":"Play"}""");
            hub.StreamFailure = null;
            await view.RunActionAsync(consent.Blocks.OfType<HubButtons>().Single().Actions[0]);
            Assert.Contains(("POST ai/consent", """{"Version":"v7"}"""), hub.Requests);
            Assert.Equal(Visibility.Visible, view.ChatPanel.Visibility);

            // The question goes out by itself now.
            await DrainAsync();
            Assert.Contains("What now?", Assert.Single(hub.Requests, r => r.request == "STREAM ai/chat").body);
            Assert.Empty(view.ChatBox.Text);
        });

        [Fact]
        public async Task Consent_ShowsTheWholeText_AndAgreesToExactlyThat() {
            var hub = Hub();
            var query = new HubQuery();
            query.Open("Terms", (h, q, ct) => GsHubPages.LoadConsentAsync(h, q, null, ct));
            var consent = await query.Current.Load!(hub, query.Current, CancellationToken.None);
            var terms = consent.Blocks.OfType<HubText>().Last();
            Assert.Equal(("AI", "Shared:\n- Library\n- Name\n\nPrivate.\n\nOnce."), (terms.Title, terms.Text));
            var agree = consent.Blocks.OfType<HubButtons>().Single().Actions.Single();
            Assert.Equal("Agree", agree.Label);

            // The text changed since. The user has to read the new one, so nothing continues.
            hub.Override = path => path == "ai/consent" ? Answer(409, """{"code":"ai_consent_version_required"}""") : null;
            Assert.Null(await agree.Run(CancellationToken.None));
            Assert.Equal(("POST ai/consent", """{"Version":"v7"}"""), hub.Requests[^1]);
            Assert.True(query.Current.IsDetail);

            hub.Override = path => path == "ai/consent" ? Answer(500, "{}") : null;
            Assert.Equal(nameof(Loc.hub_error_change_failed), await agree.Run(CancellationToken.None));
            Assert.True(query.Current.IsDetail);

            hub.Override = null;
            Assert.Null(await agree.Run(CancellationToken.None));
            Assert.False(query.Current.IsDetail);
        }

        [Theory]
        [InlineData("""{"hasConsent":false}""")]
        [InlineData("""{"hasConsent":false,"disclosure":{"title":"AI","shareTitle":"Shared:","shareItems":["Library"],"privacyNote":"Private.","agreeLabel":"Agree"}}""")]
        [InlineData("""{"hasConsent":false,"disclosure":{"version":"v7","title":"AI","shareTitle":"Shared:","shareItems":[],"privacyNote":"Private.","agreeLabel":"Agree"}}""")]
        public async Task Consent_WithoutTheWholeText_CannotBeGiven(string answer) {
            var hub = Hub();
            hub.Answers["ai/consent"] = answer;
            await Assert.ThrowsAsync<HubException>(() => GsHubPages.LoadConsentAsync(hub, new HubQuery(), null, CancellationToken.None));
            Assert.DoesNotContain(hub.Requests, r => r.request.StartsWith("POST", StringComparison.Ordinal));
        }

        [Fact]
        public void Chat_OpensASavedConversation() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub());
            view.Navigate("chat");
            await DrainAsync();
            Click(view.ChatHistoryButton);
            await DrainAsync();
            await view.RunActionAsync(Rows(Assert.IsType<HubContent>(view.DataContext))[0].Open!);

            Assert.Equal(Visibility.Visible, view.ChatPanel.Visibility);
            Assert.Equal(["Hi", "**Hello**"], view.ChatList.Items.Cast<GsNativeDashboardView.ChatMessage>().Select(m => m.Text));
        });

        [Fact]
        public void SettingsCards_EachHaveOneFilledHeader() {
            var xaml = System.Xml.Linq.XDocument.Load(System.IO.Path.Combine(RepoRoot(), "View", "GsPluginSettingsView.xaml"));
            var cards = xaml.Descendants().Where(e => e.Name.LocalName == "HeaderedContentControl").ToList();
            Assert.Equal(7, cards.Count);
            Assert.All(cards, c => {
                Assert.StartsWith("{DynamicResource LOCGsPlugin", c.Attribute("Header")!.Value);
                Assert.DoesNotContain(c.Descendants(), d => d.Attribute("Style")?.Value == "{StaticResource AccentBarStyle}");
            });
        }

        private static string RepoRoot() {
            var directory = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "GsPlugin.sln"))) {
                directory = directory.Parent;
            }

            return directory!.FullName;
        }

        [Theory]
        [InlineData(0, nameof(Loc.native_dashboard_minutes))]
        [InlineData(30, nameof(Loc.native_dashboard_under_a_minute))]
        [InlineData(300, nameof(Loc.native_dashboard_minutes))]
        [InlineData(3600, nameof(Loc.native_dashboard_hours))]
        [InlineData(5400, nameof(Loc.native_dashboard_hours_minutes))]
        [InlineData(360060, nameof(Loc.native_dashboard_hours))]
        public void Duration_PicksTheUnit(double seconds, string expected) {
            Assert.Equal(expected, HubFormat.Duration(seconds));
        }

        [Theory]
        [InlineData("https://img.example/a.png", true)]
        [InlineData("http://img.example/a.png", false)]
        [InlineData("file:///C:/a.png", false)]
        [InlineData(null, false)]
        public void Images_LoadOnlyOverHttps(string? url, bool expected) {
            Assert.Equal(expected, new HubRow("x", ImageUrl: url).HasImage);
        }
    }
}
