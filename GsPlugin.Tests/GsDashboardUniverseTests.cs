#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GsPlugin.Infrastructure;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>The Universe map of small and unplayed libraries, and the questions Chat suggests for them.</summary>
    public partial class GsDashboardTests {
        /// <summary>Each group is given by the numbers of its games.</summary>
        private static HubUniverse MakeUniverse(double seconds, params int[][] groups) {
            var games = groups.SelectMany(g => g).Distinct().OrderBy(i => i).ToDictionary(i => i, i => new HubUniverseGame($"{i}", seconds, new HubRow($"Game {i}")));
            return new HubUniverse(groups.Select((g, i) => new HubUniverseGroup($"Group {i}", g.Select(n => games[n]).ToList(), null)).ToList(), games.Values.ToList());
        }

        private static HubUniverse SmallUniverse(double seconds = 0) =>
            MakeUniverse(seconds, [0, 1, 2, 3, 4, 5, 6, 7], [0, 1, 2, 3, 4], [5, 6, 7, 8], [1, 2, 9, 10], [3, 4], [11]);

        /// <summary>Runs with options of its own, because the map keeps them until Playnite closes.</summary>
        private static void WithUniverseOptions(HubUniverseMode mode, Action test) => RunOnSta(() => {
            var options = HubUniverseOptions.Current;
            var before = (options.Mode, options.GameCount);
            options.Mode = mode;
            options.GameCount = 40;
            try {
                test();
            }
            finally {
                (options.Mode, options.GameCount) = before;
            }

            return Task.CompletedTask;
        });

        private static List<string> UniverseLabels(HubUniverseView view) => view.Controls.Children.OfType<DockPanel>()
            .Select(r => r.Children.OfType<TextBlock>().Single().Text)
            .Concat(view.Controls.Children.OfType<CheckBox>().Where(c => c.Visibility == Visibility.Visible).Select(c => (string)c.Content))
            .ToList();

        [Fact]
        public void Universe_KeepsAGroupWithOneGameNearTheOthers() {
            foreach (var mode in Enum.GetValues(typeof(HubUniverseMode)).Cast<HubUniverseMode>()) {
                var nodes = HubUniverseLayout.Create(SmallUniverse(), new HubUniverseOptions { Mode = mode }).Nodes;
                static double Far(HubUniverseNode n) => Math.Sqrt((n.X * n.X) + (n.Y * n.Y) + (n.Z * n.Z));
                var single = nodes.Single(n => n.Name == "Group 5");
                var others = nodes.Where(n => n.Group != null && n != single).Select(Far).ToList();
                Assert.True(Far(single) <= Math.Min(350, others.Max() * 1.15), $"{mode}: {Far(single)} is far from {string.Join(", ", others)}");

                for (var i = 0; i < nodes.Count; i++) {
                    for (var j = i + 1; j < nodes.Count; j++) {
                        double x = nodes[i].X - nodes[j].X, y = nodes[i].Y - nodes[j].Y, z = nodes[i].Z - nodes[j].Z;
                        Assert.True(Math.Sqrt((x * x) + (y * y) + (z * z)) > nodes[i].Radius + nodes[j].Radius, $"{mode}: {nodes[i].Name} is on {nodes[j].Name}");
                    }
                }

                var again = HubUniverseLayout.Create(SmallUniverse(), new HubUniverseOptions { Mode = mode }).Nodes;
                Assert.Equal(nodes.Select(n => (n.X, n.Y, n.Z)), again.Select(n => (n.X, n.Y, n.Z)));
            }
        }

        [Fact]
        public void Universe_StepsFromTheShownNumberOfGames() => WithUniverseOptions(HubUniverseMode.MindMap, () => {
            var view = new HubUniverseView { Data = SmallUniverse() };
            var buttons = view.Controls.Children.OfType<DockPanel>().First().Children.OfType<StackPanel>().Single();
            var number = buttons.Children.OfType<TextBlock>().Single();
            var (less, more) = (buttons.Children.OfType<Button>().First(), buttons.Children.OfType<Button>().Last());
            void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            // Nothing to add, so what the user chose for a larger library stays.
            Assert.Equal("12", number.Text);
            Press(more);
            Assert.Equal(40, HubUniverseOptions.Current.GameCount);

            Press(less);
            Assert.Equal("5", number.Text);
            Assert.Equal(5, view.Map.Layout!.GameCount);
            Press(more);
            Assert.Equal("12", number.Text);
        });

        [Fact]
        public void Universe_OffersPlaytime_OnlyWhenThereIsSome() => WithUniverseOptions(HubUniverseMode.Space, () => {
            var unplayed = UniverseLabels(new HubUniverseView { Data = SmallUniverse() });
            Assert.Contains(nameof(Loc.native_dashboard_games), unplayed);
            Assert.DoesNotContain(nameof(Loc.hub_universe_game_count), unplayed);
            Assert.DoesNotContain(nameof(Loc.hub_universe_by_playtime), unplayed);

            var played = UniverseLabels(new HubUniverseView { Data = SmallUniverse(3600) });
            Assert.Contains(nameof(Loc.hub_universe_game_count), played);
            Assert.Contains(nameof(Loc.hub_universe_by_playtime), played);
        });

        [Fact]
        public void Universe_OffersToTurn_OnlyInSpace() => WithUniverseOptions(HubUniverseMode.Space, () => {
            var view = new HubUniverseView { Data = SmallUniverse() };
            Assert.Contains(nameof(Loc.hub_universe_rotate), UniverseLabels(view));

            var modes = view.Controls.Children.OfType<StackPanel>().Single().Children.OfType<RadioButton>().ToList();
            foreach (var (index, turns) in new[] { (1, false), (2, false), (0, true) }) {
                modes[index].IsChecked = true;
                Assert.Equal(turns, UniverseLabels(view).Contains(nameof(Loc.hub_universe_rotate)));
            }
        });

        [Fact]
        public void Universe_PutsANameWhereThereIsRoom() {
            var at = new Point(200, 200);
            var boxes = HubUniverseMap.NameBoxes(at, 20, new Size(80, 20));
            var area = new Rect(0, 0, 400, 400);
            Assert.All(boxes, b => Assert.False(b.Contains(at)));
            Assert.Equal(0, HubUniverseMap.FindSide(boxes, 0, [], [(at, 20)], area));

            // It stays on its side for as long as there is room.
            Assert.Equal(2, HubUniverseMap.FindSide(boxes, 2, [], [(at, 20)], area));

            // A circle below, a name above and the edge of the map on the right.
            Assert.Equal(1, HubUniverseMap.FindSide(boxes, 0, [], [(new Point(200, 240), 15)], area));
            Assert.Equal(2, HubUniverseMap.FindSide(boxes, 0, [boxes[1]], [(new Point(200, 240), 15)], area));
            Assert.Equal(3, HubUniverseMap.FindSide(boxes, 0, [boxes[1]], [(new Point(200, 240), 15)], new Rect(0, 0, 300, 400)));
            Assert.Equal(-1, HubUniverseMap.FindSide(boxes, 0, [.. boxes], [], null));
        }

        [Fact]
        public void Universe_FitsTheVisibleHeight() => WithUniverseOptions(HubUniverseMode.MindMap, () => {
            Assert.Equal(500, HubUniverseView.MapHeight(700, 200));
            Assert.Equal(360, HubUniverseView.MapHeight(300, 200));
            Assert.Equal(900, HubUniverseView.MapHeight(3000, 200));

            var view = new HubUniverseView { Data = SmallUniverse() };
            var height = view.Map.Height;
            view.FollowScroller();
            Assert.Equal(height, view.Map.Height);

            var page = new StackPanel();
            page.Children.Add(new Border { Height = 100 });
            page.Children.Add(view);
            var scroller = new ScrollViewer { Content = page };
            void Resize(double to) {
                scroller.Measure(new Size(1000, to));
                scroller.Arrange(new Rect(0, 0, 1000, to));
                scroller.UpdateLayout();
            }

            Resize(700);
            view.FollowScroller();
            scroller.UpdateLayout();
            var fitted = view.Map.Height;
            Assert.InRange(fitted, 360, 600);
            view.FollowScroller();
            Assert.Equal(fitted, view.Map.Height);

            Resize(800);
            Assert.Equal(fitted + 100, view.Map.Height);
        });

        [Theory]
        [InlineData(3, 9, nameof(Loc.hub_universe_unmatched_count))]
        [InlineData(3, 4, nameof(Loc.hub_universe_unmatched_one))]
        [InlineData(3, 3, null)]
        [InlineData(3, 2, null)]
        [InlineData(3, null, null)]

        // A map this large may leave out unplayed games.
        [InlineData(50, 80, null)]
        public async Task Universe_SaysHowManyGamesAreMissing(int shown, int? total, string? note) {
            var hub = Hub();
            var nodes = Enumerable.Range(1, shown).Select(i => $$"""{"id":"game_{{i}}","type":"game","label":"Game {{i}}","genre":"RPG","timePlayed":0}""");
            hub.Answers["hub/graph"] = $$$"""{"graphData":{"nodes":[{{{string.Join(",", nodes)}}}],"links":[]}}""";
            if (total == null) {
                hub.Answers.Remove("hub/stats");
            }
            else {
                hub.Answers["hub/stats"] = $$$"""{"summary":{"totalGames":{{{total}}}}}""";
            }

            var universe = (await LoadAsync(hub, "universe", Query("source", "steam"))).Blocks.OfType<HubUniverse>().Single();
            Assert.Equal(note, universe.Note);
            Assert.Contains(hub.Requests, r => r.request.StartsWith("GET hub/stats?") && r.request.EndsWith("source=steam"));
        }

        [Fact]
        public void ChatPrompts_AskOnlyWhatTheDataCanAnswer() {
            var all = GsHubPages.ChatPrompts(new()).SelectMany(p => p).ToList();
            Assert.Equal(20, all.Count);

            var noAchievements = GsHubPages.ChatPrompts(new(HasAchievements: false)).SelectMany(p => p).ToList();
            Assert.Equal([nameof(Loc.hub_chat_prompt_rarest)], all.Except(noAchievements));

            var nothing = new GsHubPages.ChatData(false, false);
            var topics = GsHubPages.ChatPrompts(nothing);
            Assert.DoesNotContain(nameof(Loc.hub_chat_prompt_genre_hours), topics.SelectMany(p => p));
            Assert.DoesNotContain(nameof(Loc.hub_chat_prompt_recent), topics.SelectMany(p => p));
            for (var i = 0; i < 50; i++) {
                var shown = GsHubPages.PickChatPrompts(new());
                var fitting = GsHubPages.FitChatPrompts(shown, nothing);
                foreach (var prompts in new[] { GsHubPages.PickChatPrompts(nothing), fitting }) {
                    Assert.Equal(4, prompts.Count);
                    Assert.Equal(4, prompts.Select(p => topics.Single(t => t.Contains(p))).Distinct().Count());
                }

                // What could stay did not move.
                Assert.All(shown.Select((Item, Index) => (Item, Index)).Where(p => topics.Any(t => t.Contains(p.Item))), p => Assert.Equal(p.Item, fitting[p.Index]));
            }
        }

        [Theory]
        [InlineData("""{"summary":{"totalPlaytime":0,"totalAchievementsUnlocked":0}}""", 9)]
        [InlineData("""{"summary":{"totalPlaytime":60,"totalAchievementsUnlocked":0}}""", 19)]
        [InlineData(null, 20)]
        public void Chat_SuggestsWhatTheLibraryCanAnswer(string? stats, int count) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            if (stats == null) {
                hub.Answers.Remove("hub/stats");
            }
            else {
                hub.Answers["hub/stats"] = stats;
            }

            var view = NativeView(hub);
            view.Navigate("chat");
            await DrainAsync();
            Assert.Equal(4, view.ChatPrompts.Items.Count);
            Assert.Equal(Visibility.Collapsed, view.MessageText.Visibility);

            view.MorePromptsButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(count, view.ChatPrompts.Items.Count);
        });
    }
}
