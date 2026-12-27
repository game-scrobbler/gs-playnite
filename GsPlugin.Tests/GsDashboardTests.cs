using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.View;
using Playnite;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>
    /// Covers the choice between the web and the native dashboard, and the native one's pages.
    /// Loc returns message ids in tests, so durations are compared with LocId.
    /// </summary>
    [Collection("StaticManagerTests")]
    public class GsDashboardTests {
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

        private static GsDashboardView CreateView(List<FakeContent> created) => new(kind => {
            var content = new FakeContent { Kind = kind };
            created.Add(content);
            return content;
        });

        [Fact]
        public void WebDashboardIsTheDefault_AndPauseOverridesTheChoice() {
            using var temp = TempPluginDir.CreateWithDataManager();
            Assert.Equal(GsDashboardKind.Web, GsDashboardSurface.CurrentKind);

            SetNative(true);
            Assert.Equal(GsDashboardKind.Native, GsDashboardSurface.CurrentKind);

            GsDataManager.PerformOptOut();
            Assert.Equal(GsDashboardKind.OptedOut, GsDashboardSurface.CurrentKind);
        }

        [Fact]
        public void Settings_RadioButtonsMirrorOneStoredChoice() {
            var settings = new GsPluginSettings();
            Assert.True(settings.UseWebDashboard);

            var changed = new List<string?>();
            settings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            settings.UseWebDashboard = false;

            Assert.True(settings.UseNativeDashboard);
            Assert.Contains(nameof(GsPluginSettings.UseWebDashboard), changed);
            Assert.Contains(nameof(GsPluginSettings.UseNativeDashboard), changed);

            var json = JsonSerializer.Serialize(settings);
            Assert.DoesNotContain(nameof(GsPluginSettings.UseWebDashboard), json);
            Assert.True(JsonSerializer.Deserialize<GsPluginSettings>(json)!.UseNativeDashboard);
            Assert.False(JsonSerializer.Deserialize<GsPluginSettings>("{}")!.UseNativeDashboard);
        }

        [Fact]
        public void ChangingTheSetting_SwapsAnOpenDashboard() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            await using var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());

            SetNative(true);
            await DrainAsync();

            Assert.Equal([GsDashboardKind.Web, GsDashboardKind.Native], created.Select(c => c.Kind));
            Assert.True(created[0].IsDisposed);
            Assert.Same(created[1], view.View);
            Assert.Equal(1, created[1].Activations);
        });

        [Fact]
        public void ChangingTheSetting_WhileAnotherViewIsShown_WaitsForActivation() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            await using var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            await view.DeactivateViewAsync(new AppViewItem.DeactivateViewAsyncArgs());

            SetNative(true);
            await DrainAsync();
            Assert.Single(created);

            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            Assert.Equal(GsDashboardKind.Native, created.Last().Kind);
        });

        [Fact]
        public void ReturningToADisposedDashboard_RebuildsIt() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            await using var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            await view.DeactivateViewAsync(new AppViewItem.DeactivateViewAsyncArgs());

            // What MySidebarView does to itself on Unloaded.
            created[0].Dispose();
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());

            Assert.Equal(2, created.Count);
            Assert.Same(created[1], view.View);
            Assert.Equal(1, created[1].Activations);

            // A usable one is kept.
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            Assert.Equal(2, created.Count);
        });

        [Fact]
        public void OptingOut_ReplacesAnOpenNativeDashboard() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            SetNative(true);
            var created = new List<FakeContent>();
            await using var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());

            await Task.Run(GsDataManager.PerformOptOut);
            await DrainAsync();

            Assert.Equal(GsDashboardKind.OptedOut, created.Last().Kind);
        });

        [Fact]
        public void DisposedView_IgnoresLaterChanges() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            await view.DisposeAsync();

            SetNative(true);
            await DrainAsync();

            Assert.True(Assert.Single(created).IsDisposed);
        });

        /// <summary>Answers by path, without the query. Anything else is a 404.</summary>
        private sealed class FakeHub : IGsHubClient {
            public Dictionary<string, string> Answers { get; } = [];
            public List<(string request, string body)> Requests { get; } = [];
            public Func<string, Task<HubResponse>?>? Override { get; set; }
            public List<string> Events { get; } = [];

            public Task<HubResponse> SendAsync(HttpMethod method, string path, object? body = null, CancellationToken cancellationToken = default) {
                Requests.Add(($"{method} {path}", body == null ? string.Empty : JsonSerializer.Serialize(body)));
                return Override?.Invoke(path) ?? Task.FromResult(Answers.TryGetValue(path.Split('?')[0], out var json)
                    ? new HubResponse(200, JsonDocument.Parse(json).RootElement)
                    : new HubResponse(404, default));
            }

            public async IAsyncEnumerable<JsonElement> StreamAsync(string path, object body, [EnumeratorCancellation] CancellationToken cancellationToken = default) {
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
             "completionStats":{"completionTiers":{"beaten":2},"topAlmostDone":[{"gameTitle":"Hades","gameId":8,"completionPct":91,"mainStoryHours":20}]},
             "imageAssets":{"8":{"vertical_poster":{"imageUrl":"https://img.example/8.jpg","source":"x"}}}}
            """;

        private static FakeHub Hub() => new() {
            Answers = {
                ["hub/stats"] = StatsJson,
                ["hub/library-sources"] = """{"sources":[{"source":"steam","gameCount":2},{"source":"gog","gameCount":1}]}""",
                ["hub/play-next"] = """{"suggestions":[{"gameId":7,"gameTitle":"Portal","reasons":["Short"],"mainStoryHours":3,"playtimeHours":0}]}""",
                ["hub/sessions"] = """{"sessions":[{"id":"1","gameTitle":"Hades","platform":"steam","startedAt":"2026-03-20T10:00:00Z","duration":null,"isActive":true}],"pagination":{"total":1}}""",
                ["hub/timeline"] = """
                    {"events":[{"type":"session","timestamp":"2026-03-20T10:00:00Z","platform":"steam","game":{"title":"Hades","gameId":"8"},"metadata":{"sessionDuration":3600}},
                     {"type":"achievement_unlocked","timestamp":"2026-03-20T10:00:00Z","platform":"steam","game":{"title":"Hades","gameId":"8"},"metadata":{"achievementName":"Escape","iconUrl":null}},
                     {"type":"something_new","game":{"title":"Odd"}}],"pagination":{"total":120,"offset":0,"limit":50,"hasMore":true}}
                    """,
                ["library"] = """
                    {"games":[{"id":"1","gameId":8,"imageGameId":8,"title":"Hades","totalPlaytime":7200,"isFavorite":true,"isHidden":false,"completionStatus":"in_progress",
                      "achievementsUnlocked":3,"achievementsTotal":10,"platformOwnership":[{"source":"playnite","subSource":"gog"},{"source":"steam","subSource":null}]},
                     {"id":"unmapped:steam:1","gameId":null,"imageGameId":null,"title":"Obscure","totalPlaytime":0,"platformOwnership":[]}],
                     "pagination":{"total":948,"offset":0,"limit":50,"hasMore":true},
                     "imageAssets":{"8":{"vertical_poster":{"imageUrl":"https://img.example/8.jpg","source":"x"}}}}
                    """,
                ["hub/lists"] = """{"lists":[{"slug":"backlog","name":"Backlog","isSmart":true,"itemCount":1},{"slug":"wishlist","name":"Wishlist","isSmart":false,"itemCount":2}]}""",
                ["hub/lists/backlog"] = """{"list":{"isSmart":true,"total":1,"items":[{"gameId":7,"title":"Portal","note":null,"playtimeSec":0}]}}""",
                ["hub/lists/wishlist"] = """{"list":{"isSmart":false,"total":1,"items":[{"gameId":9,"title":"Celeste","note":"Sale"}]}}""",
                ["hub/achievements"] = """
                    {"summary":{"totalUnlocked":12,"completionRate":40,"ultraRareCount":1},"view":"list",
                     "achievements":[{"id":"1","name":"Escape","gameName":"Hades","description":null,"rarity":"ultra_rare","globalPercentage":0.4,"unlockDate":"2026-03-20T10:00:00Z","iconUrl":null}],
                     "games":[{"gameName":"Hades","gameId":8,"platform":"steam","unlocked":3,"total":10,"completionPct":30}],
                     "tiers":[{"rarity":"rare","count":4}],"months":[{"month":"2026-03","count":4,"rarestName":"Escape"}],"pagination":{"total":1}}
                    """,
                ["hub/ai-recommendations"] = """{"success":true,"data":{"profile_summary":"You like **roguelikes**.","recommendations":[{"title":"Dead Cells","reasoning":"Fast.","game_db_id":"55"},{"title":"Unknown","reasoning":""}]}}""",
                ["hub/dossier/latest"] = "null",
                ["hub/ai-roast-v2"] = """{"success":true,"data":{"generatedAt":"2026-03-20T10:00:00Z","findings":[{"finding":"One more run?","related_game_ids":[8]}]}}""",
                ["hub/wrapped"] = """
                    {"year":2026,"data":{"totalPlaytimeHours":10.5,"uniqueGamesPlayed":2,"topGames":[{"title":"Hades","playtimeHours":8}],
                     "monthlyPlaytime":[{"month":1,"playtimeHours":2},{"month":13,"playtimeHours":9}],"gamingPersonality":"Explorer"},"aiNarrative":null}
                    """,
                ["hub/atlas/places"] = """{"real":[{"countryName":"Greece","totalPlaytimeSec":7200}],"fictional":[],"pendingEnrichmentCount":2}""",
                ["hub/atlas/periods"] = """{"periods":[{"eraLabel":"Antiquity","totalPlaytimeSec":7200}],"pendingEnrichmentCount":0}""",
                ["hub/social"] = """{"servers":{"items":[{"name":"Guild","joinedAt":null}]},"linkedAccounts":{"items":[{"connectionType":"steam","connectionName":"me"}]}}""",
                ["hub/social/friend-games"] = """{"friends":[{"displayName":"Ana","sharedGames":4,"topGames":[{"title":"Hades","playtimeHours":null}]}],"games":[{"title":"Hades","friendNames":["Ana"],"avgPlaytimeHours":2}]}""",
                ["hub/social/leaderboard"] = """{"entries":[{"displayName":"me","totalPlaytimeSec":7200,"isCurrentUser":true}]}"""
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
            new(hub, web ?? (_ => new FakeContent()), () => { }, () => { });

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
            var opened = new List<string>();
            var view = NativeView(Hub(), tab => {
                opened.Add(tab);
                return new FakeContent();
            });

            await view.OnActivatedAsync();
            foreach (var page in GsHubPages.Create()) {
                view.Navigate(page.Id);
                await DrainAsync();
                await RenderAsync(view);
                Assert.Equal(page.Title, view.PageTitle.Text);
                Assert.Equal(Visibility.Collapsed, view.MessageText.Visibility);
                Assert.Equal(page.Load != null, view.DataContext is HubContent { Blocks.Count: > 0 });
            }

            // The web hub's tabs, in its order. A tab added there needs a page here.
            Assert.Equal(
                ["home", "universe", "timeline", "wrapped", "dossier", "roast", "chat", "recommendations", "library", "lists", "achievements", "stats", "atlas", "social", "settings"],
                GsHubPages.Create().Select(p => p.Id));
            Assert.Equal(["universe", "settings"], opened);
        });

        [Fact]
        public void Pages_SurviveEmptyAnswers() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = new FakeHub { Override = _ => Task.FromResult(new HubResponse(200, JsonDocument.Parse("{}").RootElement)) };
            foreach (var page in GsHubPages.Create().Where(p => p.Load != null)) {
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
            Assert.Equal(LocId.native_dashboard_failed, view.MessageText.Text);

            view.Navigate("library");
            await DrainAsync();
            Assert.Null(view.DataContext);
            Assert.Equal(LocId.native_dashboard_failed, view.MessageText.Text);
        });

        [Fact]
        public void SlowPage_DoesNotReplaceTheOneOpenedAfterIt() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var slow = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path.StartsWith("hub/stats") ? slow.Task : null;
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
        public async Task Home_ShowsTheServersFigures() {
            var content = await LoadAsync(Hub(), "home");

            Assert.Equal(["2", "3", "2", "41", "5", "0"], content.Blocks.OfType<HubTiles>().Single().Tiles.Select(t => t.Value.StartsWith("native") ? "2" : t.Value));
            var lists = content.Blocks.OfType<HubBarGroup>().Single().Lists;
            Assert.Equal(["Hades", "Portal"], lists[0].Bars.Select(b => b.Name));
            Assert.Equal([1, 0.5], lists[0].Bars.Select(b => b.Share));
            Assert.Equal(["GOG", "Steam"], lists[2].Bars.Select(b => b.Name));
            Assert.Equal(["Hades", "Portal"], Rows(content).Select(r => r.Title));
        }

        [Fact]
        public async Task DailyChart_UsesUtcDays() {
            var hub = Hub();
            var today = DateTime.UtcNow.Date;
            hub.Answers["hub/stats"] = $$"""
                {"playtimeByDate":[{"date":"{{today:yyyy-MM-dd}}","playtime":3600},{"date":"{{today.AddDays(-13):yyyy-MM-dd}}","playtime":1800},{"date":"{{today.AddDays(-14):yyyy-MM-dd}}","playtime":9000}]}
                """;

            var columns = (await LoadAsync(hub, "home")).Blocks.OfType<HubChart>().Single().Columns;

            Assert.Equal(14, columns.Count);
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
            Assert.StartsWith("GOG, Steam", rows[0].Detail);
            Assert.Null(rows[1].Actions);

            Assert.Equal(LocId.hub_error_change_failed, await rows[0].Actions![0].Run(CancellationToken.None));
            Assert.Equal(("PATCH hub/library/8/favorite", "{\"isFavorite\":false}"), hub.Requests[^1]);
            await rows[0].Actions![1].Run(CancellationToken.None);
            Assert.Equal(("PATCH hub/library/8/hidden", "{\"isHidden\":true}"), hub.Requests[^1]);
        }

        [Fact]
        public async Task Lists_CompleteSmartOnesAndRemoveFromOthers() {
            var hub = Hub();
            hub.Override = path => path.Contains("/items/") || path.EndsWith("/complete") ? Task.FromResult(new HubResponse(200, default)) : null;

            Assert.Null(await Rows(await LoadAsync(hub, "lists"))[0].Actions![0].Run(CancellationToken.None));
            Assert.Equal(("PATCH hub/lists/backlog/7/complete", "{\"status\":\"completed\"}"), hub.Requests[^1]);

            Assert.Null(await Rows(await LoadAsync(hub, "lists", Query("list", "wishlist")))[0].Actions![0].Run(CancellationToken.None));
            Assert.Equal("DELETE hub/lists/wishlist/items/9", hub.Requests[^1].request);

            // Deleted on the web since it was selected.
            Assert.Equal("backlog", (await LoadAsync(hub, "lists", Query("list", "gone"))).Filters[0].Selected);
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
                    "hub/dossier/generate" => """{"generating":true,"startedAt":"2026-03-20T10:00:00Z"}""",
                    _ when path.Contains("generationStartedAt") => ++polls < 2
                        ? """{"dossier":"old","generatedAt":"2026-03-01T00:00:00Z"}"""
                        : """{"dossier":"new","generatedAt":"2026-03-20T10:01:00Z"}""",
                    _ => null
                };
                return json == null ? null : Task.FromResult(new HubResponse(200, JsonDocument.Parse(json).RootElement));
            };
            var generate = (await LoadAsync(hub, "dossier")).Blocks.OfType<HubButtons>().Single().Actions[0];

            var interval = GsHubPages.PollInterval;
            GsHubPages.PollInterval = TimeSpan.Zero;
            try {
                Assert.Null(await generate.Run(CancellationToken.None));
                Assert.Equal(2, polls);

                hub.Override = _ => Task.FromResult(new HubResponse(403, JsonDocument.Parse("""{"error":"ai_consent_required"}""").RootElement));
                Assert.Equal(LocId.hub_error_ai_consent, await generate.Run(CancellationToken.None));
            }
            finally {
                GsHubPages.PollInterval = interval;
            }
        }

        [Fact]
        public void OpeningAnAiPage_NeverStartsAGeneration() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            foreach (var page in new[] { "dossier", "roast", "recommendations" }) {
                await LoadAsync(hub, page);
            }

            Assert.DoesNotContain(hub.Requests, r => r.request.Contains("generate"));
            Assert.All(hub.Requests.Where(r => r.request.StartsWith("POST")), r => Assert.Contains("\"cacheOnly\":true", r.body));
        });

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
            Assert.Equal(LocId.hub_chat_failed, view.MessageText.Text);
        });

        [Theory]
        [InlineData(0, LocId.native_dashboard_minutes)]
        [InlineData(30, LocId.native_dashboard_under_a_minute)]
        [InlineData(300, LocId.native_dashboard_minutes)]
        [InlineData(3600, LocId.native_dashboard_hours)]
        [InlineData(5400, LocId.native_dashboard_hours_minutes)]
        [InlineData(360060, LocId.native_dashboard_hours)]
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
