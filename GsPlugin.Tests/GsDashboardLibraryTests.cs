#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>The Library and Game pages.</summary>
    public partial class GsDashboardTests {
        private static async Task<HubContent> FollowAsync(FakeHub hub, HubQuery query, HubContent content, string label) {
            await content.Blocks.OfType<HubButtons>().SelectMany(b => b.Actions).Single(a => a.Label == label).Run(CancellationToken.None);
            return await query.Current.Load!(hub, query.Current, CancellationToken.None);
        }

        [Fact]
        public async Task LibraryFilters_AreCheckedAndSent() {
            var hub = Hub();
            var query = new HubQuery();
            var form = (await FollowAsync(hub, query, await LoadAsync(hub, "library", query), nameof(Loc.hub_filters))).Blocks.OfType<HubForm>().Single();
            form.Fields[0].Text = "RPG";
            form.Fields[1].Text = "0";
            Assert.Equal(nameof(Loc.hub_filters_invalid), await form.Submit.Run(CancellationToken.None));
            form.Fields[1].Text = "20";
            form.Fields[2].Text = "30";
            form.Fields[3].Text = "1";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.False(query.Current.IsDetail);

            var content = await LoadAsync(hub, "library", query);
            Assert.Contains("genre=RPG&maxHours=20&inactiveDays=30&streamingService=geforce_now&streamingCountry=US", hub.Requests.Last(r => r.request.StartsWith("GET library?", StringComparison.Ordinal)).request);
            await (await FollowAsync(hub, query, content, nameof(Loc.hub_filters_active))).Blocks.OfType<HubButtons>().Single().Actions[0].Run(CancellationToken.None);
            Assert.Empty(query.Get("genre"));
        }

        [Theory]
        [InlineData("merged", false, "")]
        [InlineData("separate", false, "platformMergeMode=separate&")]
        [InlineData("direct-only", false, "platformMergeMode=direct-only&")]
        [InlineData("merged", true, "cardPerCopy=true&")]
        [InlineData("direct-only", true, "platformMergeMode=direct-only&cardPerCopy=true&")]
        public async Task StoreDisplay_AsksForTheChosenCards_AndShowsThem(string display, bool perStore, string asked) {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["library"] = """
                {"games":[{"gameId":8,"title":"Hades","totalPlaytime":9000,"platformOwnership":[{"source":"steam"},{"source":"playnite","subSource":"gog"}],
                 "cards":[{"totalPlaytime":3600,"platformOwnership":[{"source":"steam"}]},{"totalPlaytime":5400,"platformOwnership":[{"source":"playnite","subSource":"gog"}]}]}],
                 "pagination":{"total":1}}
                """;
            var query = new HubQuery();
            try {
                // The table sorts by the figures, so it has them as they are.
                query.Set("layout", "table");
                if (display != "merged") {
                    var modes = await FollowAsync(hub, query, await LoadAsync(hub, "library", query), nameof(Loc.hub_stores));
                    var name = display == "separate" ? nameof(Loc.hub_stores_separate) : nameof(Loc.hub_stores_direct);
                    Assert.Null(await ActionOf(Rows(modes).Single(r => r.Title == name), nameof(Loc.hub_rate_choose)).Run(CancellationToken.None));
                    query.Current.Close();
                }

                if (perStore) {
                    var modes = await FollowAsync(hub, query, await LoadAsync(hub, "library", query), nameof(Loc.hub_stores));
                    Assert.Null(await ActionOf(Rows(modes).Single(r => r.Title == nameof(Loc.hub_stores_each)), nameof(Loc.hub_turn_on)).Run(CancellationToken.None));
                    query.Current.Close();
                }

                var lines = (await LoadAsync(hub, "library", query)).Blocks.OfType<HubTable>().Single().Lines;
                Assert.Equal([3600.0, 5400], lines.Select(l => l.Cells[^1].Order));
                Assert.All(lines, l => Assert.Equal("Hades", l.Cells[0].Text));
                Assert.NotEqual(lines[0].Cells[1].Text, lines[1].Cells[1].Text);
                var request = hub.Requests.Last(r => r.request.StartsWith("GET library?", StringComparison.Ordinal)).request;
                Assert.Contains($"filter=all&{asked}limit=50", request);

                // Changes are for the game, so it can be selected only once.
                query.Pick("select", "1");
                Assert.Single(Rows(await LoadAsync(hub, "library", query)));
                Assert.DoesNotContain("cardPerCopy", hub.Requests.Last(r => r.request.StartsWith("GET library?", StringComparison.Ordinal)).request);
            }
            finally {
                GsDataManager.MutateAndSave(d => {
                    d.LibraryStoreDisplay = null;
                    d.LibraryCardPerStore = false;
                });
            }
        }

        [Fact]
        public async Task Timeline_ShowsMatches_OnlyForSessionsThatHaveOne() {
            var hub = Hub();
            Assert.All(Rows(await LoadAsync(hub, "timeline")), r => Assert.False(r.CanExpand || r.Badges.Count > 0));

            const string Won = """{"type":"session","timestamp":"2026-03-20T12:10:00Z","platform":"overwolf","game":{"title":"Arena","gameId":"9"},"metadata":{"sessionDuration":1800,"gepEnriched":true,"matchData":{"kills":7,"deaths":2,"map":"Harbor","outcome":"Victory","is_ranked":true}}}""";
            const string Lost = """{"type":"session","timestamp":"2026-03-20T12:05:00Z","platform":"overwolf","game":{"title":"Arena","gameId":"9"},"metadata":{"gepEnriched":true,"matchData":{"kills":3,"deaths":0,"outcome":"surrender","rounds_played":null}}}""";
            hub.Answers["home/timeline"] = $$$"""{"events":[{{{Won}}}],"pagination":{"total":1}}""";
            var one = Assert.Single(Rows(await LoadAsync(hub, "timeline")));
            Assert.Equal(["7 / 2 / 0", nameof(Loc.hub_match_victory), "Harbor"], one.Badges.Select(b => b.Text));
            var facts = (await one.Expand!(CancellationToken.None)).ToDictionary(r => r.Title, r => r.Value);
            Assert.Equal(3.5.ToString("0.00", CultureInfo.CurrentCulture), facts[nameof(Loc.hub_match_ratio)]);
            Assert.Equal(nameof(Loc.hub_match_ranked), facts[nameof(Loc.hub_match_mode)]);
            Assert.DoesNotContain(nameof(Loc.hub_match_rounds), facts.Keys);

            hub.Answers["home/timeline"] = $$$"""{"events":[{{{Won}}},{{{Lost}}}],"pagination":{"total":2}}""";
            var both = Assert.Single(Rows(await LoadAsync(hub, "timeline")));
            Assert.Empty(both.Badges);
            var matches = await both.Expand!(CancellationToken.None);
            Assert.Equal(["7 / 2 / 0", "3 / 0 / 0"], matches.Select(m => m.Badges[0].Text));
            Assert.Equal("Surrender", matches[1].Badges[1].Text);
            Assert.Null(matches[1].Value);
        }

        [Theory]
        [InlineData(0, 0, false)]
        [InlineData(20, 0, false)]
        [InlineData(20, 9, true)]
        public async Task Stats_ShowMatchCoverage_OnlyWithMatches(int sessions, int matches, bool isShown) {
            var hub = Hub();
            hub.Answers["home/stats"] = $$$"""{"summary":{"totalGames":1,"gepTotalSessions":{{{sessions}}},"gepEnrichedSessions":{{{matches}}}},"detectionSources":{"steam":2,"gog":5}}""";
            var tiles = (await LoadAsync(hub, "stats")).Blocks.OfType<HubTiles>().SingleOrDefault(t => t.Title == nameof(Loc.hub_stats_matches));
            Assert.Equal(isShown, tiles != null);
            if (tiles != null) {
                Assert.Equal(HubFormat.Percent(45), tiles.Tiles[0].Value);
                Assert.Equal(["GOG", "Steam"], tiles.Tiles.Skip(1).Select(t => t.Label));
            }
        }

        [Fact]
        public async Task SavedViews_KeepAndRestoreTheFilters() {
            var hub = Hub();
            hub.Answers["planning"] = """{"revision":2,"value":{"version":1,"views":[{"id":"a","name":"Short","criteria":{"filter":"unplayed","sort":"last-played","search":"x","source":"gog","genre":"","maxHours":5.5,"inactiveDays":null,"completionStatus":null,"gameIds":[7,8]}}]}}""";
            hub.Answers["planning/operations"] = "{}";
            var query = Query("genre", "Indie");
            var views = await FollowAsync(hub, query, await LoadAsync(hub, "library", query), nameof(Loc.hub_views));
            var form = views.Blocks.OfType<HubForm>().Single();
            form.Fields[0].Text = "Mine";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Equal(
                """{"type":"view.save","view":{"name":"Mine","criteria":{"filter":"all","sort":"playtime","search":"","source":null,"genre":"Indie","maxHours":null,"inactiveDays":null,"completionStatus":null}}}""",
                Edits(hub).Single());

            var delete = ActionOf(Rows(views).Single(), nameof(Loc.hub_delete));
            Assert.NotNull(delete.Confirm);
            Assert.Null(await delete.Run(CancellationToken.None));
            Assert.Equal("""{"type":"view.remove","id":"a"}""", Edits(hub).Last());

            hub.Override = path => path == "planning/operations" ? Answer(422, """{"limit":20}""") : null;
            Assert.Equal(nameof(Loc.hub_views_full), await form.Submit.Run(CancellationToken.None));
            hub.Override = path => path == "planning/operations" ? Answer(400, "{}") : null;
            Assert.Equal(nameof(Loc.hub_lists_name_missing), await form.Submit.Run(CancellationToken.None));
            hub.Override = null;

            await Rows(views).Single().Actions![0].Run(CancellationToken.None);
            await LoadAsync(hub, "library", query);
            var request = hub.Requests.Last(r => r.request.StartsWith("GET library?", StringComparison.Ordinal)).request;
            Assert.Contains("sort=last_played&sortDir=desc&filter=unplayed&platform=gog&maxHours=5.5&gameIds=7%2C8&search=x", request);
        }

        [Fact]
        public async Task Selection_ChangesOnlyThePickedGames_AndKeepsTheFailedOnes() {
            var hub = Hub();
            var query = new HubQuery();
            query.Pick("select", "1");
            var content = await LoadAsync(hub, "library", query);
            var form = content.Blocks.OfType<HubForm>().Single();
            Assert.Equal(nameof(Loc.hub_select_missing), await form.Submit.Run(CancellationToken.None));

            var row = Assert.Single(Rows(content));
            row.Open!.Local!();
            Assert.True(row.IsSelected);
            hub.Override = path => path.EndsWith("/state", StringComparison.Ordinal) ? Task.FromResult(new HubResponse(500, default)) : null;
            Assert.Equal(nameof(Loc.hub_select_failed), await form.Submit.Run(CancellationToken.None));
            Assert.True(row.IsSelected);

            hub.Override = path => path.EndsWith("/state", StringComparison.Ordinal) ? Task.FromResult(new HubResponse(200, default)) : null;
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Equal(("PATCH game/8/state", """{"isFavorite":true}"""), hub.Requests[^1]);
            Assert.Empty(query.Picked);

            row.Open.Local!();
            query.Set("filter", "unplayed");
            Assert.Empty(query.Picked);
        }

        [Fact]
        public async Task Game_ShowsRatingsRelatedGamesAndOnlyTheKnownLauncher() {
            var hub = Hub();
            hub.Answers["game/8"] = """{"slug":"hades","ratings":{"igdbCritic":93,"gsCommunity":9,"gsRatingCount":2},"similarGames":[{"id":"5","title":"Bastion"}]}""";
            hub.Answers["games/ownership"] = """{"ownedGameIds":[5]}""";
            hub.Answers["games/streaming"] = """{"games":[{"offers":[{"store":"steam","launchUrl":"https://play.geforcenow.com/x"},{"store":"epic","launchUrl":"https://play.geforcenow.com.example/x"}]}]}""";
            var query = new HubQuery();
            await Rows(await LoadAsync(hub, "library", query))[0].Open!.Run(CancellationToken.None);
            var game = await query.Current.Load!(hub, query.Current, CancellationToken.None);

            static IEnumerable<string> Ratings(HubContent page) => page.Blocks.OfType<HubTiles>().Single(t => t.Title == nameof(Loc.hub_game_ratings)).Tiles.Select(t => t.Label);
            Assert.Equal(["IGDB"], Ratings(game));
            Assert.Single(game.Lists.Single(r => r.Title == nameof(Loc.hub_game_similar)).Rows.Single().Badges);
            Assert.Equal([1, 0], game.Lists.Single(r => r.Title == "GeForce NOW").Rows.Select(r => r.Actions?.Count ?? 0));

            hub.Answers["game/8"] = """{"ratings":{"igdbCritic":93,"gsCommunity":9,"gsRatingCount":2,"showGsCommunity":true}}""";
            Assert.Equal(["IGDB", "Game Scrobbler"], Ratings(await query.Current.Load!(hub, query.Current, CancellationToken.None)));
        }
    }
}
