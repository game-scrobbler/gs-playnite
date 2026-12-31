#nullable enable annotations
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite;

namespace GsPlugin.View {
    /// <summary>Who is signed in, for what must not carry over to another account on this PC.</summary>
    internal sealed record HubAccount(string? InstallId, int Generation, string? LinkedUserId) {
        public static HubAccount? Current =>
            GsDataManager.DataOrNull is { } data ? new HubAccount(data.InstallID, data.IdentityGeneration, data.LinkedUserId) : null;
    }

    /// <summary>
    /// Whether to show the covers of games with explicit adult content. The user has to say they
    /// are 18 or older, so they stay hidden until the answer for this account is known.
    /// </summary>
    internal static class GsAdultImages {
        internal const string PreferencesUrl = "/api/user/preferences";
        private const string Setting = "showAdultImages";

        /// <summary>Whose choice <see cref="_isOn"/> is.</summary>
        private static HubAccount? _account;
        private static bool _isOn;
        private static int _changes;

        /// <summary>Whether the choice of this account was read before.</summary>
        public static bool IsKnown => _account != null && _account == HubAccount.Current;
        public static bool Shows => _isOn && IsKnown;

        /// <summary>The choice has to be read again before anything is shown.</summary>
        internal static void Forget() => (_account, _isOn) = (null, false);

        internal static bool IsOn(JsonElement preferences) => preferences.Flag(Setting);

        /// <summary>Reads the saved choice. A failure leaves it as it is.</summary>
        /// <returns>Whether it is another one than before.</returns>
        public static async Task<bool> RefreshAsync(IGsHubClient hub, CancellationToken ct) {
            var account = HubAccount.Current;
            var changes = _changes;
            var response = await hub.SendAsync(HttpMethod.Get, PreferencesUrl, null, ct);

            // An answer can arrive after the user changed it here, or for the previous account.
            if (!response.IsSuccess || response.Body.ValueKind != JsonValueKind.Object || changes != _changes || account != HubAccount.Current) {
                return false;
            }

            var before = Shows;
            (_account, _isOn) = (account, IsOn(response.Body));
            return Shows != before;
        }

        public static HubAction Change(IGsHubClient hub, bool isOn) => new(isOn ? Loc.hub_turn_on() : Loc.hub_turn_off(), async ct => {
            var account = HubAccount.Current;
            var saved = await hub.SendAsync(HttpMethod.Get, PreferencesUrl, null, ct);
            if (!saved.IsSuccess) {
                return GsHubPages.DescribeRefusal(saved);
            }

            // These would be the preferences of the previous account.
            if (saved.Body.ValueKind != JsonValueKind.Object || account != HubAccount.Current) {
                return Loc.hub_error_change_failed();
            }

            // Sent back in full, because a preference that is left out is reset.
            var preferences = JsonObject.Create(saved.Body)!;
            preferences.Remove(Setting);
            if (isOn) {
                preferences[Setting] = true;
            }

            var response = await hub.SendAsync(HttpMethod.Put, PreferencesUrl, preferences, ct);
            if (!response.IsSuccess) {
                return GsHubPages.DescribeRefusal(response);
            }

            _changes++;
            (_account, _isOn) = (account, isOn);
            return null;
        });
    }
}
