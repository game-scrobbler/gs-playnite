#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>The covers of games that are not in Playnite.</summary>
    public partial class GsDashboardTests {
        /// <summary>Answers with a cover for every game it is asked for.</summary>
        private static FakeHub HubWithCovers() {
            var hub = Hub();
            hub.Override = path => {
                if (path != GsWebCovers.CoversPath) {
                    return null;
                }

                var asked = JsonDocument.Parse(hub.Requests.Last().body).RootElement.Items("games").Count();
                return Task.FromResult(new HubResponse(200, JsonSerializer.SerializeToElement(new {
                    results = Enumerable.Range(0, asked).Select(i => new { index = i, image = new { imageUrl = $"https://img.example/found{i}.webp" } })
                })));
            };
            return hub;
        }

        private static List<string> CoverRequests(FakeHub hub) =>
            hub.Requests.Where(r => r.request == $"POST {GsWebCovers.CoversPath}").Select(r => r.body).ToList();

        private static HubRow GameRow(string title, long? id = null, string? image = null) => new(
            title, ImageUrl: image, Open: id == null ? null : new HubAction(title, _ => Task.FromResult<string?>(null)) { GameId = id }, IsGame: true);

        private static Task<HubResponse> Covers(string results) =>
            Task.FromResult(new HubResponse(200, JsonDocument.Parse($$"""{"results":{{results}}}""").RootElement));

        [Fact]
        public void EveryGame_OnEveryPage_HasACover() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = HubWithCovers();
            hub.Answers["hub/wrapped"] = FullYear;
            hub.Answers["hub/dossier/latest"] = """{"dossier":"# Report","generatedAt":"2026-03-20T10:00:00Z","boardData":{"notes":[{"id":"a","type":"game-poster","gameTitle":"Hades","gameId":8}],"connections":[]}}""";
            hub.Answers["hub/ai-recommendations"] = """{"data":{"recommendations":[{"title":"Dead Cells","igdb_id":11,"game_db_id":"55","steam_app_id":588650}]}}""";
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            var games = 0;
            foreach (var (page, key, value) in new[] {
                ("home", "", ""), ("universe", "", ""), ("timeline", "", ""), ("timeline", "layout", "covers"), ("wrapped", "", ""), ("wrapped", "view", "report"),
                ("dossier", "", ""), ("roast", "view", "slides"), ("recommendations", "", ""), ("library", "", ""), ("lists", "list", "backlog"), ("lists", "list", "wishlist"), ("achievements", "view", "by_game"),
                ("stats", "view", "tables"), ("stats", "view", "sessions"), ("social", "", ""), ("social", "view", "games")
            }) {
                view.Navigate(page);
                view.Query.Set(key, value);
                await view.ShowPageAsync();
                await RenderAsync(view);
                var rows = Assert.IsType<HubContent>(view.DataContext).Covers.Where(r => r.IsGame).ToList();
                Assert.All(rows, r => Assert.True((r.HasImage && !r.IsImageGuess) || r.FoundCover != null, $"{page} {value}: {r.Title} has no cover"));
                games += rows.Count;
            }

            Assert.True(games >= 20, $"Only {games} games were checked");
        });

        [Fact]
        public void WrappedStory_ShowsCovers_OfGamesThatAreNotInPlaynite() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = HubWithCovers();
            hub.Answers["hub/wrapped"] = FullYear;
            var view = NativeView(hub);
            view.Navigate("wrapped");
            await view.ShowPageAsync();
            await DrainAsync();

            var slide = Assert.IsType<HubContent>(view.DataContext).Blocks.OfType<HubStory>().Single().Slides.Single(s => s.Overline == nameof(Loc.hub_story_top_games));
            Assert.Equal(["Hades", "Portal", "Celeste"], slide.Pictures.Select(p => p.Title));
            Assert.All(slide.Pictures, p => Assert.NotNull(p.FoundCover));

            // The same games again do not need another request.
            var requests = CoverRequests(hub).Count;
            await view.ShowPageAsync();
            await DrainAsync();
            Assert.Equal(requests, CoverRequests(hub).Count);
        });

        [Fact]
        public async Task WebCovers_AskOnceForEachMissingGame() {
            var hub = HubWithCovers();
            var local = GameRow("Local", 1);
            local.LocalCover = "cover.png";
            var guess = GameRow("Guess", 4, "https://img.example/guess.jpg") with { IsImageGuess = true };
            var button = GameRow("Button") with { Actions = [new HubAction("Open", _ => Task.FromResult<string?>(null)) { GameId = 5 }] };
            var rows = new[] {
                local, GameRow("Known", 2, "https://img.example/known.jpg"), GameRow("Hades", 8), GameRow("Hades again", 8),
                GameRow("Untitled"), GameRow(" untitled "), guess, button, GameRow(string.Empty), new HubRow("Not a game")
            };

            await new GsWebCovers(hub).ShowAsync(rows, CancellationToken.None);

            Assert.Equal(
                """{"games":[{"name":"Hades","gameId":8},{"name":"Untitled"},{"name":"Guess","gameId":4},{"name":"Button","gameId":5}],"imageTypes":["vertical_poster"],"stream":true}""",
                Assert.Single(CoverRequests(hub)));
            Assert.Equal([null, null, "0", "0", "1", "1", "2", "3", null, null], rows.Select(r => r.FoundCover?.Substring("https://img.example/found".Length, 1)));
        }

        [Fact]
        public async Task WebCovers_IgnoreWhatCannotBeShown() {
            var hub = Hub();
            hub.Override = _ => Covers("""
                [{"index":0,"image":{"imageUrl":"https://img.example/adult.webp","isAdult":true}},{"index":1,"image":{"imageUrl":"http://img.example/plain.webp"}},
                 {"index":2,"image":null},{"index":9,"image":{"imageUrl":"https://img.example/9.webp"}},{"index":-1,"image":{"imageUrl":"https://img.example/m.webp"}},{"image":{"imageUrl":"https://img.example/n.webp"}}]
                """);
            var rows = new[] { GameRow("A"), GameRow("B"), GameRow("C") };

            await new GsWebCovers(hub).ShowAsync(rows, CancellationToken.None);

            Assert.All(rows, r => Assert.Null(r.FoundCover));
        }

        [Fact]
        public async Task WebCovers_AFailedOrCancelledRequest_LeavesTheLetters() {
            var hub = Hub();
            var row = GameRow("Hades", 8);
            var covers = new GsWebCovers(hub);
            await covers.ShowAsync([row], CancellationToken.None);
            Assert.Null(row.FoundCover);

            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            hub.Override = _ => Task.FromCanceled<HubResponse>(cancelled.Token);
            await covers.ShowAsync([row], cancelled.Token);
            Assert.Null(row.FoundCover);
        }

        [Fact]
        public async Task WebCovers_AskForEveryGame_InPartsTheServerTakes() {
            var hub = HubWithCovers();
            var rows = Enumerable.Range(1, 1001).Select(i => GameRow($"Game {i}", i)).ToList();

            await new GsWebCovers(hub).ShowAsync(rows, CancellationToken.None);

            Assert.Equal([1000, 1], CoverRequests(hub).Select(r => JsonDocument.Parse(r).RootElement.Items("games").Count()));
            Assert.All(rows, r => Assert.NotNull(r.FoundCover));
        }

        [Fact]
        public void ExpandedGames_GetACover_AndAreAskedForOnce() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            var row = new HubRow("2 games added") { Expand = _ => Task.FromResult<IReadOnlyList<HubRow>>([GameRow("Hades", 8), GameRow("Portal", 7)]) };

            // The server has no cover, so the games still need one each time.
            for (var i = 0; i < 4; i++) {
                await view.ExpandAsync(row);
                await DrainAsync();
            }

            Assert.All(row.Children, r => Assert.True(r.NeedsCover));
            Assert.Single(CoverRequests(hub));
        });

        [Fact]
        public void ALocalCoverThatIsGone_IsNotUsed() {
            var covers = new GsLocalCovers(() => [new Playnite.SDK.Models.Game { Name = "Hades", CoverImage = "gone.png" }], path => System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString(), path));
            Assert.Null(covers.Find("Hades"));
        }

        [Fact]
        public void AFoundCover_ReplacesTheLetterThatIsAlreadyShown() => RunOnSta(() => {
            var row = GameRow("Hades", 8);
            Assert.Null(row.Image);
            var changes = new List<string?>();
            row.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

            row.ShowFoundCover("https://img.example/8.webp");

            Assert.Equal([nameof(HubRow.Image)], changes);
            Assert.NotNull(row.Image);
            return Task.CompletedTask;
        });
    }
}
