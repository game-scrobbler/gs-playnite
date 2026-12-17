using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite.SDK;
using Playnite.SDK.Events;
using Sentry;

namespace GsPlugin.Services {
    /// <summary>
    /// Handles URI requests for automatic account linking functionality.
    /// This service manages deep link processing from web applications.
    /// </summary>
    public class GsUriHandler {
        private readonly IPlayniteAPI _playniteApi;
        private readonly GsAccountLinkingService _linkingService;
        private static readonly ILogger _logger = LogManager.GetLogger();

        public GsUriHandler(IPlayniteAPI playniteApi, GsAccountLinkingService linkingService) {
            _playniteApi = playniteApi ?? throw new ArgumentNullException(nameof(playniteApi));
            _linkingService = linkingService ?? throw new ArgumentNullException(nameof(linkingService));
        }

        /// <summary>
        /// Registers the URI handler for automatic account linking.
        /// </summary>
        public void RegisterUriHandler() {
            try {
                _playniteApi.UriHandler.RegisterSource("gamescrobbler", HandleUriRequest);
                GsLogger.Info("Successfully registered URI handler for playnite://gamescrobbler links");

                GsSentry.AddBreadcrumb(
                    message: "URI handler registered",
                    category: "initialization"
                );
            }
            catch (Exception ex) {
                GsLogger.Error("Failed to register URI handler", ex);
                GsSentry.CaptureException(ex, "Failed to register URI handler");
            }
        }

        /// <summary>
        /// Handles URI requests for automatic account linking.
        /// Expected format: playnite://gamescrobbler/link/[token]
        /// Optional query param: ?expires_at=[unix_seconds]
        /// </summary>
        /// <param name="args">URI arguments containing the token</param>
        private async void HandleUriRequest(PlayniteUriEventArgs args) {
            try {
                if (GsDataManager.IsTrackingPaused) {
                    GsLogger.Info("URI request ignored: tracking is paused");
                    return;
                }

                GsLogger.Info($"Received URI request with {args.Arguments.Length} arguments");

                // Log the arguments for debugging (mask sensitive token values)
                for (int i = 0; i < args.Arguments.Length; i++) {
                    string logValue = args.Arguments[i];

                    // Mask token values (argument after "link" command)
                    if (i == 1 && args.Arguments.Length >= 2 && args.Arguments[0].Equals("link", StringComparison.OrdinalIgnoreCase)) {
                        logValue = logValue.Length > 4 ? logValue.Substring(0, 4) + "****" : "****";
                    }

                    GsLogger.Info($"Argument {i}: {logValue}");
                }

                // Expected format: playnite://gamescrobbler/link/[token]
                // or: playnite://gamescrobbler/link/[token]?expires_at=[unix_seconds]
                if (args.Arguments.Length >= 2 && args.Arguments[0].Equals("link", StringComparison.OrdinalIgnoreCase)) {
                    string rawToken = args.Arguments[1];

                    // Parse optional expires_at query param from the token argument
                    string token = rawToken;
                    DateTimeOffset? expiresAt = null;
                    int qIndex = rawToken.IndexOf('?');
                    if (qIndex >= 0) {
                        token = rawToken.Substring(0, qIndex);
                        expiresAt = ParseExpiresAt(rawToken.Substring(qIndex + 1));
                    }

                    if (string.IsNullOrWhiteSpace(token)) {
                        HandleEmptyToken();
                        return;
                    }

                    // expires_at is a UX hint only — server is authoritative.
                    // Log if it looks expired but still attempt verification.
                    if (expiresAt.HasValue && DateTimeOffset.UtcNow >= expiresAt.Value) {
                        GsLogger.Info("Deep link expires_at suggests token may have expired; proceeding with server verification");
                    }

                    // For unlinked installs, ask for explicit confirmation before binding this PC
                    // to whatever account the deep-link token belongs to. For already-linked
                    // installs, verify with the server first: the server returns 200 for the same
                    // account (idempotent) and refuses a different account with 409 Conflict
                    // without modifying the existing link.
                    if (!GsDataManager.IsAccountLinked && !ConfirmLinking()) {
                        // Without this, any deep link (from any website, not necessarily one
                        // the user just visited) would silently link this install to whatever
                        // account the token belongs to — including an attacker's account.
                        GsLogger.Info("User declined account linking confirmation for unlinked install");
                        return;
                    }

                    LogLinkingStarted();

                    // Attempt to link the account
                    await ProcessAutomaticLinking(token);
                }
                else {
                    HandleInvalidUriFormat(args.Arguments.Length);
                }
            }
            catch (Exception ex) {
                HandleUriRequestException(ex);
            }
        }

        /// <summary>
        /// Parses the expires_at value from a query string (e.g. "expires_at=1711459200").
        /// Returns null if the param is missing or unparseable.
        /// </summary>
        private static DateTimeOffset? ParseExpiresAt(string queryString) {
            try {
                const string prefix = "expires_at=";
                int start = queryString.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
                if (start < 0) return null;

                string value = queryString.Substring(start + prefix.Length);
                int ampIndex = value.IndexOf('&');
                if (ampIndex >= 0) value = value.Substring(0, ampIndex);

                if (long.TryParse(value, out long unixSeconds)) {
                    return DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
                }
            }
            catch (Exception ex) {
                GsLogger.Warn($"Failed to parse expires_at from deep link: {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// Processes automatic account linking using the provided token.
        /// </summary>
        /// <param name="token">The linking token from the web app</param>
        private const int MaxLinkRetries = 3;

        private async Task ProcessAutomaticLinking(string token) {
            for (int attempt = 0; attempt < MaxLinkRetries; attempt++) {
                try {
                    var result = await _linkingService.LinkAccountAsync(token, LinkingContext.AutomaticUri);

                    if (result.Success) {
                        if (result.AlreadyLinkedToSameAccount) {
                            _playniteApi?.Dialogs?.ShowMessage(
                                GsAccountLinkingService.FormatAlreadyLinkedSameAccountMessage(result.DisplayName),
                                GsLocalization.Get("LOCGsPluginAlreadyLinkedTitle", "Account Already Linked"),
                                MessageBoxButton.OK,
                                MessageBoxImage.Information);
                            return;
                        }

                        var successBody = !string.IsNullOrWhiteSpace(result.DisplayName)
                            ? GsLocalization.Format("LOCGsPluginLinkSuccessDialogNamedBody", "This PC is now linked to {0}.", result.DisplayName)
                            : GsLocalization.Get("LOCGsPluginLinkSuccessDialogBody", "Your GameScrobbler account is now linked to this PC.");

                        _playniteApi?.Dialogs?.ShowMessage(
                            successBody,
                            GsLocalization.Get("LOCGsPluginLinkSuccessDialogTitle", "Account Linking Success"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                        return;
                    }

                    if (result.IsAlreadyLinkedConflict) {
                        _playniteApi?.Dialogs?.ShowMessage(
                            GsAccountLinkingService.FormatAlreadyLinkedConflictMessage(GsDataManager.Data.LinkedUserName),
                            GsLocalization.Get("LOCGsPluginAlreadyLinkedTitle", "Account Already Linked"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                        return;
                    }

                    if (result.IsTokenExpiry) {
                        OfferOpenLinkingPage();
                        return;
                    }

                    if (result.IsNetworkError) {
                        bool isLastAttempt = attempt == MaxLinkRetries - 1;
                        if (isLastAttempt) {
                            _playniteApi?.Dialogs?.ShowMessage(
                                GsLocalization.Format("LOCGsPluginLinkFailedRetriesBody", "Account linking failed after multiple attempts:\n{0}\n\nPlease try again later.", result.ErrorMessage),
                                GsLocalization.Get("LOCGsPluginLinkFailedDialogTitle", "Account Linking Failed"),
                                MessageBoxButton.OK,
                                MessageBoxImage.Error);
                            return;
                        }

                        var retry = _playniteApi?.Dialogs?.ShowMessage(
                            GsLocalization.Format("LOCGsPluginLinkFailedNetworkBody", "Account linking failed due to a network error:\n{0}\n\nWould you like to retry?", result.ErrorMessage),
                            GsLocalization.Get("LOCGsPluginLinkFailedRetryDialogTitle", "Account Linking Failed — Retry?"),
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning);
                        if (retry != MessageBoxResult.Yes) {
                            return;
                        }

                        // Loop continues to next attempt
                    }
                    else {
                        _playniteApi?.Dialogs?.ShowMessage(
                            GsLocalization.Format("LOCGsPluginLinkFailedBody", "Account linking failed: {0}", result.ErrorMessage),
                            GsLocalization.Get("LOCGsPluginLinkFailedDialogTitle", "Account Linking Failed"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                        return;
                    }
                }
                catch (Exception ex) {
                    HandleLinkingException(ex);
                    return;
                }
            }
        }

        /// <summary>
        /// Asks the user to confirm linking before an unlinked install is bound to whatever
        /// GameScrobbler account the deep-link token belongs to. A deep link can come from any
        /// website, not just one the user just interacted with on gamescrobbler.com, so this is
        /// the only checkpoint before the install starts sending its play data to that account.
        /// </summary>
        private bool ConfirmLinking() {
            var answer = _playniteApi?.Dialogs?.ShowMessage(
                GsLocalization.Get("LOCGsPluginConfirmLinkingBody", "A website is requesting to link this Playnite installation to a GameScrobbler account.\n\nOnly continue if you just clicked \"Link Playnite\" on gamescrobbler.com yourself."),
                GsLocalization.Get("LOCGsPluginConfirmLinkingTitle", "Confirm Account Linking"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            return answer == MessageBoxResult.Yes;
        }

        /// <summary>
        /// Offers to open the linking page in the browser when a token has expired.
        /// </summary>
        private void OfferOpenLinkingPage() {
            var answer = _playniteApi?.Dialogs?.ShowMessage(
                GsLocalization.Get("LOCGsPluginTokenExpiredDialogBody", "Your link token has expired.\n\nWould you like to open the linking page to get a new one?"),
                GsLocalization.Get("LOCGsPluginTokenExpiredDialogTitle", "Token Expired"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (answer == MessageBoxResult.Yes) {
                try {
                    var installId = GsDataManager.Data.InstallID;
                    var url = $"https://gamescrobbler.com/link?install_id={installId}";
                    Process.Start(new ProcessStartInfo {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex) {
                    GsLogger.Error("Failed to open linking page", ex);
                }
            }
        }

        /// <summary>
        /// Handles empty token scenario.
        /// </summary>
        private void HandleEmptyToken() {
            GsLogger.Warn("Empty token received in URI request");
            _playniteApi?.Dialogs?.ShowMessage(
                GsLocalization.Get("LOCGsPluginInvalidLinkingToken", "Invalid linking token received."),
                GsLocalization.Get("LOCGsPluginLinkFailedDialogTitle", "Account Linking Failed"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning
            );
        }

        /// <summary>
        /// Handles exceptions during the linking process.
        /// </summary>
        /// <param name="ex">The exception that occurred</param>
        private void HandleLinkingException(Exception ex) {
            GsLogger.Error("Exception during automatic linking", ex);
            GsSentry.CaptureException(ex, "Exception during automatic linking via URI handler");

            _playniteApi?.Dialogs?.ShowMessage(
                GsLocalization.Format("LOCGsPluginLinkingErrorFormat", $"Error during linking: {ex.Message}", ex.Message),
                GsLocalization.Get("LOCGsPluginLinkFailedDialogTitle", "Account Linking Failed"),
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }

        /// <summary>
        /// Handles invalid URI format scenario.
        /// </summary>
        /// <param name="argumentCount">Number of arguments received</param>
        private static void HandleInvalidUriFormat(int argumentCount) {
            GsLogger.Warn($"Invalid URI format. Expected 'link/[token]', received {argumentCount} arguments");
        }

        /// <summary>
        /// Logs that linking has started. Not a UI dialog — the user already confirmed via
        /// ConfirmLinking() (or ShouldProceedWithRelinking() for an existing link) above.
        /// </summary>
        private static void LogLinkingStarted() {
            GsLogger.Info("Account linking initiated via URI handler");
        }

        /// <summary>
        /// Handles general URI request exceptions.
        /// </summary>
        /// <param name="ex">The exception that occurred</param>
        private void HandleUriRequestException(Exception ex) {
            GsLogger.Error("Unexpected error handling URI request", ex);
            GsSentry.CaptureException(ex, "Unexpected error handling URI request");

            // Null check to prevent cascading exceptions
            if (_playniteApi?.Dialogs != null) {
                _playniteApi.Dialogs.ShowMessage(
                    GsLocalization.Format("LOCGsPluginUnexpectedUriErrorFormat", $"Unexpected error processing URI request: {ex.Message}", ex.Message),
                    GsLocalization.Get("LOCGsPluginErrorDialogTitle", "Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
