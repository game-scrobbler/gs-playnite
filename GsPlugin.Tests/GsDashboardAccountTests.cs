#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>The social and account pages of the native dashboard.</summary>
    public partial class GsDashboardTests {
        private static async Task<HubContent> RunAsync(FakeHub hub, HubQuery query, HubAction action) {
            Assert.Null(await action.Run(CancellationToken.None));
            return await query.Current.Load!(hub, query.Current, CancellationToken.None);
        }

        private static HubAction ActionOf(HubRow row, string label) => row.Actions!.Single(a => a.Label == label);

        private static HubAction ButtonOf(HubContent content, string label) =>
            content.Blocks.OfType<HubButtons>().SelectMany(b => b.Actions).Single(a => a.Label == label);

        [Theory]
        [InlineData("""{"integration":{"health":"reconnect"}}""", "Reconnect")]
        [InlineData("""{"integration":{"health":"error"}}""", "Error")]
        [InlineData("""{"integration":{"health":"paused"}}""", "Paused")]
        [InlineData("""{"integration":{"health":"retired"}}""", "Retired")]
        [InlineData("""{"integration":{"health":"stale"}}""", "Stale")]
        [InlineData("""{"integration":{"health":"synced"}}""", "Synced")]
        [InlineData("""{"integration":{"health":"something new"}}""", "Connected")]
        [InlineData("{}", "Connected")]
        public void Account_SaysHowItIsDoing(string json, string expected) =>
            Assert.Equal(expected, GsHubPages.HealthOf(JsonDocument.Parse(json).RootElement).ToString());

        [Fact]
        public async Task Accounts_ShowWhatNeedsTheUserFirst_AndSyncTheRest() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["accounts"] = """
                {"connectedAccounts":[
                    {"id":"ok","providerId":"gog","name":"fine","integration":{"health":"synced"}},
                    {"id":"pc","providerId":"playnite","label":"Old PC","integration":{"health":"retired"}},
                    {"id":"out","providerId":"steam","name":"signed out","integration":{"health":"reconnect"}}]}
                """;
            var content = await LoadAsync(hub, "settings");
            var rows = content.Blocks.OfType<HubRows>().First().Rows;
            Assert.Equal(["signed out", "fine", "Old PC"], rows.Select(r => r.Title));
            Assert.DoesNotContain(rows[0].Actions!, a => a.Label == nameof(Loc.hub_account_sync));

            hub.Answers["accounts/pc/settings"] = "{}";
            Assert.Null(await ActionOf(rows[2], nameof(Loc.hub_account_resume)).Run(CancellationToken.None));
            Assert.Equal(("PATCH accounts/pc/settings", """{"retired":false}"""), hub.Requests[^1]);

            hub.Requests.Clear();
            hub.Answers["accounts/ok/sync"] = "{}";
            Assert.Null(await ButtonOf(content, nameof(Loc.hub_account_sync_all)).Run(CancellationToken.None));
            Assert.Equal("POST accounts/ok/sync", Assert.Single(hub.Requests).request);
        }

        [Fact]
        public async Task SteamAccount_KeepsTheServersDefaults() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var query = new HubQuery();
            var form = (await RunAsync(hub, query, ActionOf(Rows(await LoadAsync(hub, "settings", query))[0], nameof(Loc.hub_edit)))).Blocks.OfType<HubForm>().Single();
            hub.Answers["accounts/a1/settings"] = "{}";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Equal(("PATCH accounts/a1/settings", """{"label":null,"privacy_level":"public","include_dlc":false,"track_achievements":true}"""), hub.Requests[^1]);
        }

        [Fact]
        public async Task Data_DeletesOnlyAfterAQuestion() {
            var hub = Hub();
            hub.Answers["accounts/disconnected"] = """{"accounts":[{"integrationId":"old","providerId":"steam","displayName":"me"}]}""";
            var content = await LoadAsync(hub, "settings", Query("section", "data"));
            var delete = ActionOf(Rows(content).Single(r => r.Title == "me"), nameof(Loc.hub_delete));
            Assert.NotNull(delete.Confirm);
            await delete.Run(CancellationToken.None);
            Assert.Equal("DELETE accounts/old?deleteData=true", hub.Requests[^1].request);
        }

        [Fact]
        public async Task Profile_SendsOnlyTheSourceThatChanged() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["profile/identity-sources"] = """{"identitySources":{"displayNameSource":"steam","avatarSource":"steam"}}""";
            hub.Answers["profile/identity"] = "{}";
            var form = (await LoadAsync(hub, "settings", Query("section", "profile"))).Blocks.OfType<HubForm>().First();
            form.Fields[1].Choice = "gog";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Equal(("PUT profile/identity", """{"avatarSource":"gog"}"""), hub.Requests[^1]);
        }

        [Fact]
        public async Task Layout_PinsATab() {
            var hub = Hub();
            hub.Answers["planning"] = """{"revision":3,"value":{"version":1,"pinned":["stats"]}}""";
            var rows = Rows(await LoadAsync(hub, "settings", Query("section", "layout")));
            Assert.Equal(nameof(Loc.hub_unpin), rows.Single(r => r.Value != null).Actions![0].Label);
            await ActionOf(rows.Single(r => r.Title == nameof(Loc.hub_tab_library)), nameof(Loc.hub_pin)).Run(CancellationToken.None);
            Assert.Equal("""{"section":"navigation","revision":3,"value":{"version":1,"pinned":["stats","library"]}}""", hub.Requests[^1].body);
        }

        /// <summary>What the action puts on the clipboard.</summary>
        private static async Task<string?> CopyAsync(HubAction action) {
            var before = GsHubShell.SetClipboard;
            string? copied = null;
            GsHubShell.SetClipboard = text => copied = text;
            try {
                Assert.Null(await action.Run(CancellationToken.None));
                return copied;
            }
            finally {
                GsHubShell.SetClipboard = before;
            }
        }

        [Fact]
        public async Task NowPlaying_HasNoTab_OnceItIsRefused() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var query = Query("section", "playing");
            async Task<bool> HasTabAsync() => (await LoadAsync(hub, "settings", query)).Filters[0].Options.Any(o => o.Value == "playing");
            Assert.True(await HasTabAsync());

            hub.Override = path => path == "home/now-playing" ? Task.FromResult(new HubResponse(403, default)) : null;
            await LoadAsync(hub, "home");
            Assert.False(await HasTabAsync());

            hub.Override = null;
            hub.Answers["home/now-playing"] = "{}";
            await LoadAsync(hub, "home");
            Assert.True(await HasTabAsync());
        }

        [Fact]
        public async Task NowPlaying_CopiesTheChosenLook() {
            using var language = PlayniteLanguage.Use("de_DE");
            var query = Query("section", "playing");
            query.Set("embedTheme", "light");
            query.Set("embedLayout", "compact");
            var content = await LoadAsync(Hub(), "settings", query);
            const string Link = "https://api.gamescrobbler.com/api/v1/public/now-playing/t";
            Assert.Equal($"{Link}.png?theme=light&layout=compact&lang=de", await CopyAsync(ButtonOf(content, Loc.hub_playing_copy_image())));
            Assert.Equal($"[img]{Link}.png?theme=light&layout=compact&lang=de[/img]", await CopyAsync(content.Blocks.OfType<HubButtons>().Single().Actions[3]));
            Assert.Equal(
                $"<img src=\"{Link}.svg?theme=light&amp;layout=compact&amp;lang=de\" alt=\"Spielt gerade\" width=\"320\" height=\"40\" />",
                await CopyAsync(content.Blocks.OfType<HubButtons>().Single().Actions[2]));
            Assert.Equal(Link, await CopyAsync(content.Blocks.OfType<HubButtons>().Single().Actions[4]));
        }

        [Theory]
        [InlineData("ai", "authorized-apps")]
        [InlineData("data", "data")]
        [InlineData("profile", "email")]
        public async Task WhatIsDoneOnTheWebsite_HasALinkToItsPage(string section, string page) {
            using var temp = TempPluginDir.CreateWithDataManager();
            GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone");
            var hub = Hub();
            var opened = new List<string>();
            var previous = GsHubShell.OpenUrl;
            GsHubShell.OpenUrl = opened.Add;
            try {
                var open = (await LoadAsync(hub, "settings", Query("section", section))).Blocks.OfType<HubButtons>().SelectMany(b => b.Actions).Single(a => a.Label == nameof(Loc.hub_open_website));
                hub.Requests.Clear();
                await open.Run(CancellationToken.None);
            }
            finally {
                GsHubShell.OpenUrl = previous;
            }

            Assert.Equal([$"https://gamescrobbler.com/dashboard/hub/settings/{page}"], opened);
            Assert.Empty(hub.Requests);
        }

        [Theory]
        [InlineData("""{"eligible":true,"state":"verified","email":"me@example.com"}""", "me@example.com")]
        [InlineData("""{"eligible":true,"state":"placeholder"}""", nameof(Loc.hub_account_email_none))]
        [InlineData("""{"eligible":false}""", null)]
        public async Task Email_IsShownWhenThereIsOne(string answer, string? expected) {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["profile/email"] = answer;
            var content = await LoadAsync(hub, "settings", Query("section", "profile"));
            Assert.Equal(expected, content.Blocks.OfType<HubRows>().SingleOrDefault(b => b.Title == nameof(Loc.hub_account_email))?.Rows[0].Title);
        }

        [Fact]
        public async Task Friends_CombineTheFriendsListAndTheLibraries() {
            var hub = Hub();
            hub.Answers["friends"] = """{"friends":{"total":2,"items":[{"platformId":"1","displayName":"Ana","platform":"steam","friendSince":"2020-01-01T00:00:00Z"},{"platformId":"2","displayName":"Ben","platform":"steam"}]}}""";
            hub.Answers["friends/games"] = """{"friends":[{"steamId":"2","displayName":"ben","sharedGames":7},{"steamId":"3","displayName":"Cem","sharedGames":9}]}""";
            var query = new HubQuery();
            var content = await LoadAsync(hub, "social", query);
            Assert.Equal(["Cem", "Ben", "Ana"], Rows(content).Select(r => r.Title));
            Assert.Null(Rows(content)[2].Open);

            query.Search = "be";
            Assert.Equal("Ben", Assert.Single(Rows(await LoadAsync(hub, "social", query))).Title);
        }

        [Fact]
        public async Task Leaderboard_KeepsTheRanksWhileSearching() {
            var hub = Hub();
            hub.Answers["friends/leaderboard"] = """
                {"scope":null,"entries":[
                 {"steamId":"2","displayName":"Ben","totalPlaytimeSec":7200,"isCurrentUser":false},
                 {"steamId":null,"platform":"xbox","displayName":"Cem","totalPlaytimeSec":3600,"isCurrentUser":false},
                 {"steamId":"1","displayName":"Ana","totalPlaytimeSec":60,"isCurrentUser":true}]}
                """;
            var query = Query("view", "leaderboard");
            var rows = Rows(await LoadAsync(hub, "social", query));
            Assert.Equal(["1. Ben", "2. Cem", "3. Ana"], rows.Select(r => r.Title));
            Assert.Equal([null, "Xbox", null], rows.Select(r => r.Detail));
            Assert.Equal(nameof(Loc.hub_social_leaderboard_you), Assert.Single(rows.SelectMany(r => r.Badges)).Text);

            query.Search = "ana";
            Assert.Equal("3. Ana", Assert.Single(Rows(await LoadAsync(hub, "social", query))).Title);
        }

        [Fact]
        public async Task Leaderboard_WithoutFriends_SaysHowToGetThem() {
            var hub = Hub();
            hub.Answers["friends/leaderboard"] = """{"entries":[{"steamId":"1","displayName":"Ana","totalPlaytimeSec":60,"isCurrentUser":true}]}""";
            var content = await LoadAsync(hub, "social", Query("view", "leaderboard"));
            Assert.Equal(nameof(Loc.hub_social_leaderboard_none), Assert.Single(content.Blocks.OfType<HubStart>()).Title);
        }

        [Fact]
        public async Task Friend_ShowsEveryGameInCommon() {
            var hub = Hub();
            hub.Answers["friends/games"] = """
                {"friends":[{"steamId":"2","displayName":"Ben","sharedGames":2}],"total":900,"sharedTotal":2,
                 "games":[{"gameId":1,"title":"Theirs","playtimeHours":5}],
                 "sharedGames":[{"gameId":8,"title":"Hades","playtimeHours":3,"userPlaytimeHours":4},{"gameId":7,"title":"Portal","playtimeHours":1}]}
                """;
            var query = new HubQuery();
            var both = await RunAsync(hub, query, Rows(await LoadAsync(hub, "social", query))[0].Open!);
            Assert.Equal(["Hades", "Portal"], Rows(both).Select(r => r.Title));
        }

        [Fact]
        public async Task Coop_TreatsUnknownAsNeitherYesNorNo_AndSavesTheGroup() {
            var hub = Hub();
            hub.Answers["friends/games"] = """{"friends":[{"steamId":"1","displayName":"Ana"},{"steamId":"2","displayName":"Ben"}]}""";
            hub.Answers["friends/coop"] = """{"partySize":3,"games":[{"gameId":1,"title":"Yes","onlineCoop":true},{"gameId":2,"title":"No","onlineCoop":false},{"gameId":3,"title":"Unsure","onlineCoop":null}]}""";
            hub.Answers["planning"] = """{"revision":0,"value":null}""";
            var query = Query("view", "coop");
            query.Set("party", "1,2");
            async Task<string[]> Games() => (await LoadAsync(hub, "social", query)).Blocks.OfType<HubRows>().First().Rows.Select(r => r.Title).ToArray();
            Assert.Equal(["Yes", "No", "Unsure"], await Games());
            query.Set("mode", "unknown");
            Assert.Equal(["Yes", "Unsure"], await Games());
            query.Set("mode", "online");
            Assert.Equal(["Yes"], await Games());

            var form = (await RunAsync(hub, query, ButtonOf(await LoadAsync(hub, "social", query), nameof(Loc.hub_coop_save)))).Blocks.OfType<HubForm>().Single();
            Assert.Equal("Ana, Ben", form.Fields[0].Text);
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            var saved = JsonDocument.Parse(hub.Requests[^1].body).RootElement.At("value").Items("shortlists").Single();
            Assert.Equal("""["1","2"]""", saved.At("friendIds").GetRawText());
            Assert.Equal("[1]", saved.At("gameIds").GetRawText());
            Assert.True(Guid.TryParse(saved.Str("id"), out _));
        }

        [Fact]
        public async Task Coop_SavesOnlyTheChosenGames_AlsoAfterASearch() {
            var hub = Hub();
            hub.Answers["friends/games"] = """{"friends":[{"steamId":"1","displayName":"Ana"},{"steamId":"2","displayName":"Ben"}]}""";
            hub.Answers["friends/coop"] = """{"partySize":3,"games":[{"gameId":1,"title":"One"},{"gameId":2,"title":"Two"},{"gameId":3,"title":"Three"}]}""";
            hub.Answers["planning"] = """{"revision":0,"value":{"version":1,"shortlists":[{"id":"s","name":"Old","friendIds":["1","2"],"gameIds":[2]}]}}""";
            var query = Query("view", "coop");
            query.Set("party", "1,2");
            var save = await RunAsync(hub, query, ButtonOf(await LoadAsync(hub, "social", query), nameof(Loc.hub_coop_save)));
            Assert.All(Rows(save), r => Assert.True(r.IsSelected));

            ButtonOf(save, nameof(Loc.hub_select_none)).Local!();
            Assert.Equal(nameof(Loc.hub_select_missing), await save.Blocks.OfType<HubForm>().Single().Submit.Run(CancellationToken.None));

            var form = query.Current;
            Rows(save).Single(r => r.Title == "One").Open!.Local!();
            form.Search = "three";
            save = await form.Load!(hub, form, CancellationToken.None);
            Assert.Single(Rows(save)).Open!.Local!();
            Assert.Null(await save.Blocks.OfType<HubForm>().Single().Submit.Run(CancellationToken.None));
            Assert.Equal("[1,3]", JsonDocument.Parse(hub.Requests[^1].body).RootElement.At("value").Items("shortlists").Last().At("gameIds").GetRawText());

            // A saved group shows its games, and can be extended with the others.
            query.Set("shortlist", "s");
            var opened = await LoadAsync(hub, "social", query);
            Assert.Equal(["Two"], opened.Blocks.OfType<HubRows>().First().Rows.Select(r => r.Title));
            save = await RunAsync(hub, query, ButtonOf(opened, nameof(Loc.hub_coop_save)));
            Assert.Equal([false, true, false], Rows(save).Select(r => r.IsSelected));
        }
    }
}
