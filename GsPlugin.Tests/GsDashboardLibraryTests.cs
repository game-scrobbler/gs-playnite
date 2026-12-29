#nullable enable annotations
using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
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

        [Fact]
        public async Task SavedViews_KeepAndRestoreTheFilters() {
            var hub = Hub();
            hub.Answers["hub/workspace"] = """{"revision":2,"value":{"version":1,"views":[{"id":"a","name":"Short","criteria":{"filter":"unplayed","sort":"last-played","search":"x","source":"gog","genre":"","maxHours":5.5,"inactiveDays":null,"completionStatus":null,"gameIds":[7,8]}}]}}""";
            var query = Query("genre", "Indie");
            var views = await FollowAsync(hub, query, await LoadAsync(hub, "library", query), nameof(Loc.hub_views));
            var form = views.Blocks.OfType<HubForm>().Single();
            form.Fields[0].Text = "Mine";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            var saved = JsonDocument.Parse(Saved(hub).Single()).RootElement.GetProperty("value").GetProperty("views")[1].GetProperty("criteria");
            Assert.Equal("Indie", saved.GetProperty("genre").GetString());
            Assert.Equal(JsonValueKind.Null, saved.GetProperty("maxHours").ValueKind);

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
            hub.Override = path => path.EndsWith("user-state", StringComparison.Ordinal) ? Task.FromResult(new HubResponse(500, default)) : null;
            Assert.Equal(nameof(Loc.hub_select_failed), await form.Submit.Run(CancellationToken.None));
            Assert.True(row.IsSelected);

            hub.Override = path => path.EndsWith("user-state", StringComparison.Ordinal) ? Task.FromResult(new HubResponse(200, default)) : null;
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Equal(("PATCH /api/games/by-id/8/user-state", """{"isFavorite":true}"""), hub.Requests[^1]);
            Assert.Empty(query.Picked);

            row.Open.Local!();
            query.Set("filter", "unplayed");
            Assert.Empty(query.Picked);
        }

        [Fact]
        public async Task Game_ShowsRatingsRelatedGamesAndOnlyTheKnownLauncher() {
            var hub = Hub();
            hub.Answers["/api/games/by-id/8/detail"] = """{"slug":"hades","ratings":{"igdbCritic":93,"gsCommunity":9,"gsRatingCount":2},"similarGames":[{"id":"5","title":"Bastion"}]}""";
            hub.Answers["/api/games/ownership-check"] = """{"ownedGameIds":[5]}""";
            hub.Answers["/api/geforce-now/availability"] = """{"games":[{"offers":[{"store":"steam","launchUrl":"https://play.geforcenow.com/x"},{"store":"epic","launchUrl":"https://play.geforcenow.com.example/x"}]}]}""";
            var query = new HubQuery();
            await Rows(await LoadAsync(hub, "library", query))[0].Open!.Run(CancellationToken.None);
            var game = await query.Current.Load!(hub, query.Current, CancellationToken.None);

            Assert.Equal(["IGDB"], game.Blocks.OfType<HubTiles>().Single(t => t.Title == nameof(Loc.hub_game_ratings)).Tiles.Select(t => t.Label));
            Assert.Single(game.Lists.Single(r => r.Title == nameof(Loc.hub_game_similar)).Rows.Single().Badges);
            Assert.Equal([1, 0], game.Lists.Single(r => r.Title == "GeForce NOW").Rows.Select(r => r.Actions?.Count ?? 0));
        }
    }
}
