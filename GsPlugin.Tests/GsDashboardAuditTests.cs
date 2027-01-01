#nullable enable annotations
using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>What the native dashboard says on an unlinked PC, without playtime and about games it cannot place.</summary>
    public partial class GsDashboardTests {
        private static async Task<HubRow> FindForWishlistAsync(FakeHub hub, HubQuery query) {
            hub.Answers["/api/games/search"] = """{"suggestions":[{"id":"9","slug":"celeste","title":"Celeste","releaseYear":2018}]}""";
            await FollowAsync(hub, query, await OpenListAsync(hub, "Wishlist", query), nameof(Loc.hub_lists_add_game));
            query.Current.Search = "cel";
            return Assert.Single(Rows(await query.Current.Load!(hub, query.Current, CancellationToken.None)));
        }

        [Fact]
        public async Task AddingToAList_ThatIsNotFound_AsksToLinkOnlyAnUnlinkedPc() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var add = (await FindForWishlistAsync(Hub(), new HubQuery())).Actions!.Single();
            Assert.Equal(nameof(Loc.hub_lists_link_first), await add.Run(CancellationToken.None));

            GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone");
            Assert.Equal(nameof(Loc.hub_error_change_gone), await add.Run(CancellationToken.None));
        }

        [Theory]
        [InlineData(401, nameof(Loc.hub_error_not_available))]
        [InlineData(403, nameof(Loc.hub_error_not_available))]
        [InlineData(404, nameof(Loc.hub_error_change_gone))]
        [InlineData(429, nameof(Loc.hub_error_rate_limited))]
        [InlineData(500, nameof(Loc.hub_error_change_failed))]
        public void ARefusedChange_SaysWhatHelps(int status, string expected) =>
            Assert.Equal(expected, GsHubPages.DescribeRefusal(new HubResponse(status, default)));

        [Fact]
        public async Task GamesToAdd_HaveACoverAndOpen_AboveTheSearch() {
            var hub = Hub();
            var query = new HubQuery();
            var row = await FindForWishlistAsync(hub, query);
            Assert.True(row.NeedsCover);
            Assert.Equal(9, row.Open!.GameId);

            var search = query.Current;
            await row.Open.Run(CancellationToken.None);
            Assert.Equal("Celeste", query.Current.Title);
            query.Current.Close();
            Assert.Same(search, query.Current);
        }

        [Theory]
        [InlineData("2026-01-01T00:00:00Z", false)]
        [InlineData("2026-01-02T00:00:00Z", true)]
        public void AnOwnListChange_IsNoNews_ButHidesNoOther(string before, bool hasNews) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            void SetNews(string current) => hub.Answers["hub/tab-activity"] =
                """{"seen":{"lists":{"featureVersion":1,"content":{"lists":"2026-01-01T00:00:00Z"}}},"current":{"lists":"NOW"}}""".Replace("NOW", current);
            SetNews(before);
            hub.Answers["hub/lists/wishlist/items"] = "{}";
            hub.Answers["/api/games/search"] = """{"suggestions":[{"id":"9","title":"Celeste"}]}""";
            var view = NativeView(hub);
            HubContent Shown() => Assert.IsType<HubContent>(view.DataContext);
            await view.OnActivatedAsync();
            view.Navigate("lists");
            await DrainAsync();
            await view.RunActionAsync(Rows(Shown()).Single(r => r.Title == "Wishlist").Open!);
            await view.RunActionAsync(Shown().Blocks.OfType<HubButtons>().Single().Actions[0]);
            view.Query.Search = "cel";
            await view.ShowPageAsync();
            await view.RunActionAsync(Rows(Shown()).Single().Actions![0]);
            Assert.Contains(hub.Requests, r => r.request == "POST hub/lists/wishlist/items");
            view.Navigate("home");
            await DrainAsync();

            hub.Requests.Clear();
            SetNews("2026-01-03T00:00:00Z");
            await view.RefreshStatusAsync();
            Assert.Equal(hasNews, view.Navigation.Items.Cast<HubPage>().Single(p => p.Id == "lists").HasNews);
            var visit = ("PUT hub/tab-activity", """{"tab":"lists","featureVersion":1,"content":{"lists":"2026-01-03T00:00:00Z"}}""");
            Assert.Equal(!hasNews, hub.Requests.Contains(visit));

            // Only that one change counts as seen.
            hub.Requests.Clear();
            SetNews("2026-01-04T00:00:00Z");
            await view.RefreshStatusAsync();
            Assert.True(view.Navigation.Items.Cast<HubPage>().Single(p => p.Id == "lists").HasNews);
            Assert.DoesNotContain(hub.Requests, r => r.request.StartsWith("PUT"));
        });

        [Fact]
        public void AnOwnListChange_StaysNoNews_WhenRecordingItFailsOrTakesLong() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            string Activity(string seen, string current) =>
                """{"seen":{"lists":{"featureVersion":1,"content":{"lists":"SEEN"}}},"current":{"lists":"NOW"}}""".Replace("SEEN", seen).Replace("NOW", current);
            hub.Answers["hub/tab-activity"] = Activity("2026-01-01T00:00:00Z", "2026-01-01T00:00:00Z");
            hub.Answers["hub/lists/wishlist/items"] = "{}";
            hub.Answers["/api/games/search"] = """{"suggestions":[{"id":"9","title":"Celeste"}]}""";
            var view = NativeView(hub);
            HubContent Shown() => Assert.IsType<HubContent>(view.DataContext);
            bool HasNews() => view.Navigation.Items.Cast<HubPage>().Single(p => p.Id == "lists").HasNews;
            int Visits() => hub.Requests.Count(r => r.request == "PUT hub/tab-activity");
            await view.OnActivatedAsync();
            view.Navigate("lists");
            await DrainAsync();
            await view.RunActionAsync(Rows(Shown()).Single(r => r.Title == "Wishlist").Open!);
            await view.RunActionAsync(Shown().Blocks.OfType<HubButtons>().Single().Actions[0]);
            view.Query.Search = "cel";
            await view.ShowPageAsync();
            var add = Rows(Shown()).Single().Actions![0];
            await add.Run(CancellationToken.None);
            view.Navigate("home");
            await DrainAsync();

            // The first PUT fails, and the second one is still running when the next game is added.
            var visit = new TaskCompletionSource<HubResponse>();
            hub.Requests.Clear();
            hub.Override = path => path != "hub/tab-activity" || hub.Requests[^1].request.StartsWith("GET") ? null
                : Visits() == 1 ? Task.FromResult(new HubResponse(500, default)) : visit.Task;
            hub.Answers["hub/tab-activity"] = Activity("2026-01-01T00:00:00Z", "2026-01-03T00:00:00Z");
            await view.RefreshStatusAsync();
            Assert.Equal((1, false), (Visits(), HasNews()));
            await view.RefreshStatusAsync();
            Assert.Equal((2, false), (Visits(), HasNews()));
            await add.Run(CancellationToken.None);
            visit.SetResult(new HubResponse(200, JsonDocument.Parse(Activity("2026-01-03T00:00:00Z", "2026-01-03T00:00:00Z")).RootElement));
            await DrainAsync();

            hub.Override = null;
            hub.Answers["hub/tab-activity"] = Activity("2026-01-03T00:00:00Z", "2026-01-04T00:00:00Z");
            await view.RefreshStatusAsync();
            await DrainAsync();
            Assert.Equal((3, false), (Visits(), HasNews()));

            // All of it is recorded now, so the next news is from elsewhere.
            hub.Answers["hub/tab-activity"] = Activity("2026-01-04T00:00:00Z", "2026-01-05T00:00:00Z");
            await view.RefreshStatusAsync();
            Assert.Equal((3, true), (Visits(), HasNews()));
        });

        [Fact]
        public void ALateAnswer_DoesNotReplaceNewerChatData() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            await DrainAsync();
            var late = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path.StartsWith("hub/stats") ? late.Task : null;
            await view.LoadChatStartAsync();
            hub.Override = null;
            hub.Answers["hub/stats"] = """{"summary":{"totalPlaytime":0,"totalAchievementsUnlocked":0}}""";
            await view.LoadChatStartAsync();
            await DrainAsync();
            view.MorePromptsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var fitting = GsHubPages.ChatPrompts(new GsHubPages.ChatData(false, false)).SelectMany(p => p).ToList();
            Assert.Equal(fitting, view.ChatPrompts.Items.Cast<string>());

            late.SetResult(new HubResponse(500, default));
            await DrainAsync();
            Assert.Equal(fitting, view.ChatPrompts.Items.Cast<string>());
        });

        [Theory]
        [InlineData("null")]
        [InlineData("0")]
        public async Task Home_InventsNoPersona_WithoutPlaytime(string playtime) {
            var hub = Hub();
            hub.Answers["hub/stats"] = """{"summary":{"totalGames":18,"totalPlaytime":PLAYTIME,"currentStreak":6}}""".Replace("PLAYTIME", playtime);
            var texts = (await LoadAsync(hub, "home")).Blocks.OfType<HubText>().ToList();
            Assert.Equal([nameof(Loc.hub_home_no_playtime), nameof(Loc.native_dashboard_scope)], texts.Select(t => t.Text));
            Assert.All(texts, t => Assert.Null(t.Title));
        }

        [Fact]
        public void Bars_DrawNothingForZero() {
            Assert.Equal(0, new HubBar("a", "0", 0).MinFilled);
            Assert.Equal(6, new HubBar("a", "1", 0.001).MinFilled);
        }

        [Fact]
        public void AnUnlinkedPc_IsOfferedTheLinkOncePerPage() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["hub/social"] = "{}";
            hub.Answers["hub/social/friend-games"] = "{}";
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            foreach (var (page, section) in new[] { ("social", ""), ("settings", ""), ("settings", "profile"), ("settings", "ai") }) {
                view.Navigate(page);
                view.Query.Set("section", section);
                await view.ShowPageAsync();
                var blocks = Assert.IsType<HubContent>(view.DataContext).Blocks;
                Assert.NotEmpty(blocks);
                var actions = blocks.OfType<HubStart>().SelectMany(b => b.Actions)
                    .Concat(blocks.OfType<HubButtons>().SelectMany(b => b.Actions))
                    .Concat(blocks.OfType<HubRows>().SelectMany(b => b.Rows).SelectMany(r => r.Actions ?? []));
                Assert.DoesNotContain(actions, a => a.Label == nameof(Loc.hub_link_open));
                Assert.Equal((Visibility.Collapsed, Visibility.Visible), (view.LinkBanner.Visibility, view.LinkButton.Visibility));
            }
        });

        [Fact]
        public void WithoutLinks_KeepsEverythingElse() {
            var other = new HubAction("Other", _ => Task.FromResult<string?>(null));
            var link = other with { Label = nameof(Loc.hub_link_open) };
            var untouched = new HubRows(null, [new HubRow("a", Actions: [other])], string.Empty);
            var blocks = new HubContent {
                Blocks = {
                    new HubButtons([link]), new HubButtons([link, other]), untouched,
                    new HubPanels([new HubRows("Title", [new HubRow("b", Actions: [link, other]), new HubRow("c")], "Empty")])
                }
            }.WithoutLinks().Blocks;

            Assert.Equal(3, blocks.Count);
            Assert.Same(other, Assert.Single(Assert.IsType<HubButtons>(blocks[0]).Actions));
            Assert.Same(untouched, blocks[1]);
            var rows = Assert.IsType<HubRows>(Assert.Single(Assert.IsType<HubPanels>(blocks[2]).Items));
            Assert.Equal(("Title", "Empty"), (rows.Title, rows.EmptyText));
            Assert.Equal([other], rows.Rows[0].Actions!);
        }

        [Theory]
        [InlineData("""[{"name":"steam","gameCount":8},{"name":"gog","gameCount":4}]""", 1)]
        [InlineData("[]", 1)]
        [InlineData("""[{"name":"steam","gameCount":12},{"name":"gog","gameCount":6}]""", 0)]
        [InlineData("""[{"name":"steam","gameCount":12},{"name":"gog","gameCount":9}]""", 0)]
        [InlineData("""[{"name":"steam"}]""", 0)]
        [InlineData("null", 0)]
        public async Task GamesTheChartsLeaveOut_AreMentionedOnce(string platforms, int notes) {
            var hub = Hub();
            hub.Answers["hub/stats"] = """{"summary":{"totalGames":18,"totalPlaytime":0},"platforms":PLATFORMS}""".Replace("PLATFORMS", platforms);
            async Task<int> CountAsync(string page, string key, string value) =>
                (await LoadAsync(hub, page, Query(key, value))).Blocks.OfType<HubText>().Count(t => t.Text == nameof(Loc.hub_games_unidentified));

            Assert.Equal(notes, await CountAsync("home", "measure", "games"));
            Assert.Equal(notes, await CountAsync("stats", "view", "overview"));
            Assert.Equal(notes, await CountAsync("stats", "view", "tables"));
            Assert.Equal(0, await CountAsync("stats", "period", "30d"));
            Assert.Equal(0, await CountAsync("home", "source", "steam"));
        }

        [Fact]
        public async Task Stats_ShowAllTilesInOneGrid() {
            var tiles = Assert.Single((await LoadAsync(Hub(), "stats")).Blocks.OfType<HubTiles>()).Tiles;
            Assert.Equal(nameof(Loc.native_dashboard_total_playtime), tiles[0].Label);
            Assert.Contains(tiles, t => t.Label == nameof(Loc.hub_stats_longest_streak));
        }

        [Fact]
        public async Task AFigure_ShowsTheAccountsBehindIt_AndCopiesAQuestion() {
            var hub = Hub();
            var query = Query("source", "steam");
            var tile = (await LoadAsync(hub, "stats", query)).Blocks.OfType<HubTiles>().First().Tiles[0];
            var content = await RunAsync(hub, query, tile.Info!);
            var account = Assert.Single(Rows(content));
            Assert.Equal("me", account.Title);
            Assert.Null(account.Actions);

            var form = content.Blocks.OfType<HubForm>().Single();
            Assert.Equal(nameof(Loc.hub_metric_report_empty), await form.Submit.Run(CancellationToken.None));
            form.Fields[0].Text = "Too low";
            var copied = await CopyAsync(form.Submit);
            Assert.Contains(tile.Value, copied);
            Assert.EndsWith("Too low", copied);
        }

        [Theory]
        [InlineData("all_time", nameof(Loc.hub_metric_played), nameof(Loc.hub_metric_played_period))]
        [InlineData("30d", nameof(Loc.hub_metric_played_period), nameof(Loc.hub_metric_played))]
        public async Task AFigure_IsExplainedForTheSelectedPeriod(string period, string expected, string other) {
            var hub = Hub();
            var query = Query("period", period);
            var tiles = (await LoadAsync(hub, "stats", query)).Blocks.OfType<HubTiles>().First().Tiles;
            var content = await RunAsync(hub, query, tiles.Single(t => t.Label == nameof(Loc.native_dashboard_games_played)).Info!);
            var paragraphs = content.Blocks.OfType<HubText>().First().Text.Split('\n');
            Assert.Contains(expected, paragraphs);
            Assert.DoesNotContain(other, paragraphs);

            content = await RunAsync(hub, query, tiles.Single(t => t.Label == nameof(Loc.native_dashboard_streak)).Info!);
            Assert.Equal(period != "all_time", content.Blocks.OfType<HubText>().First().Text.Split('\n').Contains(nameof(Loc.hub_metric_all_time)));
            var form = content.Blocks.OfType<HubForm>().Single();
            form.Fields[0].Text = "Why?";
            Assert.Contains($"Period: {period}", await CopyAsync(form.Submit));
        }

        [Fact]
        public async Task AFigure_IsStillExplained_WhenTheAccountsFail() {
            var hub = Hub();
            var query = new HubQuery();
            var tile = (await LoadAsync(hub, "home", query)).Blocks.OfType<HubTiles>().First().Tiles[0];
            hub.Answers.Remove("/api/accounts/connected");
            var content = await RunAsync(hub, query, tile.Info!);
            Assert.Empty(Rows(content));
            Assert.Contains(content.Blocks.OfType<HubText>(), t => t.Text.Contains(nameof(Loc.hub_metric_lifetime)));
        }

        [Fact]
        public void LastSync_IsWordedLikeTheOtherTimes() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            using var language = PlayniteLanguage.Use("en_US");
            GsDataManager.MutateAndSave(d => {
                d.LastSyncAt = DateTime.UtcNow.AddMinutes(-7.5);
                d.LastSyncGameCount = 18;
            });
            var view = NativeView(Hub());
            await view.OnActivatedAsync();
            Assert.Equal("Last synced: 18 games · 7 min ago", view.SyncStatusText.Text);
        });
    }
}
