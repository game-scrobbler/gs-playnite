#nullable enable annotations
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>The account forms, and what the pages say while something is not set up.</summary>
    public partial class GsDashboardTests {
        private const string IdentityUrl = "/api/accounts/identity";
        private const string OnlySteam = """{"connectedAccounts":[{"id":"a1","providerId":"steam"}]}""";

        private static async Task<HubForm?> ProfileFormAsync(FakeHub hub, string title) =>
            (await LoadAsync(hub, "settings", Query("section", "profile"))).Blocks.OfType<HubForm>().SingleOrDefault(f => f.Title == title);

        private static FakeHub HubWithSources(string sources) {
            var hub = Hub();
            hub.Answers["/api/accounts/identity-sources"] = $$"""{"identitySources":{{sources}}}""";
            hub.Answers[IdentityUrl] = "{}";
            return hub;
        }

        [Theory]
        [InlineData(true, nameof(Loc.hub_achievements_start_hint))]
        [InlineData(false, nameof(Loc.hub_achievements_start_off))]
        public async Task NoAchievements_SaysWhatIsMissing(bool isSyncOn, string expected) {
            using var temp = TempPluginDir.CreateWithDataManager();
            GsDataManager.MutateAndSave(d => d.SyncAchievements = isSyncOn);
            var hub = Hub();
            hub.Answers["hub/achievements"] = "{}";
            var start = Assert.IsType<HubStart>(Assert.Single((await LoadAsync(hub, "achievements")).Blocks));
            Assert.Equal(expected, start.Text);
        }

        [Theory]
        [InlineData("""{"enabled":true,"hasSteamAccount":true}""", """{"enabled":true,"hasGogAccount":false}""", "Steam")]
        [InlineData("""{"enabled":true,"hasSteamAccount":false}""", """{"enabled":true}""", "GOG")]
        [InlineData("""{"enabled":true}""", """{"enabled":true}""", "Steam,GOG")]
        [InlineData("""{"enabled":true,"hasSteamAccount":false}""", """{"enabled":true,"hasGogAccount":false}""", "")]
        public async Task WishlistHistory_IsOnlyForConnectedPlatforms(string steam, string gog, string expected) {
            var hub = Hub();
            hub.Answers["hub/steam-wishlist-history"] = steam;
            hub.Answers["hub/gog-wishlist-history"] = gog;
            var content = await LoadAsync(hub, "settings", Query("section", "data"));
            var block = content.Blocks.OfType<HubRows>().SingleOrDefault(b => b.Title == nameof(Loc.hub_data_wishlist));
            Assert.Equal(expected, string.Join(",", block?.Rows.Select(r => r.Title) ?? []));
            Assert.Equal(expected.Length == 0, block == null);
        }

        [Fact]
        public async Task Identity_SaysWhenNoSourceIsChosen_AndSavesNothingUntilOneIs() {
            var hub = HubWithSources("""{"displayNameSource":null,"avatarSource":null}""");
            var form = await ProfileFormAsync(hub, nameof(Loc.hub_profile_identity));
            Assert.NotNull(form);
            Assert.All(form.Fields, f => Assert.Equal(nameof(Loc.hub_none), f.Options!.Single(o => o.Value == f.Choice).Label));

            var sent = hub.Requests.Count;
            Assert.Equal(nameof(Loc.hub_nothing_saved), await form.Submit.Run(CancellationToken.None));
            Assert.Equal(sent, hub.Requests.Count);

            form.Fields[0].Choice = "steam";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Equal(($"PUT {IdentityUrl}", """{"displayNameSource":"steam"}"""), hub.Requests[^1]);
        }

        [Fact]
        public async Task Identity_ShowsASourceThatIsNoLongerConnected() {
            var hub = HubWithSources("""{"displayNameSource":"xbox","avatarSource":"steam"}""");
            var form = await ProfileFormAsync(hub, nameof(Loc.hub_profile_identity));
            Assert.NotNull(form);
            Assert.Equal(["Xbox", "Steam", "GOG"], form.Fields[0].Options!.Select(o => o.Label));
            Assert.Equal("xbox", form.Fields[0].Choice);
            Assert.Equal(["Steam", "GOG"], form.Fields[1].Options!.Select(o => o.Label));
        }

        [Theory]
        [InlineData("""{"displayNameSource":"steam","avatarSource":"steam"}""", false)]
        [InlineData("""{"displayNameSource":"steam","avatarSource":null}""", true)]
        public async Task Identity_IsOnlyShownWhenThereIsAChoice(string sources, bool isShown) {
            var hub = HubWithSources(sources);
            hub.Answers["/api/accounts/connected"] = OnlySteam;
            Assert.Equal(isShown, await ProfileFormAsync(hub, nameof(Loc.hub_profile_identity)) != null);
        }

        [Fact]
        public async Task Identity_IsNotShownWhenItsSourceIsUnknown() =>
            Assert.Null(await ProfileFormAsync(Hub(), nameof(Loc.hub_profile_identity)));

        [Theory]
        [InlineData("""{"handle":"me"}""", " me ")]
        [InlineData("""{"handle":"me"}""", "")]
        [InlineData("""{"handle":null,"canClaim":true}""", " ")]
        public async Task Handle_SavesNothingWithoutANewOne(string state, string entered) {
            var hub = Hub();
            hub.Answers["hub/handle"] = state;
            var form = await ProfileFormAsync(hub, nameof(Loc.hub_profile_handle_title));
            Assert.NotNull(form);
            form.Fields[0].Text = entered;
            var sent = hub.Requests.Count;
            Assert.Equal(nameof(Loc.hub_nothing_saved), await form.Submit.Run(CancellationToken.None));
            Assert.Equal(sent, hub.Requests.Count);

            form.Fields[0].Text = " new ";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Equal(("PUT hub/handle", """{"handle":"new"}"""), hub.Requests[^1]);
        }
    }
}
