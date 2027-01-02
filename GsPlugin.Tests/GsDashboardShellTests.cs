#nullable enable annotations
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>What surrounds the pages of the native dashboard.</summary>
    public partial class GsDashboardTests {
        private const string Activity = """
            {"version":1,"seen":{"roast":{"featureVersion":1,"content":{"roast":"2026-01-01T00:00:00Z"}},"lists":{"featureVersion":1,"content":{"integrations":"2026-01-01T00:00:00Z"}},
             "wrapped":{"featureVersion":1,"content":{}},"stats":{"featureVersion":1,"content":{}}},
             "current":{"roast":"2026-01-02T00:00:00Z","lists":"2026-01-02T00:00:00Z","social":"2026-01-02T00:00:00Z"}}
            """;

        [Theory]
        [InlineData("roast", true)]
        [InlineData("wrapped", true)]
        [InlineData("stats", false)]
        [InlineData("lists", false)]
        [InlineData("social", false)]
        public void News_AreOnlyForTabsTheUserHasOpened(string tab, bool expected) =>
            Assert.Equal(expected, HubNews.Has(JsonDocument.Parse(Activity).RootElement, tab));

        [Fact]
        public void Tabs_ShowPinsAndNews_AndRecordTheVisit() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["planning"] = """{"revision":1,"value":{"version":1,"pinned":["stats","gone","roast"]}}""";
            hub.Answers["home/tab-activity"] = Activity;
            hub.Answers["notifications/unread-count"] = """{"count":120}""";
            var view = NativeView(hub);
            await view.OnActivatedAsync();

            var pages = view.Navigation.Items.Cast<HubPage>().ToList();
            Assert.Equal(["stats", "roast", "home"], pages.Take(3).Select(p => p.Id));
            Assert.Equal(14, pages.Count);
            Assert.Equal("home", view.Page.Id);
            Assert.True(pages[1].HasNews);
            Assert.Equal("99+", view.UnreadCount.Text);

            view.Navigate("roast");
            await DrainAsync();
            Assert.False(pages[1].HasNews);
            Assert.Contains(("PUT home/tab-activity", """{"tab":"roast","featureVersion":1,"content":{"roast":"2026-01-02T00:00:00Z"}}"""), hub.Requests);
        });

        [Fact]
        public void Sync_ReloadsThePageOnceItIsDone() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["home/sync-status"] = """{"syncing":true,"providers":[{"providerId":"steam"}]}""";
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            Assert.Equal(Visibility.Visible, view.SyncBanner.Visibility);

            hub.Requests.Clear();
            await view.RefreshStatusAsync();
            Assert.DoesNotContain(hub.Requests, r => r.request.StartsWith("GET home/stats"));

            hub.Answers["home/sync-status"] = """{"syncing":false}""";
            await view.RefreshStatusAsync();
            Assert.Equal(Visibility.Collapsed, view.SyncBanner.Visibility);
            Assert.Contains(hub.Requests, r => r.request.StartsWith("GET home/stats"));
        });

        [Fact]
        public void AnotherAccount_ReplacesThePage() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            var shown = view.DataContext;
            hub.Requests.Clear();
            hub.ChangeAccount();
            await DrainAsync();
            await DrainAsync();
            Assert.Contains(hub.Requests, r => r.request.StartsWith("GET home/stats"));
            Assert.NotSame(shown, view.DataContext);

            view.Dispose();
            hub.Requests.Clear();
            hub.ChangeAccount();
            await DrainAsync();
            Assert.Empty(hub.Requests);
        });

        [Fact]
        public void FinishedRequests_CanBeFollowedByNewOnesAndByClosing() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub());
            await view.OnActivatedAsync();
            await Task.WhenAll(view.RefreshStatusAsync(), view.RefreshStatusAsync());
            await view.RefreshStatusAsync();

            view.ToggleFind(true);
            view.FindBox.Text = "wish";
            await Task.WhenAll(view.FindGamesAsync(), view.FindGamesAsync());
            Assert.Contains(view.FindList.Items.Cast<HubFind>(), f => f.Title == "Hades");
            view.ToggleFind(false);
            view.ToggleFind(true);
            view.Dispose();
            Assert.True(view.IsDisposed);
        });

        [Fact]
        public void Find_OpensAGameInTheLibrary() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = NativeView(Hub());
            await view.OnActivatedAsync();
            view.ToggleFind(true);
            view.FindBox.Text = "wish";
            await view.FindGamesAsync();
            Assert.Contains(view.FindList.Items.Cast<HubFind>(), f => f.Title == "Wishlist" && f.PageId == "lists");

            view.OpenFound(view.FindList.Items.Cast<HubFind>().Single(f => f.Title == "Hades"));
            await DrainAsync();
            Assert.Equal(Visibility.Collapsed, view.FindPanel.Visibility);
            Assert.Equal(("library", "Hades"), (view.Page.Id, view.Query.Title));
        });

        [Fact]
        public async Task Notifications_LinkOnlyToSecurePages() {
            var hub = Hub();
            hub.Answers["notifications"] = """
                {"total":3,"data":[
                    {"id":"1","is_read":false,"notification":{"title":"A","action_url":"/dashboard/hub"}},
                    {"id":"2","is_read":true,"notification":{"title":"B","action_url":"//evil.example","requires_acknowledge":true}},
                    {"id":"3","is_read":true,"notification":{"title":"C","action_url":"file:///C:/x.exe"}}]}
                """;
            var opened = string.Empty;
            var previous = GsHubShell.OpenUrl;
            GsHubShell.OpenUrl = url => opened = url;
            try {
                var rows = Rows(await GsHubPages.LoadNotificationsAsync(hub, new HubQuery(), CancellationToken.None));
                await rows[0].Actions![0].Run(CancellationToken.None);
                Assert.Equal("https://gamescrobbler.com/dashboard/hub", opened);
                Assert.Equal([nameof(Loc.hub_notifications_acknowledge)], rows[1].Actions!.Select(a => a.Label));
                Assert.Equal([nameof(Loc.hub_notifications_dismiss)], rows[2].Actions!.Select(a => a.Label));
            }
            finally {
                GsHubShell.OpenUrl = previous;
            }
        }

        [Fact]
        public void Chat_AsksAboutOnePlatform_AndMarksACutOffAnswer() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Events.AddRange(["""{"type":"token","token":"Play"}""", """{"type":"error","error":"x"}"""]);
            var view = NativeView(hub);
            view.Navigate("chat");
            await DrainAsync();
            Assert.Equal("Old chat", Assert.IsType<HubAction>(Assert.Single(view.ChatRecent.Items)).Label);
            Assert.Equal(3, view.ChatScope.Items.Count);

            view.ChatScope.SelectedValue = "gog";
            await view.SendChatAsync("What now?");
            Assert.Contains("\"scope\":{\"source\":\"gog\"}", hub.Requests.Last(r => r.request.StartsWith("STREAM")).body);
            var answer = view.ChatList.Items.Cast<GsNativeDashboardView.ChatMessage>().Last();
            Assert.Equal(("Play", true), (answer.Text, answer.IsIncomplete));
        });
    }
}
