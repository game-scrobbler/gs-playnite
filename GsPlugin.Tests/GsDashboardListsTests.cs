#nullable enable annotations
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>The lists, imports and achievements of the native dashboard.</summary>
    public partial class GsDashboardTests {
        private const string Service = "hub/lists/integrations/";

        /// <summary>Opens a list from the overview, as a click does.</summary>
        private static async Task<HubContent> OpenListAsync(FakeHub hub, string name, HubQuery? query = null) {
            query ??= new HubQuery();
            await Rows(await LoadAsync(hub, "lists", query)).Single(r => r.Title == name).Open!.Run(CancellationToken.None);
            return await query.Current.Load!(hub, query.Current, CancellationToken.None);
        }

        [Fact]
        public async Task SmartList_IsFilteredHere() {
            var hub = Hub();
            hub.Answers["hub/lists/backlog"] = """
                {"list":{"isSmart":true,"sections":{
                    "not_started":[{"gameId":1,"title":"Zelda","section":"not_started","variantCount":2},{"gameId":2,"title":"Abzu","section":"not_started"}],
                    "in_progress":[{"gameId":3,"title":"Zork","section":"in_progress","playtimeSec":60}]}}}
                """;
            var query = new HubQuery();
            Assert.Equal(["Zelda", "Abzu", "Zork"], Rows(await OpenListAsync(hub, "Backlog", query)).Select(r => r.Title));

            var list = query.Current;
            list.Set("filter", "unplayed");
            list.Set("sort", "name");
            Assert.Equal(["Abzu", "Zelda"], Rows(await list.Load!(hub, list, CancellationToken.None)).Select(r => r.Title));

            list.Set("filter", "all");
            list.Search = "zo";
            var found = await list.Load!(hub, list, CancellationToken.None);
            Assert.Equal("Zork", Rows(found).Single().Title);
            Assert.Equal(1, found.Total);
        }

        [Fact]
        public async Task List_OnlyMovesGamesInItsOwnOrder() {
            var hub = Hub();
            hub.Answers["hub/lists/wishlist"] = """{"list":{"total":2,"items":[{"gameId":9,"title":"Celeste"},{"gameId":10,"title":"Hades"}]}}""";
            var query = new HubQuery();
            var rows = Rows(await OpenListAsync(hub, "Wishlist", query));
            Assert.DoesNotContain(rows[0].Actions!, a => a.Label == nameof(Loc.hub_move_up));
            Assert.DoesNotContain(rows[1].Actions!, a => a.Label == nameof(Loc.hub_move_down));
            await rows[0].Actions!.Single(a => a.Label == nameof(Loc.hub_move_down)).Run(CancellationToken.None);
            Assert.Equal(("PATCH hub/lists/wishlist/items/reorder", """{"gameId":9,"direction":"later"}"""), hub.Requests[^1]);

            query.Current.Set("sort", "name");
            rows = Rows(await query.Current.Load!(hub, query.Current, CancellationToken.None));
            Assert.DoesNotContain(rows.SelectMany(r => r.Actions!), a => a.Label == nameof(Loc.hub_move_down));
        }

        [Fact]
        public async Task Services_AreSyncedWithTheChosenOptions() {
            var hub = Hub();
            hub.Answers[Service + "itad/status"] = """{"data":{"configured":true,"connected":true}}""";
            hub.Answers[Service + "itchio/status"] = """{"data":{"configured":true,"connected":false}}""";
            hub.Answers[Service + "itad/sync/preview"] = """{"data":{"previewId":"p","pullAdditions":3,"pushAdditions":1,"pullRemovals":2,"pushRemovals":0,"unmapped":0}}""";
            hub.Answers[Service + "itad/sync/apply"] = """{"data":{"pulled":3,"pushed":1,"removedLocal":2,"removedRemote":0,"unmapped":0}}""";
            var query = new HubQuery();
            var import = await FollowAsync(hub, query, await LoadAsync(hub, "lists", query), nameof(Loc.hub_import));
            Assert.Contains(Rows(import), r => r.Title == nameof(Loc.hub_not_connected));

            var form = import.Blocks.OfType<HubForm>().Single(f => f.Fields.Count == 3);
            form.Fields[1].Text = "on";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Equal((("POST " + Service) + "itad/sync/preview", """{"applyRemoteRemovals":true,"pushLocalRemovals":false}"""), hub.Requests[^1]);

            var preview = await query.Current.Load!(hub, query.Current, CancellationToken.None);
            Assert.Equal(["3", "1", "2", "0", "0"], preview.Blocks.OfType<HubTiles>().Single().Tiles.Select(t => t.Value));
            Assert.Null(await preview.Blocks.OfType<HubButtons>().Single().Actions[0].Run(CancellationToken.None));
            Assert.Equal(nameof(Loc.hub_import_done), query.Current.Title);
        }

        [Fact]
        public async Task DailyUpdates_NeedAConnectedServiceAndCanAlwaysBeTurnedOff() {
            var hub = Hub();
            hub.Answers[Service + "steam/accounts"] = """{"data":{"accounts":[{"id":"a1","name":"me"}]}}""";
            hub.Answers[Service + "automation"] = """{"data":{"schedules":[{"provider":"itad","enabled":true,"listSlug":"wishlist"}]}}""";
            var query = new HubQuery();
            var import = await FollowAsync(hub, query, await LoadAsync(hub, "lists", query), nameof(Loc.hub_import));
            var daily = import.Lists.Single(l => l.Title == nameof(Loc.hub_import_daily)).Rows;
            Assert.Equal(["Steam", "IsThereAnyDeal"], daily.Select(r => r.Title));
            await daily[1].Actions![0].Run(CancellationToken.None);
            Assert.Equal((("PUT " + Service) + "automation/itad", """{"enabled":false}"""), hub.Requests[^1]);

            await daily[0].Actions![0].Run(CancellationToken.None);
            var form = (await query.Current.Load!(hub, query.Current, CancellationToken.None)).Blocks.OfType<HubForm>().Single();
            await form.Submit.Run(CancellationToken.None);
            Assert.Equal(["a1", "wishlist"], new[] { "accountId", "listSlug" }.Select(n => JsonDocument.Parse(hub.Requests[^1].body!).RootElement.GetProperty(n).GetString()));
        }

        [Fact]
        public async Task Achievements_ExpandToTheOnesOfTheirGroup() {
            var hub = Hub();
            var query = Query("source", "steam");
            var games = Rows(await LoadAsync(hub, "achievements", query));
            Assert.Equal(0.3, games[0].Progress);
            Assert.Equal("Escape", (await games[0].Expand!(CancellationToken.None)).Single().Title);
            Assert.Contains("view=list&gameId=8&source=steam", hub.Requests[^1].request);

            query.Set("view", "by_rarity");
            await Rows(await LoadAsync(hub, "achievements", query))[0].Expand!(CancellationToken.None);
            Assert.Contains("rarity=rare&sortBy=rarity", hub.Requests[^1].request);

            hub.Answers["hub/achievements"] = """{"months":[{"month":"2026-03","count":80}],"achievements":[{"name":"Escape"}],"pagination":{"total":80}}""";
            query.Set("view", "timeline");
            var month = await Rows(await LoadAsync(hub, "achievements", query))[0].Expand!(CancellationToken.None);
            Assert.Contains("month=2026-03", hub.Requests[^1].request);
            await month[^1].Actions![0].Run(CancellationToken.None);
            Assert.Equal(80, (await query.Current.Load!(hub, query.Current, CancellationToken.None)).Total);
        }

        [Fact]
        public async Task Achievements_DoNotInventATotal() {
            var hub = Hub();
            hub.Answers["hub/achievements"] = """{"summary":{"totalUnlocked":5,"achievementTotalKnown":false},"games":[{"gameName":"Hades","externalGameId":"x1","unlocked":5,"total":0,"completionPct":0,"totalKnown":false}]}""";
            var content = await LoadAsync(hub, "achievements");
            Assert.Null(content.Blocks.OfType<HubTiles>().Single().Tiles[0].Note);
            var game = Rows(content).Single();
            Assert.Null(game.Value);
            Assert.Null(game.Progress);
            await game.Expand!(CancellationToken.None);
            Assert.Contains("externalGameId=x1", hub.Requests[^1].request);
        }
    }
}
