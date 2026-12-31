#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GsPlugin.Api;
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

        private const string PreviewPath = "hub/lists/integrations/import/preview";

        private static string LastQuestion(FakeHub hub) => hub.Requests.Last(r => r.request == "STREAM hub/ai-chat/stream").body;

        private static async Task<GsNativeDashboardView> OpenChatAsync(FakeHub hub) {
            var view = NativeView(hub);
            view.Navigate("chat");
            await DrainAsync();
            return view;
        }

        private static async Task WithFileAsync(string extension, string content, Func<string, Task> body) {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + extension);
            System.IO.File.WriteAllText(path, content);
            try {
                await body(path);
            }
            finally {
                System.IO.File.Delete(path);
            }
        }

        [Theory]
        [InlineData("\uFEFFBackloggery,Library\r\n1,2", "backloggery")]
        [InlineData(" [{\"name\":\"Hades\"}]", "grouvee")]
        [InlineData("id,name,shelves\n1,Hades,x", "grouvee")]
        [InlineData("Game name,IGDB ID,Status", "infinite_backlog")]
        [InlineData("title\nIGDB ID and game name", "generic")]
        public void ChatFile_KnowsWhereAListIsFrom(string content, string format) => Assert.Equal(format, GsHubPages.GuessFormat(content));

        [Fact]
        public void ChatFile_StaysUntilAQuestionWithItIsAnswered() => RunOnSta(() => WithFileAsync(".csv", "title\nHades", async path => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var id = new string('a', 64);
            hub.Answers[PreviewPath] = $$$"""{"data":{"previewId":"{{{id}}}","lists":[{"key":"k","name":"Mine","matched":1,"unmapped":2,"ambiguous":1,"invalid":0}]}}""";
            var view = await OpenChatAsync(hub);
            await view.AttachChatFileAsync(path);
            Assert.Equal("""{"provider":"file","format":"generic","content":"title\nHades"}""", hub.Requests.Last(r => r.request == $"POST {PreviewPath}").body);
            Assert.StartsWith($"Mine: {nameof(Loc.hub_chat_file_ready_one)}", view.ChatFileStatus.Text);

            // A suggested question has nothing to do with the file.
            hub.Events.Add("""{"type":"token","token":"Done"}""");
            await view.SendChatAsync("Suggested");
            Assert.DoesNotContain("attachedFile", LastQuestion(hub));
            Assert.Equal(Visibility.Visible, view.ChatFileCard.Visibility);

            hub.StreamFailure = HttpStatusCode.InternalServerError;
            await view.SendChatAsync();
            Assert.Equal(nameof(Loc.hub_chat_failed), view.MessageText.Text);
            Assert.Equal(Visibility.Visible, view.ChatFileCard.Visibility);

            // Another import replaces the preview of the file, so it is read again.
            var answer = hub.Answers[PreviewPath];
            hub.Answers[PreviewPath] = """{"previewId":"other"}""";
            view.Query.Open("Import", async (client, _, ct) => {
                await client.SendAsync(HttpMethod.Post, PreviewPath, new { }, ct);
                return new HubContent();
            });
            await view.ShowPageAsync();
            view.Query.Close();
            await view.ShowPageAsync();
            hub.Answers[PreviewPath] = answer;
            hub.StreamFailure = null;
            await view.SendChatAsync();
            var sent = JsonDocument.Parse(LastQuestion(hub)).RootElement;
            Assert.Equal(id, sent.GetProperty("attachedFile").GetString());
            Assert.Equal($"{nameof(Loc.hub_chat_file_import)}\n\n[{nameof(Loc.hub_chat_file_attached)}]", sent.GetProperty("message").GetString());
            Assert.Equal(nameof(Loc.hub_chat_file_import), view.ChatList.Items.Cast<GsNativeDashboardView.ChatMessage>().Last(m => m.IsUser).Question);
            Assert.Equal(Visibility.Collapsed, view.ChatFileCard.Visibility);
            Assert.Equal(3, hub.Requests.Count(r => r.request == $"POST {PreviewPath}"));
        }));

        [Theory]
        [InlineData(".txt", "title", null, nameof(Loc.hub_chat_file_failed))]
        [InlineData(".csv", "", null, nameof(Loc.hub_chat_file_failed))]
        [InlineData(".csv", "title", null, nameof(Loc.hub_error_not_available))]
        [InlineData(".csv", "title", """{"previewId":"a","lists":[{"matched":0,"unmapped":1}]}""", nameof(Loc.hub_chat_file_empty))]
        public void ChatFile_SaysWhyItIsRefused(string extension, string content, string? preview, string reason) => RunOnSta(() => WithFileAsync(extension, content, async path => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            if (preview != null) {
                hub.Answers[PreviewPath] = preview;
            }

            var view = await OpenChatAsync(hub);
            await view.AttachChatFileAsync(path);
            Assert.Equal(reason, view.ChatFileStatus.Text);

            view.ChatBox.Text = "What now?";
            await view.SendChatAsync();
            Assert.DoesNotContain("attachedFile", LastQuestion(hub));
        }));

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ChatFile_ThatIsReadAgain_KeepsItsQuestionAndConversation(bool startsNewChat) => RunOnSta(() => WithFileAsync(".csv", "title", async path => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Events.Add("""{"type":"token","token":"Done"}""");
            var id = new string('a', 64);
            Task<HubResponse> Preview() => Answer(200, $$$"""{"previewId":"{{{id}}}","lists":[{"matched":1}]}""");
            hub.Override = p => p == PreviewPath ? Preview() : null;
            var view = await OpenChatAsync(hub);
            var maxAge = HubChatFile.MaxAge;
            try {
                HubChatFile.MaxAge = TimeSpan.FromMinutes(-1);
                await view.AttachChatFileAsync(path);
                var preview = new TaskCompletionSource<HubResponse>();
                hub.Override = p => p == PreviewPath ? preview.Task : null;
                view.ChatBox.Text = "What now?";
                var sending = view.SendChatAsync();
                HubChatFile.MaxAge = maxAge;
                if (startsNewChat) {
                    Click(view.NewChatButton);
                }
                else {
                    view.ChatBox.Text = "A draft";
                }

                preview.SetResult(await Preview());
                await sending;
                await DrainAsync();
                Assert.Equal(startsNewChat ? "What now?" : "A draft", view.ChatBox.Text);
                if (startsNewChat) {
                    Assert.DoesNotContain(hub.Requests, r => r.request.StartsWith("STREAM", StringComparison.Ordinal));
                }
                else {
                    var sent = JsonDocument.Parse(LastQuestion(hub)).RootElement;
                    Assert.StartsWith("What now?", sent.GetProperty("message").GetString());
                    Assert.Equal(id, sent.GetProperty("attachedFile").GetString());
                }
            }
            finally {
                HubChatFile.MaxAge = maxAge;
            }
        }));

        [Fact]
        public void ChatFile_ThatWasRemovedWhileItWasRead_StaysAway() => RunOnSta(() => WithFileAsync(".csv", "title", async path => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var preview = new TaskCompletionSource<HubResponse>();
            hub.Override = p => p == PreviewPath ? preview.Task : null;
            var view = await OpenChatAsync(hub);
            var reading = view.AttachChatFileAsync(path);

            // The question waits for its file.
            view.ChatBox.Text = "What now?";
            await view.SendChatAsync();
            Assert.Empty(view.ChatList.Items);

            Click(view.ChatFileRemove);
            preview.SetResult(await Answer(200, """{"previewId":"a","lists":[{"matched":1}]}"""));
            await reading;
            Assert.Equal(Visibility.Collapsed, view.ChatFileCard.Visibility);
        }));

        [Fact]
        public void AGroup_CanBeAskedAbout() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            view.Navigate("universe");
            view.Query.Set("source", "steam");
            await view.ShowPageAsync();
            var group = Assert.IsType<HubContent>(view.DataContext).Blocks.OfType<HubUniverse>().Single().Groups.Single(g => g.Name == "Indie");
            await view.RunActionAsync(group.Actions.Single(a => a.Label == nameof(Loc.hub_scope_ask)));
            await DrainAsync();
            Assert.Equal("chat", view.Page.Id);
            Assert.Equal(("Indie", Visibility.Visible, Visibility.Collapsed), (view.ChatScopeTitle.Text, view.ChatScopeCard.Visibility, view.ChatScope.Visibility));
            Assert.DoesNotContain(hub.Requests, r => r.request.StartsWith("STREAM"));

            Click(view.ChatScopePrompt);
            Assert.Equal(nameof(Loc.hub_scope_prompt), view.ChatBox.Text);
            await view.SendChatAsync();
            Assert.Contains("\"scope\":{\"gameIds\":[8,7],\"source\":\"steam\"}", LastQuestion(hub));

            Click(view.ChatScopeClear);
            await view.SendChatAsync("And now?");
            Assert.DoesNotContain("scope", LastQuestion(hub));
            Assert.Equal(Visibility.Visible, view.ChatScope.Visibility);
        });

        [Fact]
        public void AGroup_ShowsItsUnplayedGamesInTheLibrary() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            view.Navigate("library");
            view.Query.Set("genre", "Puzzle");
            view.Navigate("universe");
            await DrainAsync();
            var group = Assert.IsType<HubContent>(view.DataContext).Blocks.OfType<HubUniverse>().Single().Groups.Single(g => g.Name == "Indie");
            await view.RunActionAsync(group.Actions.Single(a => a.Label == nameof(Loc.hub_scope_unplayed)));
            await DrainAsync();
            Assert.Equal("library", view.Page.Id);
            var request = hub.Requests.Last(r => r.request.StartsWith("GET library?")).request;
            Assert.Contains("filter=unplayed", request);
            Assert.Contains("gameIds=8%2C7", request);
            Assert.DoesNotContain("genre=", request);
        });

        [Fact]
        public async Task AGroup_IsSavedAsOneList_AlsoAfterAFailure() {
            var hub = Hub();
            var query = new HubQuery();
            var group = (await LoadAsync(hub, "universe", query)).Blocks.OfType<HubUniverse>().Single().Groups.Single(g => g.Name == "Indie");
            await group.Actions.Single(a => a.Label == nameof(Loc.hub_scope_save)).Run(CancellationToken.None);
            var fails = true;
            hub.Override = path => path switch {
                "hub/lists" => Answer(200, """{"lists":[],"list":{"slug":"indie"}}"""),
                "hub/lists/indie/items" => fails ? Answer(500, "{}") : Answer(200, "{}"),
                _ => null
            };
            var form = (await query.Current.Load!(hub, query.Current, CancellationToken.None)).Blocks.OfType<HubForm>().Single();
            Assert.Equal(nameof(Loc.hub_scope_save_retry), await form.Submit.Run(CancellationToken.None));
            fails = false;
            Assert.Null(await form.Submit.Run(CancellationToken.None));

            Assert.Contains("\"name\":\"Indie\"", Assert.Single(hub.Requests, r => r.request == "POST hub/lists").body);
            Assert.Equal("""{"gameIds":[8,7]}""", hub.Requests[^1].body);
            Assert.False(query.Current.IsDetail);
            Assert.Equal("Indie", query.TakeNext()?.Label);
        }

        [Fact]
        public async Task AListWhoseGamesWereNotSaved_TakesTheNameOfTheNextTry() {
            var hub = Hub();
            var query = new HubQuery();
            var group = (await LoadAsync(hub, "universe", query)).Blocks.OfType<HubUniverse>().Single().Groups.Single(g => g.Name == "Indie");
            await group.Actions.Single(a => a.Label == nameof(Loc.hub_scope_save)).Run(CancellationToken.None);
            var fails = true;
            hub.Override = path => path switch {
                "hub/lists" => Answer(200, """{"lists":[],"list":{"slug":"indie"}}"""),
                "hub/lists/indie" => Answer(200, "{}"),
                "hub/lists/indie/items" => Answer(fails ? 500 : 200, "{}"),
                _ => null
            };
            var form = (await query.Current.Load!(hub, query.Current, CancellationToken.None)).Blocks.OfType<HubForm>().Single();
            Assert.NotNull(await form.Submit.Run(CancellationToken.None));
            form.Fields[1].Text = "Small games";
            fails = false;
            Assert.Null(await form.Submit.Run(CancellationToken.None));

            Assert.Single(hub.Requests, r => r.request == "POST hub/lists");
            Assert.Equal("{\"name\":\"Small games\"}", Assert.Single(hub.Requests, r => r.request == "PATCH hub/lists/indie").body);
            Assert.Equal("Small games", query.TakeNext()?.Label);
        }

        [Fact]
        public void AFailedQuestion_GoesBackInTheBox_UnlessItIsInUse() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = await OpenChatAsync(hub);
            hub.StreamFailure = HttpStatusCode.InternalServerError;
            view.ChatBox.Text = "What now?";
            await view.SendChatAsync();
            Assert.Equal("What now?", view.ChatBox.Text);

            view.ChatBox.Text = "A draft";
            await view.SendChatAsync("Suggested");
            Assert.Equal("A draft", view.ChatBox.Text);

            // The terms come first, and then the question they held up.
            hub.StreamFailure = HttpStatusCode.Forbidden;
            await view.SendChatAsync("Suggested");
            Assert.Equal("A draft", view.ChatBox.Text);
            hub.StreamFailure = null;
            await view.RunActionAsync(Assert.IsType<HubContent>(view.DataContext).Blocks.OfType<HubButtons>().Single().Actions[0]);
            await DrainAsync();
            Assert.Contains("Suggested", LastQuestion(hub));
            Assert.Equal("A draft", view.ChatBox.Text);
        });

        [Theory]
        [InlineData("Import it\n\n[File attached]", "Import it")]
        [InlineData("Import it\n\n[Fichier joint]", "Import it")]
        [InlineData("Compare [these]", "Compare [these]")]
        [InlineData("Compare these:\n\n[Hades, Portal]", "Compare these:\n\n[Hades, Portal]")]
        [InlineData("One\n\n[two]\nthree]", "One\n\n[two]\nthree]")]
        public void AReusedQuestion_LeavesOutTheFileNote(string message, string question) => Assert.Equal(question, GsHubPages.WithoutFileNote(message));

        [Fact]
        public void AReusedQuestion_LeavesOutTheFileNote_OfEveryLanguage() {
            foreach (var file in System.IO.Directory.GetFiles(System.IO.Path.Combine(AppContext.BaseDirectory, "Localization"), "*.xaml")) {
                using var language = PlayniteLanguage.Use(System.IO.Path.GetFileNameWithoutExtension(file));
                Assert.Equal("Import it", GsHubPages.WithoutFileNote($"Import it\n\n[{Loc.hub_chat_file_attached()}]"));
            }
        }

        [Fact]
        public async Task ATooLargeGroup_HasNoActions() {
            var hub = Hub();
            var nodes = Enumerable.Range(1, 201).Select(i => $$"""{"id":"game_{{i}}","type":"game","label":"Game {{i}}","genre":"RPG","timePlayed":0}""");
            hub.Answers["hub/graph"] = $$$"""{"graphData":{"nodes":[{{{string.Join(",", nodes)}}}],"links":[]}}""";
            var query = new HubQuery();
            var group = Assert.Single((await LoadAsync(hub, "universe", query)).Blocks.OfType<HubUniverse>().Single().Groups);
            Assert.Empty(group.Actions);
            await group.Open!.Run(CancellationToken.None);
            Assert.Equal(nameof(Loc.hub_scope_limit), Rows(await query.Current.Load!(hub, query.Current, CancellationToken.None))[0].Detail);
        }

        [Fact]
        public void AMonth_IsAskedAboutWithItsPeriod() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["hub/workspace"] = """{"revision":1,"value":{"version":1,"goals":[]}}""";
            hub.Answers["hub/wrapped"] = """{"earliestMonth":"2026-01","from":"2026-02-01T00:00:00.000Z","to":"2026-03-01T00:00:00.000Z","current":{"hours":12,"topGames":[{"gameId":8,"title":"Hades","hours":12}]}}""";
            var view = NativeView(hub);
            view.Navigate("wrapped");
            view.Query.Set("view", "month");
            view.Query.Set("month", "2026-02");
            await view.ShowPageAsync();
            var ask = Rows(Assert.IsType<HubContent>(view.DataContext)).SelectMany(r => r.Actions ?? []).Single(a => a.Label == nameof(Loc.hub_scope_ask));
            await view.RunActionAsync(ask);
            await DrainAsync();
            await view.SendChatAsync("What now?");
            Assert.Contains("\"scope\":{\"gameIds\":[8],\"from\":\"2026-02-01T00:00:00.000Z\",\"to\":\"2026-03-01T00:00:00.000Z\"}", LastQuestion(hub));
        });

        [Fact]
        public void ASavedConversation_KeepsItsScope_AndANewOneHasNone() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["hub/ai-chat/conversations/c1"] = """{"data":{"scope":{"gameIds":[8],"source":null},"messages":[{"role":"user","content":"Hi"}]}}""";
            var view = await OpenChatAsync(hub);
            await view.RunActionAsync(Assert.IsType<HubAction>(Assert.Single(view.ChatRecent.Items)));
            Assert.Equal(nameof(Loc.hub_scope_title), view.ChatScopeTitle.Text);
            await view.SendChatAsync("What now?");
            Assert.Contains("\"scope\":{\"gameIds\":[8]}", LastQuestion(hub));

            Click(view.NewChatButton);
            await DrainAsync();
            Assert.Equal(Visibility.Collapsed, view.ChatScopeCard.Visibility);
        });
    }
}
