#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>What happens when answers come late, fail or are larger than usual.</summary>
    public partial class GsDashboardTests {
        [Fact]
        public void Heatmap_HasNoNegativeCells_InANarrowWindow() {
            Assert.Equal(1, HubHeatmap.CellSide(2));
            Assert.Equal(21, HubHeatmap.CellSide(24));
        }

        [Fact]
        public void Universe_GivesEveryGroupItsOwnPlace() {
            var game = new HubUniverseGame("1", 60, new HubRow("Hades"));
            var universe = new HubUniverse(Enumerable.Range(0, 5).Select(i => new HubUniverseGroup($"G{i}", [game], null)).ToList(), [game]);
            var groups = HubUniverseLayout.Create(universe, new HubUniverseOptions { Mode = HubUniverseMode.MindMap }).Nodes.Where(n => n.Group != null).ToList();
            Assert.Equal(5, groups.Count);
            Assert.Equal(5, groups.Select(n => (Math.Round(n.X), Math.Round(n.Y))).Distinct().Count());
        }

        [Fact]
        public async Task QuickStory_WithOneGame_IsShown() {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = """{"data":{"quick":{"topGames":[{"title":"Hades","gameId":8,"allTimeHours":12}],"libraryHours":12}}}""";
            Assert.Equal(3, (await LoadAsync(hub, "wrapped")).Blocks.OfType<HubStory>().Single().Slides.Count);
        }

        [Fact]
        public async Task Calendar_ReadsABusyMonthToItsEnd() {
            var hub = Hub();
            hub.Override = path => !path.StartsWith("hub/timeline", StringComparison.Ordinal) ? null : Answer(200, $$$"""
                {"events":[{"type":"session","timestamp":"2026-03-{{{(path.Contains("offset=1000") ? "10" : "20")}}}T12:00:00Z","platform":"steam","game":{"title":"Hades","gameId":"8"},"metadata":{"sessionDuration":60}}],
                 "pagination":{"total":1500}}
                """);
            var query = Query("layout", "calendar");
            query.Set("month", "2026-03");
            Assert.Equal(2, (await LoadAsync(hub, "timeline", query)).Blocks.OfType<HubMonth>().Single().Days.Count);
            Assert.Equal(2, hub.Requests.Count(r => r.request.StartsWith("GET hub/timeline", StringComparison.Ordinal)));
        }

        [Theory]
        [InlineData(500, false)]
        [InlineData(404, true)]
        public async Task Game_IsOnlyCalledNotOwned_WhenTheServerSaysSo(int status, bool saysNotOwned) {
            var hub = Hub();
            hub.Override = path => path.EndsWith("/user-state", StringComparison.Ordinal) ? Task.FromResult(new HubResponse(status, default)) : null;
            var game = await GsHubPages.LoadGameAsync(hub, new HubQuery(), "8", CancellationToken.None);
            Assert.Equal(saysNotOwned, (Rows(game)[0].Value ?? string.Empty).Contains(nameof(Loc.hub_game_not_owned)));
            Assert.Equal(!saysNotOwned, game.Blocks.OfType<HubText>().Any(t => t.Text == GsHubPages.DescribeFailure(new HubResponse(status, default))));
        }

        [Fact]
        public async Task ClearingFilters_AlsoClearsThePlatform() {
            var hub = Hub();
            var query = Query("platform", "steam");
            var filters = await FollowAsync(hub, query, await LoadAsync(hub, "library", query), nameof(Loc.hub_filters));
            await filters.Blocks.OfType<HubButtons>().Single().Actions[0].Run(CancellationToken.None);
            Assert.Empty(query.Get("platform"));
        }

        [Fact]
        public async Task ASavedView_StartsAtItsFirstPage() {
            var hub = Hub();
            hub.Answers["hub/workspace"] = """{"revision":2,"value":{"version":1,"views":[{"id":"a","name":"X","criteria":{"filter":"all","sort":"playtime","search":"x"}}]}}""";
            var query = new HubQuery();
            var views = await FollowAsync(hub, query, await LoadAsync(hub, "library", query), nameof(Loc.hub_views));
            query.Offset = 50;
            await Rows(views).Single().Actions![0].Run(CancellationToken.None);
            Assert.Equal(("x", 0), (query.Search, query.Offset));
        }

        [Fact]
        public async Task AFailedChange_IsReported_AlsoWhenTheSelectionWasClearedMeanwhile() {
            var hub = Hub();
            var query = new HubQuery();
            query.Pick("select", "1");
            var content = await LoadAsync(hub, "library", query);
            Assert.Single(Rows(content)).Open!.Local!();
            var answer = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path.EndsWith("user-state", StringComparison.Ordinal) ? answer.Task : null;
            var change = content.Blocks.OfType<HubForm>().Single().Submit.Run(CancellationToken.None);
            content.Blocks.OfType<HubButtons>().SelectMany(b => b.Actions).Single(a => a.Label == nameof(Loc.hub_select_none)).Local!();
            answer.SetResult(new HubResponse(500, default));
            Assert.Equal(nameof(Loc.hub_select_failed), await change);
        }

        [Fact]
        public void AddingToTheQueue_ShowsItThere_AndKeepsTheMessage() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["hub/workspace"] = """{"revision":1,"value":{"version":1,"items":[]}}""";
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            var before = Assert.IsType<HubContent>(view.DataContext);
            await view.RunActionAsync(before.Lists.Single(l => l.Title == nameof(Loc.hub_play_next_title)).Rows[0].Actions!.Single());
            Assert.NotSame(before, view.DataContext);
            Assert.Equal(nameof(Loc.hub_queue_added), view.MessageText.Text);
        });

        [Fact]
        public void TheButtonOfThePageBefore_GeneratesNothingForAnotherPlatform() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            var view = await OpenAsync(hub, "roast");
            var old = Assert.Single(GenerateButtons(view));
            Assert.Single(Generations(hub));
            view.Query.Set("source", "steam");
            await view.RunActionAsync(old);
            Assert.Single(Generations(hub));
        });

        [Fact]
        public void NewChat_IsNotReplacedByAConversationThatWasLoading() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            view.Navigate("chat");
            await DrainAsync();
            Click(view.ChatHistoryButton);
            await DrainAsync();
            var saved = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path.StartsWith("hub/ai-chat/conversations/", StringComparison.Ordinal) ? saved.Task : null;
            var opening = view.RunActionAsync(Rows(Assert.IsType<HubContent>(view.DataContext))[0].Open!);
            await DrainAsync();
            Assert.Contains(hub.Requests, r => r.request.StartsWith("GET hub/ai-chat/conversations/", StringComparison.Ordinal));

            Click(view.NewChatButton);
            saved.SetResult(await Answer(200, """{"messages":[{"role":"user","content":"Hi"}]}"""));
            await opening;
            await DrainAsync();
            Assert.Empty(view.ChatList.Items);
        });

        [Fact]
        public void NewChat_IgnoresTheAnswerToTheQuestionBefore() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Events.AddRange(["""{"type":"start","conversationId":"old"}""", """{"type":"token","token":"Late"}"""]);
            var view = NativeView(hub);
            view.Navigate("chat");
            await DrainAsync();
            var asking = view.SendChatAsync("One");
            Click(view.NewChatButton);
            await asking;
            Assert.Empty(view.ChatList.Items);

            await view.SendChatAsync("Two");
            Assert.DoesNotContain("conversationId", hub.Requests.Last(r => r.request.StartsWith("STREAM", StringComparison.Ordinal)).body);
        });

        [Fact]
        public void AnotherAccount_ClosesTheQuickSearch() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub());
            await view.OnActivatedAsync();
            view.ToggleFind(true);
            view.FindBox.Text = "wish";
            await view.FindGamesAsync();
            Assert.NotEmpty(view.FindList.Items);
            GsAccountLinkingService.OnLinkingStatusChanged();
            await DrainAsync();
            Assert.Equal(Visibility.Collapsed, view.FindPanel.Visibility);
            Assert.Empty(view.FindList.Items);
        });

        [Fact]
        public void QuickSearch_DropsGamesForTheTextBefore() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            view.ToggleFind(true);
            view.FindBox.Text = "had";
            var games = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path.StartsWith("library", StringComparison.Ordinal) ? games.Task : null;
            var finding = view.FindGamesAsync();
            view.FindBox.Text = "zzz";
            games.SetResult(await Answer(200, hub.Answers["library"]));
            await finding;
            Assert.Empty(view.FindList.Items);
        });

        [Fact]
        public void TheEndOfASync_KeepsWhatTheUserIsTyping() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["hub/sync-status"] = """{"syncing":true}""";
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            view.Navigate("settings");
            view.Query.Set("section", "profile");
            await view.ShowPageAsync();
            var shown = Assert.IsType<HubContent>(view.DataContext);
            shown.Blocks.OfType<HubForm>().First().Fields[0].Text = "new-name";
            hub.Answers["hub/sync-status"] = """{"syncing":false}""";
            await view.RefreshStatusAsync();
            Assert.Same(shown, view.DataContext);
        });
    }
}
