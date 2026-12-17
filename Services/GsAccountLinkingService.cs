using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite.SDK;
using Sentry;

namespace GsPlugin.Services {
    /// <summary>
    /// Represents the context in which account linking is being performed.
    /// </summary>
    public enum LinkingContext {
        ManualSettings,    // From settings UI
        AutomaticUri      // From URI handler
    }

    /// <summary>
    /// Represents the result of an account linking operation.
    /// </summary>
    public class LinkingResult {
        public bool Success { get; set; }
        public string UserId { get; set; }
        public string DisplayName { get; set; }
        public bool AlreadyLinkedToSameAccount { get; set; }
        public string ErrorMessage { get; set; }
        public Exception Exception { get; set; }
        public LinkingContext Context { get; set; }

        /// <summary>
        /// True when the failure was caused by a network/connectivity problem rather than
        /// a server-side token rejection. Callers can use this to offer a retry action.
        /// </summary>
        public bool IsNetworkError { get; set; }

        /// <summary>
        /// True when the failure was caused by an expired or invalid link token.
        /// Callers can use this to offer contextual recovery (e.g. open linking page).
        /// </summary>
        public bool IsTokenExpiry { get; set; }

        /// <summary>
        /// True when the server rejected linking with 409 Conflict because this installation
        /// is already linked to a different GameScrobbler account.
        /// </summary>
        public bool IsAlreadyLinkedConflict { get; set; }

        public static LinkingResult CreateSuccess(
            string userId,
            LinkingContext context,
            string displayName = null,
            bool alreadyLinkedToSameAccount = false) {
            return new LinkingResult {
                Success = true,
                UserId = userId,
                DisplayName = displayName,
                AlreadyLinkedToSameAccount = alreadyLinkedToSameAccount,
                Context = context
            };
        }

        public static LinkingResult CreateError(
            string errorMessage,
            LinkingContext context,
            Exception exception = null,
            bool isNetworkError = false,
            bool isTokenExpiry = false,
            bool isAlreadyLinkedConflict = false) {
            return new LinkingResult {
                Success = false,
                ErrorMessage = errorMessage,
                Context = context,
                Exception = exception,
                IsNetworkError = isNetworkError,
                IsTokenExpiry = isTokenExpiry,
                IsAlreadyLinkedConflict = isAlreadyLinkedConflict
            };
        }
    }

    /// <summary>
    /// Service responsible for handling account linking functionality.
    /// Manages the process of linking Playnite plugin with GS user accounts.
    /// </summary>
    public class GsAccountLinkingService {
        private static readonly ILogger _logger = LogManager.GetLogger();
        private readonly IGsApiClient _apiClient;
        private readonly IPlayniteAPI _playniteApi;

        // Deep links and settings can both change the account. Serialize their requests so a
        // slower response cannot reverse a newer link/unlink operation on the same install.
        private static readonly SemaphoreSlim IdentityOperations = new SemaphoreSlim(1, 1);

        /// <summary>
        /// Event triggered when account linking status changes.
        /// </summary>
        public static event EventHandler LinkingStatusChanged;

        /// <summary>
        /// Stable identity for a linking failure that is actually worth looking at. The server's
        /// wording and the linking context stay in extras: putting either in the title split one
        /// failure mode into a separate Sentry issue per phrasing (GS-PLAYNITE-P7), which hides
        /// how often it really happens.
        /// </summary>
        internal const string LinkingFailureMessage = "Account linking failed";

        internal static readonly string[] LinkingFailureFingerprint = { "gs-playnite", "account-linking-failed" };

        /// <summary>
        /// Whether a rejected verify is the server reporting the user's own account state rather
        /// than something the plugin did wrong.
        ///
        /// 409 Conflict is "this Playnite installation is already linked to another account". It
        /// is a normal thing for a person to run into, it carries no errorCode to match on, and
        /// its message is server-side English that must not become an issue title. Expired and
        /// invalid tokens are handled separately because they do carry an errorCode.
        /// </summary>
        internal static bool IsExpectedLinkingRejection(TokenVerificationRes response) =>
            response != null && response.statusCode == 409;

        /// <summary>
        /// Initializes a new instance of the GsAccountLinkingService.
        /// </summary>
        /// <param name="apiClient">The API client for communicating with the GameScrobbler service.</param>
        /// <param name="playniteApi">The Playnite API instance for UI interactions.</param>
        public GsAccountLinkingService(IGsApiClient apiClient, IPlayniteAPI playniteApi) {
            _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
            _playniteApi = playniteApi ?? throw new ArgumentNullException(nameof(playniteApi));
        }

        /// <summary>
        /// Performs account linking with the provided token.
        /// This is the main entry point for all account linking operations.
        /// </summary>
        /// <param name="token">The linking token</param>
        /// <param name="context">The context in which linking is being performed</param>
        /// <returns>A LinkingResult indicating the outcome</returns>
        public async Task<LinkingResult> LinkAccountAsync(string token, LinkingContext context) {
            // Block linking while opted out or waiting for a Playnite restart after opt-in.
            if (GsDataManager.IsTrackingPaused) {
                var message = GsDataManager.IsOptedOut
                    ? "Plugin is disabled. Opt back in to link your account."
                    : GsLocalization.Get(
                        "LOCGsPluginOptedOutRestartTitle",
                        "Restart Playnite to continue");
                return LinkingResult.CreateError(message, context);
            }

            // Validate token
            if (!ValidateToken(token)) {
                return LinkingResult.CreateError("Please enter a valid token", context);
            }

            var expectedInstallId = GsDataManager.Data.InstallID;
            var expectedGeneration = GsDataManager.Data.IdentityGeneration;
            await IdentityOperations.WaitAsync();
            try {
                if (!IsActiveIdentity(expectedInstallId, expectedGeneration)) {
                    return IdentityChangedResult(context);
                }

                return await LinkAccountCoreAsync(token, context, expectedInstallId, expectedGeneration);
            }
            finally {
                IdentityOperations.Release();
            }
        }

        private async Task<LinkingResult> LinkAccountCoreAsync(string token, LinkingContext context,
            string expectedInstallId, int expectedGeneration) {
            GsLogger.Info($"Starting {context} account linking (install_id={GsDataManager.Data.InstallID}).");
            GsSentry.AddBreadcrumb(
                message: $"Starting {context} account linking",
                category: "linking",
                data: new Dictionary<string, string> {
                    { "Context", context.ToString() },
                    { "TokenLength", token.Length.ToString() },
                    { "InstallID", GsDataManager.Data.InstallID }
                }
            );

            try {
                // Verify token with API
                var response = await _apiClient.VerifyToken(token, expectedInstallId);

                if (!IsActiveIdentity(expectedInstallId, expectedGeneration)) {
                    return IdentityChangedResult(context);
                }

                if (response == null) {
                    string errorMessage = "Network error — could not reach the server. Please check your connection and try again.";
                    GsLogger.Error($"{context} linking failed: {errorMessage}");
                    return LinkingResult.CreateError(errorMessage, context, isNetworkError: true);
                }

                if (response.success) {
                    // A verify can succeed yet resolve to the "not_linked" sentinel (or an empty
                    // user id): the token was accepted but the server did NOT bind this install to
                    // an account. Reporting that as success made the settings UI show
                    // "Successfully linked!" while the connection status stayed "Disconnected" and
                    // the website's linking page kept polling "not linked" (issue #54). Treat it as
                    // a failed link, clear any local link so state matches the server, and route the
                    // user to fetch a fresh token (same recovery path as an expired token).
                    if (!IsLinkedUserId(response.userId)) {
                        if (!GsDataManager.TryMutateIfActiveIdentity(expectedInstallId, expectedGeneration,
                            d => {
                                d.LinkedUserId = null;
                                d.LinkedUserName = null;
                            })) {
                            return IdentityChangedResult(context);
                        }

                        OnLinkingStatusChanged();

                        GsLogger.Error($"{context} linking did not complete: token verified but the server returned a not-linked result (install_id={GsDataManager.Data.InstallID}, userId={response.userId ?? "null"}).");

                        // Install id and context are extras, not identity: in the title they would
                        // give every affected install its own Sentry issue.
                        GsSentry.CaptureMessage(
                            "Linking verified but returned not-linked",
                            SentryLevel.Warning,
                            fingerprint: new[] { "gs-playnite", "linking-verified-not-linked" },
                            extras: new Dictionary<string, string> {
                                { "context", context.ToString() },
                                { "install_id", GsDataManager.Data.InstallID },
                                { "user_id", response.userId ?? "null" }
                            });

                        string notLinkedMessage = GsLocalization.Get(
                            "LOCGsPluginStatusTokenExpired",
                            "Token expired — click \"Open website to link\" to get a new one.");
                        return LinkingResult.CreateError(notLinkedMessage, context, isTokenExpiry: true);
                    }

                    if (response.userId.Length > 256) {
                        string errorMessage = GsLocalization.Get(
                            "LOCGsPluginInvalidUserIdFormat",
                            "Invalid user ID format received from server");
                        GsLogger.Error($"{context} linking failed: {errorMessage}");
                        return LinkingResult.CreateError(errorMessage, context);
                    }

                    var previousLinkedUserId = GsDataManager.Data.LinkedUserId;
                    bool isSameAccount = IsLinkedUserId(previousLinkedUserId)
                        && string.Equals(previousLinkedUserId, response.userId, StringComparison.Ordinal);
                    var responseDisplayName = ResolveDisplayName(response);
                    string effectiveDisplayName = null;

                    if (!GsDataManager.TryMutateIfActiveIdentity(expectedInstallId, expectedGeneration,
                        d => {
                            d.LinkedUserId = response.userId;
                            if (!string.IsNullOrEmpty(responseDisplayName)) {
                                d.LinkedUserName = responseDisplayName;
                            }
                            else if (!isSameAccount) {
                                d.LinkedUserName = null;
                            }

                            effectiveDisplayName = d.LinkedUserName;
                        })) {
                        return IdentityChangedResult(context);
                    }

                    // Notify listeners of status change (also refreshes an open Hub tab)
                    OnLinkingStatusChanged();

                    GsLogger.Info(isSameAccount
                        ? $"Account already linked via {context} to User ID: {response.userId} (install_id={GsDataManager.Data.InstallID})"
                        : $"Account successfully linked via {context} to User ID: {response.userId} (install_id={GsDataManager.Data.InstallID})");
                    GsSentry.AddBreadcrumb(
                        message: isSameAccount
                            ? $"{context} account already linked to same user"
                            : $"{context} account linking successful",
                        category: "linking",
                        data: new Dictionary<string, string> {
                            { "Context", context.ToString() },
                            { "UserId", response.userId },
                            { "InstallID", GsDataManager.Data.InstallID }
                        }
                    );

                    if (!isSameAccount) {
                        GsPostHog.Capture("account_linked", new Dictionary<string, object> {
                            { "context", context.ToString() }
                        });
                    }

                    return LinkingResult.CreateSuccess(
                        response.userId,
                        context,
                        displayName: effectiveDisplayName,
                        alreadyLinkedToSameAccount: isSameAccount);
                }
                else {
                    string serverMessage = response?.message ?? GsLocalization.Get("LOCGsPluginUnknownLinkingError", "Unknown error occurred during linking");

                    // Prefer structured errorCode; fall back to message matching
                    // only for older server versions that don't send errorCode.
                    string errorCode = response?.errorCode;
                    bool isTokenExpiry = errorCode == "TOKEN_EXPIRED"
                                      || errorCode == "TOKEN_INVALID"
                                      || (string.IsNullOrEmpty(errorCode)
                                          && (serverMessage.IndexOf("expired", StringComparison.OrdinalIgnoreCase) >= 0
                                              || serverMessage.IndexOf("invalid", StringComparison.OrdinalIgnoreCase) >= 0));

                    GsLogger.Error($"{context} linking failed: {serverMessage}");

                    // Expired/invalid tokens and a 409 are the server reporting the user's own
                    // account state (slow to click, reusing an old link, this install already
                    // belongs to another account), not a plugin fault. They are breadcrumbs.
                    // The 409 carries no errorCode, so its status is the only reliable signal.
                    bool isAlreadyLinkedConflict = IsExpectedLinkingRejection(response);
                    if (isTokenExpiry || isAlreadyLinkedConflict) {
                        GsSentry.AddBreadcrumb(
                            message: $"{context} account linking rejected",
                            category: "linking",
                            data: new Dictionary<string, string> {
                                { "Context", context.ToString() },
                                { "http_status", response?.statusCode.ToString() ?? "0" },
                                { "error_code", errorCode ?? "none" }
                            }
                        );
                    }
                    else {
                        // The server message is extra, not identity: interpolating it into the
                        // title split one failure mode into a separate Sentry issue per wording,
                        // which hides the real rate.
                        GsSentry.CaptureMessage(
                            LinkingFailureMessage,
                            SentryLevel.Warning,
                            fingerprint: LinkingFailureFingerprint,
                            extras: new Dictionary<string, string> {
                                { "context", context.ToString() },
                                { "http_status", response?.statusCode.ToString() ?? "0" },
                                { "error_code", errorCode ?? "none" },
                                { "server_message", serverMessage }
                            }
                        );
                    }

                    return LinkingResult.CreateError(
                        serverMessage,
                        context,
                        isTokenExpiry: isTokenExpiry,
                        isAlreadyLinkedConflict: isAlreadyLinkedConflict);
                }
            }
            catch (Exception ex) {
                GsLogger.Error($"Exception during {context} linking", ex);
                GsSentry.CaptureException(ex, $"Exception during {context} linking");
                return LinkingResult.CreateError(
                    GsLocalization.Format("LOCGsPluginLinkingErrorFormat", $"Error during linking: {ex.Message}", ex.Message),
                    context, ex, isNetworkError: true);
            }
        }

        /// <summary>
        /// Validates the provided token.
        /// </summary>
        /// <param name="token">The token to validate</param>
        /// <returns>True if token is valid, false otherwise</returns>
        public static bool ValidateToken(string token) {
            if (string.IsNullOrWhiteSpace(token)) return false;
            if (token.Length > 512) return false;

            // Allow alphanumeric, hyphens, underscores, dots, plus, equals, slashes (covers JWT/base64 tokens).
            // Anchor with \z, not $: in .NET $ also matches immediately before a trailing newline, so
            // a token with a trailing newline would otherwise pass and be sent to the server verbatim.
            try {
                return Regex.IsMatch(token, @"^[a-zA-Z0-9\-_\.+=\/]+\z", RegexOptions.None, TimeSpan.FromSeconds(1));
            }
            catch (RegexMatchTimeoutException) {
                // Not expected: the pattern is linear and the length is capped above. A token
                // that cannot be validated is rejected rather than sent.
                return false;
            }
        }

        /// <summary>
        /// Returns true when a verify response's user id represents a real linked account.
        /// A successful verify that resolves to the <see cref="GsData.NotLinkedValue"/> sentinel
        /// (or an empty value) means the token was accepted without actually binding the install
        /// to an account, so callers must not treat it as a successful link (issue #54).
        /// </summary>
        internal static bool IsLinkedUserId(string userId) {
            return !string.IsNullOrWhiteSpace(userId) && userId != GsData.NotLinkedValue;
        }

        private static bool IsActiveIdentity(string expectedInstallId, int expectedGeneration) =>
            GsDataManager.IsActiveIdentity(expectedInstallId, expectedGeneration);

        private static LinkingResult IdentityChangedResult(LinkingContext context) =>
            LinkingResult.CreateError(GsLocalization.Get("LOCGsPluginIdentityChangedDuringRequest",
                "The installation changed or was disabled during this request. Please try again."), context);

        internal static string ResolveDisplayName(TokenVerificationRes response) {
            if (response == null) {
                return null;
            }

            string candidate = !string.IsNullOrWhiteSpace(response.displayName)
                ? response.displayName.Trim()
                : (!string.IsNullOrWhiteSpace(response.userName) ? response.userName.Trim() : null);

            if (string.IsNullOrEmpty(candidate) || candidate.Length > 128) {
                return null;
            }

            return candidate;
        }

        internal static string FormatAlreadyLinkedSwitchPrompt(string displayName) {
            if (!string.IsNullOrWhiteSpace(displayName)) {
                return GsLocalization.Format("LOCGsPluginAlreadyLinkedBody",
                    $"This PC is already linked to {displayName}.\n\nDo you want to switch it to a different account?",
                    displayName);
            }

            return GsLocalization.Get("LOCGsPluginAlreadyLinkedGenericBody",
                "This PC is already linked to another GameScrobbler account.\n\nDo you want to switch it to a different account?");
        }

        internal static string FormatAlreadyLinkedSameAccountMessage(string displayName) {
            if (!string.IsNullOrWhiteSpace(displayName)) {
                return GsLocalization.Format("LOCGsPluginAlreadyLinkedSameAccountNamedBody",
                    $"This PC is already linked to {displayName}.",
                    displayName);
            }

            return GsLocalization.Get("LOCGsPluginAlreadyLinkedSameAccountBody",
                "This PC is already linked to this GameScrobbler account.");
        }

        internal static string FormatAlreadyLinkedConflictMessage(string displayName) {
            if (!string.IsNullOrWhiteSpace(displayName)) {
                return GsLocalization.Format("LOCGsPluginAlreadyLinkedConflictNamedBody",
                    $"This PC is already linked to {displayName}. Disconnect your current account in Game Scrobbler settings first if you want to link a different account.",
                    displayName);
            }

            return GsLocalization.Get("LOCGsPluginAlreadyLinkedConflictBody",
                "This PC is already linked to another GameScrobbler account. Disconnect your current account in Game Scrobbler settings first if you want to link a different account.");
        }

        /// <summary>
        /// Checks if the user wants to proceed with relinking to a different account.
        /// </summary>
        /// <returns>True if the user wants to proceed, false otherwise</returns>
        public bool ShouldProceedWithRelinking() {
            if (!GsDataManager.IsAccountLinked) {
                return true;
            }

            var result = _playniteApi.Dialogs.ShowMessage(
                FormatAlreadyLinkedSwitchPrompt(GsDataManager.Data.LinkedUserName),
                GsLocalization.Get("LOCGsPluginAlreadyLinkedTitle", "Account Already Linked"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question
            );

            return result == MessageBoxResult.Yes;
        }

        /// <summary>
        /// Disconnects the current account link. Asks for confirmation,
        /// calls the server to remove the link, then clears local state.
        /// </summary>
        public async Task<LinkingResult> UnlinkAccountAsync() {
            if (!GsDataManager.IsAccountLinked) {
                return LinkingResult.CreateError(
                    GsLocalization.Get("LOCGsPluginDisconnectNoAccount", "No account is currently linked."),
                    LinkingContext.ManualSettings);
            }

            var expectedInstallId = GsDataManager.Data.InstallID;
            var expectedGeneration = GsDataManager.Data.IdentityGeneration;

            var confirm = _playniteApi.Dialogs.ShowMessage(
                GsLocalization.Get("LOCGsPluginDisconnectDialogBody", "Disconnect your account? Your game data will be kept on the server.\nYou can re-link anytime."),
                GsLocalization.Get("LOCGsPluginDisconnectDialogTitle", "Disconnect Account"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) {
                return LinkingResult.CreateError("Cancelled", LinkingContext.ManualSettings);
            }

            await IdentityOperations.WaitAsync();
            try {
                if (!IsActiveIdentity(expectedInstallId, expectedGeneration)) {
                    return IdentityChangedResult(LinkingContext.ManualSettings);
                }

                return await UnlinkAccountCoreAsync(expectedInstallId, expectedGeneration);
            }
            finally {
                IdentityOperations.Release();
            }
        }

        private async Task<LinkingResult> UnlinkAccountCoreAsync(string expectedInstallId, int expectedGeneration) {
            try {
                var response = await _apiClient.UnlinkAccount();

                if (!IsActiveIdentity(expectedInstallId, expectedGeneration)) {
                    return IdentityChangedResult(LinkingContext.ManualSettings);
                }

                if (response == null) {
                    return LinkingResult.CreateError(
                        GsLocalization.Get("LOCGsPluginNetworkError", "Network error — could not reach the server. Please try again."),
                        LinkingContext.ManualSettings, isNetworkError: true);
                }

                if (response.success) {
                    // Clear all identity-bound state to prevent data from bleeding
                    // across accounts after a re-link. Base set only: the install stays
                    // registered, so neither the InstallID nor its token is touched.
                    if (!GsDataManager.TryMutateIfActiveIdentity(expectedInstallId, expectedGeneration,
                        d => d.ClearIdentityBoundState(IdentityClearScope.None))) {
                        return IdentityChangedResult(LinkingContext.ManualSettings);
                    }

                    if (!GsSyncHashIndex.Reset()) {
                        GsLogger.Warn("Hash index reset was incomplete after unlink; a stale baseline may remain on disk until a later retry.");
                    }

                    OnLinkingStatusChanged();

                    // Refresh diagnostics widgets (pending scrobble count, last-sync text)
                    // since MutateAndSave does not emit DiagnosticsStateChanged.
                    GsDataManager.NotifyDiagnosticsChanged();

                    GsLogger.Info("Account unlinked; identity-bound state cleared.");
                    GsSentry.AddBreadcrumb(
                        message: "Account unlinked by user",
                        category: "linking"
                    );
                    GsPostHog.Capture("account_unlinked");

                    return LinkingResult.CreateSuccess(null, LinkingContext.ManualSettings);
                }
                else {
                    string errorMessage = response.error ?? GsLocalization.Get("LOCGsPluginUnlinkFailed", "Failed to disconnect account.");
                    GsLogger.Error($"Unlink failed: {errorMessage}");
                    return LinkingResult.CreateError(errorMessage, LinkingContext.ManualSettings);
                }
            }
            catch (Exception ex) {
                GsLogger.Error("Exception during account unlinking", ex);
                GsSentry.CaptureException(ex, "Exception during account unlinking");
                return LinkingResult.CreateError(
                    GsLocalization.Format("LOCGsPluginErrorFormat", $"Error: {ex.Message}", ex.Message),
                    LinkingContext.ManualSettings, ex, isNetworkError: true);
            }
        }

        /// <summary>
        /// Triggers the linking status changed event.
        /// </summary>
        public static void OnLinkingStatusChanged() {
            LinkingStatusChanged?.Invoke(null, EventArgs.Empty);
        }
    }
}
