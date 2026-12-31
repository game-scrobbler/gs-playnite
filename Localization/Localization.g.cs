namespace Playnite;

public static partial class Loc
{

    /// <summary>
    /// Installation ID
    /// </summary>
    public static string install_id_section_title()
    {
        return GetString("install_id_section_title");
    }
    /// <summary>
    /// Your unique plugin installation identifier, used to link your account.
    /// </summary>
    public static string install_id_description()
    {
        return GetString("install_id_description");
    }
    /// <summary>
    /// Click the ID above to copy it to your clipboard.
    /// </summary>
    public static string install_id_copy_hint()
    {
        return GetString("install_id_copy_hint");
    }
    /// <summary>
    /// Click to copy ID to clipboard
    /// </summary>
    public static string install_id_copy_tooltip()
    {
        return GetString("install_id_copy_tooltip");
    }
    /// <summary>
    /// Theme & Dashboard
    /// </summary>
    public static string theme_section_title()
    {
        return GetString("theme_section_title");
    }
    /// <summary>
    /// Theme of the web dashboard. The native dashboard follows your Playnite theme.
    /// </summary>
    public static string theme_description()
    {
        return GetString("theme_description");
    }
    /// <summary>
    /// Choose which dashboard Game Scrobbler opens in Playnite.
    /// </summary>
    public static string dashboard_interface_description()
    {
        return GetString("dashboard_interface_description");
    }
    /// <summary>
    /// Web dashboard: the full Game Scrobbler hub, with charts and insights. Needs an internet connection.
    /// </summary>
    public static string dashboard_interface_web()
    {
        return GetString("dashboard_interface_web");
    }
    /// <summary>
    /// Native dashboard: the hub in your Playnite theme, with your synced stats, library, lists and achievements. Needs an internet connection.
    /// </summary>
    public static string dashboard_interface_native()
    {
        return GetString("dashboard_interface_native");
    }
    /// <summary>
    /// New Dashboard Experience
    /// </summary>
    public static string new_dashboard_experience_label()
    {
        return GetString("new_dashboard_experience_label");
    }
    /// <summary>
    /// Enable the new dashboard experience with enhanced features
    /// </summary>
    public static string new_dashboard_experience_tooltip()
    {
        return GetString("new_dashboard_experience_tooltip");
    }
    /// <summary>
    /// Account Linking
    /// </summary>
    public static string account_linking_section_title()
    {
        return GetString("account_linking_section_title");
    }
    /// <summary>
    /// Link Account on Website
    /// </summary>
    public static string link_on_website_button()
    {
        return GetString("link_on_website_button");
    }
    /// <summary>
    /// or enter your token manually
    /// </summary>
    public static string manual_token_separator()
    {
        return GetString("manual_token_separator");
    }
    /// <summary>
    /// Link Account
    /// </summary>
    public static string link_account_button()
    {
        return GetString("link_account_button");
    }
    /// <summary>
    /// Disconnect Account
    /// </summary>
    public static string disconnect_account_button()
    {
        return GetString("disconnect_account_button");
    }
    /// <summary>
    /// Disconnects your account from GameScrobbler. Your game data is kept on the server.
    /// </summary>
    public static string disconnect_account_tooltip()
    {
        return GetString("disconnect_account_tooltip");
    }
    /// <summary>
    /// Disconnect Account
    /// </summary>
    public static string disconnect_dialog_title()
    {
        return GetString("disconnect_dialog_title");
    }
    /// <summary>
    /// Disconnect your account? Your game data will be kept on the server.
    /// You can re-link anytime.
    /// </summary>
    public static string disconnect_dialog_body()
    {
        return GetString("disconnect_dialog_body");
    }
    /// <summary>
    /// No account is currently linked.
    /// </summary>
    public static string disconnect_no_account()
    {
        return GetString("disconnect_no_account");
    }
    /// <summary>
    /// Account disconnected.
    /// </summary>
    public static string status_disconnected()
    {
        return GetString("status_disconnected");
    }
    /// <summary>
    /// Token expired — click "Open website to link" to get a new one.
    /// </summary>
    public static string status_token_expired()
    {
        return GetString("status_token_expired");
    }
    /// <summary>
    /// Token expires in ~{$minutes}:{$seconds}
    /// </summary>
    public static string token_countdown_format(object minutes, object seconds)
    {
        return GetString("token_countdown_format", ("minutes", minutes), ("seconds", seconds));
    }
    /// <summary>
    /// Token Expired
    /// </summary>
    public static string token_expired_dialog_title()
    {
        return GetString("token_expired_dialog_title");
    }
    /// <summary>
    /// Your link token has expired.
    /// 
    /// Would you like to open the linking page to get a new one?
    /// </summary>
    public static string token_expired_dialog_body()
    {
        return GetString("token_expired_dialog_body");
    }
    /// <summary>
    /// Account Linking Success
    /// </summary>
    public static string link_success_dialog_title()
    {
        return GetString("link_success_dialog_title");
    }
    /// <summary>
    /// Account successfully linked!
    /// User ID: {$userId}
    /// </summary>
    public static string link_success_dialog_body(object userId)
    {
        return GetString("link_success_dialog_body", ("userId", userId));
    }
    /// <summary>
    /// Account Linking Failed
    /// </summary>
    public static string link_failed_dialog_title()
    {
        return GetString("link_failed_dialog_title");
    }
    /// <summary>
    /// Account Linking Failed — Retry?
    /// </summary>
    public static string link_failed_retry_dialog_title()
    {
        return GetString("link_failed_retry_dialog_title");
    }
    /// <summary>
    /// Account linking failed after multiple attempts:
    /// {$error}
    /// 
    /// Please try again later.
    /// </summary>
    public static string link_failed_retries_body(object error)
    {
        return GetString("link_failed_retries_body", ("error", error));
    }
    /// <summary>
    /// Account linking failed due to a network error:
    /// {$error}
    /// 
    /// Would you like to retry?
    /// </summary>
    public static string link_failed_network_body(object error)
    {
        return GetString("link_failed_network_body", ("error", error));
    }
    /// <summary>
    /// Account linking failed: {$error}
    /// </summary>
    public static string link_failed_body(object error)
    {
        return GetString("link_failed_body", ("error", error));
    }
    /// <summary>
    /// Sync Settings
    /// </summary>
    public static string sync_settings_section_title()
    {
        return GetString("sync_settings_section_title");
    }
    /// <summary>
    /// Library Sync:
    /// </summary>
    public static string library_sync_label()
    {
        return GetString("library_sync_label");
    }
    /// <summary>
    /// Notifications
    /// </summary>
    public static string notifications_section_title()
    {
        return GetString("notifications_section_title");
    }
    /// <summary>
    /// Show version update notifications
    /// </summary>
    public static string show_update_notifications_label()
    {
        return GetString("show_update_notifications_label");
    }
    /// <summary>
    /// Show important notifications from GameScrobbler
    /// </summary>
    public static string show_important_notifications_label()
    {
        return GetString("show_important_notifications_label");
    }
    /// <summary>
    /// Privacy Controls
    /// </summary>
    public static string privacy_section_title()
    {
        return GetString("privacy_section_title");
    }
    /// <summary>
    /// Disable error reporting (Sentry)
    /// </summary>
    public static string disable_sentry_label()
    {
        return GetString("disable_sentry_label");
    }
    /// <summary>
    /// Disable analytics (PostHog)
    /// </summary>
    public static string disable_posthog_label()
    {
        return GetString("disable_posthog_label");
    }
    /// <summary>
    /// Sync achievements
    /// </summary>
    public static string sync_achievements_label()
    {
        return GetString("sync_achievements_label");
    }
    /// <summary>
    /// Disable game activity tracking (Scrobbling)
    /// </summary>
    public static string disable_scrobbling_label()
    {
        return GetString("disable_scrobbling_label");
    }
    /// <summary>
    /// You will not be able to benefit from features that rely on session data
    /// </summary>
    public static string scrobbling_disabled_warning()
    {
        return GetString("scrobbling_disabled_warning");
    }
    /// <summary>
    /// Danger Zone
    /// </summary>
    public static string danger_zone_section_title()
    {
        return GetString("danger_zone_section_title");
    }
    /// <summary>
    /// Please only use this option if you want to delete your Playnite data in the GameScrobbler servers. After your delete request you cannot continue using the GameScrobbler addon without opting in again.
    /// </summary>
    public static string danger_zone_warning()
    {
        return GetString("danger_zone_warning");
    }
    /// <summary>
    /// Delete My Data
    /// </summary>
    public static string delete_my_data_button()
    {
        return GetString("delete_my_data_button");
    }
    /// <summary>
    /// Opt Back In
    /// </summary>
    public static string opt_back_in_button()
    {
        return GetString("opt_back_in_button");
    }
    /// <summary>
    /// Link your plugin to your GS account to own and persist your data. Visit
    /// </summary>
    public static string account_linking_hint_prefix()
    {
        return GetString("account_linking_hint_prefix");
    }
    /// <summary>
    /// to get started.
    /// </summary>
    public static string account_linking_hint_suffix()
    {
        return GetString("account_linking_hint_suffix");
    }
    /// <summary>
    /// Status:
    /// </summary>
    public static string status_label()
    {
        return GetString("status_label");
    }
    /// <summary>
    /// Connected to GameScrobbler
    /// </summary>
    public static string connection_status_connected()
    {
        return GetString("connection_status_connected");
    }
    /// <summary>
    /// Disconnected
    /// </summary>
    public static string connection_status_disconnected()
    {
        return GetString("connection_status_disconnected");
    }
    /// <summary>
    /// Opted Out
    /// </summary>
    public static string connection_status_opted_out()
    {
        return GetString("connection_status_opted_out");
    }
    /// <summary>
    /// Linking...
    /// </summary>
    public static string linking_in_progress()
    {
        return GetString("linking_in_progress");
    }
    /// <summary>
    /// Opens gamescrobbler.com in your browser to link your account automatically
    /// </summary>
    public static string open_website_to_link_tooltip()
    {
        return GetString("open_website_to_link_tooltip");
    }
    /// <summary>
    /// Enter your account linking token here
    /// </summary>
    public static string token_input_tooltip()
    {
        return GetString("token_input_tooltip");
    }
    /// <summary>
    /// ✓ Token: Active
    /// </summary>
    public static string token_status_active()
    {
        return GetString("token_status_active");
    }
    /// <summary>
    /// ⚠ Token: Pending registration
    /// </summary>
    public static string token_status_pending()
    {
        return GetString("token_status_pending");
    }
    /// <summary>
    /// {$count} scrobbles queued — will retry automatically
    /// </summary>
    public static string pending_scrobbles_format(object count)
    {
        return GetString("pending_scrobbles_format", ("count", count));
    }
    /// <summary>
    /// {$count} scrobbles lost due to server errors
    /// </summary>
    public static string dropped_scrobbles_format(object count)
    {
        return GetString("dropped_scrobbles_format", ("count", count));
    }
    /// <summary>
    /// Never synced
    /// </summary>
    public static string never_synced()
    {
        return GetString("never_synced");
    }
    /// <summary>
    /// Last synced: {$count} games · {$time}
    /// </summary>
    public static string last_synced_format(object count, object time)
    {
        return GetString("last_synced_format", ("count", count), ("time", time));
    }
    /// <summary>
    /// just now
    /// </summary>
    public static string elapsed_just_now()
    {
        return GetString("elapsed_just_now");
    }
    /// <summary>
    /// {$count} minutes ago
    /// </summary>
    public static string elapsed_minutes_format(object count)
    {
        return GetString("elapsed_minutes_format", ("count", count));
    }
    /// <summary>
    /// {$count} hours ago
    /// </summary>
    public static string elapsed_hours_format(object count)
    {
        return GetString("elapsed_hours_format", ("count", count));
    }
    /// <summary>
    /// {$count} days ago
    /// </summary>
    public static string elapsed_days_format(object count)
    {
        return GetString("elapsed_days_format", ("count", count));
    }
    /// <summary>
    /// less than a minute
    /// </summary>
    public static string remaining_less_than_minute()
    {
        return GetString("remaining_less_than_minute");
    }
    /// <summary>
    /// {$count} minutes
    /// </summary>
    public static string remaining_minutes_format(object count)
    {
        return GetString("remaining_minutes_format", ("count", count));
    }
    /// <summary>
    /// {$hours} hours {$minutes} minutes
    /// </summary>
    public static string remaining_hours_minutes_format(object hours, object minutes)
    {
        return GetString("remaining_hours_minutes_format", ("hours", hours), ("minutes", minutes));
    }
    /// <summary>
    /// {$count} hours
    /// </summary>
    public static string remaining_hours_format(object count)
    {
        return GetString("remaining_hours_format", ("count", count));
    }
    /// <summary>
    /// Show a notification in Playnite when a new plugin version is available
    /// </summary>
    public static string show_update_notifications_tooltip()
    {
        return GetString("show_update_notifications_tooltip");
    }
    /// <summary>
    /// Show notifications about important updates and announcements
    /// </summary>
    public static string show_important_notifications_tooltip()
    {
        return GetString("show_important_notifications_tooltip");
    }
    /// <summary>
    /// Prevents sending crash reports and diagnostic data to improve the plugin
    /// </summary>
    public static string disable_sentry_tooltip()
    {
        return GetString("disable_sentry_tooltip");
    }
    /// <summary>
    /// Prevents sending anonymous usage analytics to help improve the plugin
    /// </summary>
    public static string disable_posthog_tooltip()
    {
        return GetString("disable_posthog_tooltip");
    }
    /// <summary>
    /// Sends the achievements Playnite has imported for your games. Your sessions and playtime sync either way.
    /// </summary>
    public static string sync_achievements_tooltip()
    {
        return GetString("sync_achievements_tooltip");
    }
    /// <summary>
    /// Prevents scrobbling of your game playing activity
    /// </summary>
    public static string disable_scrobbling_tooltip()
    {
        return GetString("disable_scrobbling_tooltip");
    }
    /// <summary>
    /// Re-enable the plugin and resume syncing
    /// </summary>
    public static string opt_back_in_tooltip()
    {
        return GetString("opt_back_in_tooltip");
    }
    /// <summary>
    /// Text copied to clipboard!
    /// </summary>
    public static string copied_to_clipboard()
    {
        return GetString("copied_to_clipboard");
    }
    /// <summary>
    /// Success
    /// </summary>
    public static string copied_dialog_title()
    {
        return GetString("copied_dialog_title");
    }
    /// <summary>
    /// Failed to copy text: {$error}
    /// </summary>
    public static string copy_failed_format(object error)
    {
        return GetString("copy_failed_format", ("error", error));
    }
    /// <summary>
    /// Failed to open URL: {$error}
    /// </summary>
    public static string open_url_failed_format(object error)
    {
        return GetString("open_url_failed_format", ("error", error));
    }
    /// <summary>
    /// Error
    /// </summary>
    public static string error_dialog_title()
    {
        return GetString("error_dialog_title");
    }
    /// <summary>
    /// Are you sure you want to delete all your data from GameScrobbler servers?
    /// 
    /// This will:
    /// • Remove your library, sessions, and achievements from our servers
    /// • Disable all plugin features
    /// • Require you to opt in again to resume using the plugin
    /// 
    /// This action cannot be undone.
    /// </summary>
    public static string delete_confirm_body()
    {
        return GetString("delete_confirm_body");
    }
    /// <summary>
    /// Delete My Data
    /// </summary>
    public static string delete_confirm_title()
    {
        return GetString("delete_confirm_title");
    }
    /// <summary>
    /// Are you absolutely sure? Your data will be permanently deleted from the GameScrobbler servers.
    /// </summary>
    public static string delete_final_body()
    {
        return GetString("delete_final_body");
    }
    /// <summary>
    /// Final Confirmation
    /// </summary>
    public static string delete_final_title()
    {
        return GetString("delete_final_title");
    }
    /// <summary>
    /// Deleting...
    /// </summary>
    public static string deleting_in_progress()
    {
        return GetString("deleting_in_progress");
    }
    /// <summary>
    /// Re-enable the GameScrobbler plugin?
    /// 
    /// You will need to restart Playnite for all features to resume.
    /// </summary>
    public static string opt_back_in_confirm_body()
    {
        return GetString("opt_back_in_confirm_body");
    }
    /// <summary>
    /// Opt Back In
    /// </summary>
    public static string opt_back_in_confirm_title()
    {
        return GetString("opt_back_in_confirm_title");
    }
    /// <summary>
    /// Please enter a token
    /// </summary>
    public static string please_enter_token()
    {
        return GetString("please_enter_token");
    }
    /// <summary>
    /// Verifying token...
    /// </summary>
    public static string verifying_token()
    {
        return GetString("verifying_token");
    }
    /// <summary>
    /// Successfully linked account!
    /// </summary>
    public static string link_success()
    {
        return GetString("link_success");
    }
    /// <summary>
    /// {$error} Click "Link Account" to retry.
    /// </summary>
    public static string network_error_retry_format(object error)
    {
        return GetString("network_error_retry_format", ("error", error));
    }
    /// <summary>
    /// Error: {$error} Click "Link Account" to retry.
    /// </summary>
    public static string error_retry_format(object error)
    {
        return GetString("error_retry_format", ("error", error));
    }
    /// <summary>
    /// Error: {$error}
    /// </summary>
    public static string error_format(object error)
    {
        return GetString("error_format", ("error", error));
    }
    /// <summary>
    /// Unknown error occurred during linking
    /// </summary>
    public static string unknown_linking_error()
    {
        return GetString("unknown_linking_error");
    }
    /// <summary>
    /// Error during linking: {$error}
    /// </summary>
    public static string linking_error_format(object error)
    {
        return GetString("linking_error_format", ("error", error));
    }
    /// <summary>
    /// Network error — could not reach the server. Please try again.
    /// </summary>
    public static string network_error()
    {
        return GetString("network_error");
    }
    /// <summary>
    /// Failed to disconnect account.
    /// </summary>
    public static string unlink_failed()
    {
        return GetString("unlink_failed");
    }
    /// <summary>
    /// Account is already linked to User ID: {$userId}
    /// 
    /// Do you want to link to a different account?
    /// </summary>
    public static string already_linked_body(object userId)
    {
        return GetString("already_linked_body", ("userId", userId));
    }
    /// <summary>
    /// Account Already Linked
    /// </summary>
    public static string already_linked_title()
    {
        return GetString("already_linked_title");
    }
    /// <summary>
    /// Requesting data deletion...
    /// </summary>
    public static string deleting_requesting()
    {
        return GetString("deleting_requesting");
    }
    /// <summary>
    /// Your data has been deleted. The plugin is now disabled.
    /// </summary>
    public static string delete_success()
    {
        return GetString("delete_success");
    }
    /// <summary>
    /// Too many deletion requests. Please wait 15 minutes and try again.
    /// </summary>
    public static string delete_rate_limited()
    {
        return GetString("delete_rate_limited");
    }
    /// <summary>
    /// Failed to request data deletion. Please try again later.
    /// </summary>
    public static string delete_failed()
    {
        return GetString("delete_failed");
    }
    /// <summary>
    /// An error occurred. Please try again later.
    /// </summary>
    public static string delete_error()
    {
        return GetString("delete_error");
    }
    /// <summary>
    /// Plugin re-enabled. Please restart Playnite to resume syncing.
    /// </summary>
    public static string opt_back_in_success()
    {
        return GetString("opt_back_in_success");
    }
    /// <summary>
    /// Too many attempts. Please wait and try again.
    /// </summary>
    public static string opt_back_in_rate_limited()
    {
        return GetString("opt_back_in_rate_limited");
    }
    /// <summary>
    /// Failed to re-enable. Please restart Playnite to try again.
    /// </summary>
    public static string opt_back_in_failed()
    {
        return GetString("opt_back_in_failed");
    }
    /// <summary>
    /// Re-enabling...
    /// </summary>
    public static string opt_back_in_requesting()
    {
        return GetString("opt_back_in_requesting");
    }
    /// <summary>
    /// An error occurred. Please restart Playnite to try again.
    /// </summary>
    public static string opt_back_in_error()
    {
        return GetString("opt_back_in_error");
    }
    /// <summary>
    /// Tracking is off
    /// </summary>
    public static string opted_out_title()
    {
        return GetString("opted_out_title");
    }
    /// <summary>
    /// You opted out of Game Scrobbler. Your Playnite library, sessions, and achievements were deleted from our servers, and this dashboard no longer loads any stats.
    /// </summary>
    public static string opted_out_body()
    {
        return GetString("opted_out_body");
    }
    /// <summary>
    /// Nothing is being synced. You can opt back in whenever you want.
    /// </summary>
    public static string opted_out_hint()
    {
        return GetString("opted_out_hint");
    }
    /// <summary>
    /// Restart Playnite to continue
    /// </summary>
    public static string opted_out_restart_title()
    {
        return GetString("opted_out_restart_title");
    }
    /// <summary>
    /// Game Scrobbler is on again. Close and reopen Playnite to restore the dashboard and start syncing.
    /// </summary>
    public static string opted_out_restart_body()
    {
        return GetString("opted_out_restart_body");
    }
    /// <summary>
    /// Invalid linking token received.
    /// </summary>
    public static string invalid_linking_token()
    {
        return GetString("invalid_linking_token");
    }
    /// <summary>
    /// Unexpected error processing URI request: {$error}
    /// </summary>
    public static string unexpected_uri_error_format(object error)
    {
        return GetString("unexpected_uri_error_format", ("error", error));
    }
    /// <summary>
    /// Library sync completed.
    /// </summary>
    public static string sync_completed()
    {
        return GetString("sync_completed");
    }
    /// <summary>
    /// Library is already up to date.
    /// </summary>
    public static string sync_up_to_date()
    {
        return GetString("sync_up_to_date");
    }
    /// <summary>
    /// Library was already synced recently. Try again in {$time}.
    /// </summary>
    public static string sync_cooldown_format(object time)
    {
        return GetString("sync_cooldown_format", ("time", time));
    }
    /// <summary>
    /// Library was already synced recently. Please try again later.
    /// </summary>
    public static string sync_cooldown_generic()
    {
        return GetString("sync_cooldown_generic");
    }
    /// <summary>
    /// Library sync failed. Check logs for details.
    /// </summary>
    public static string sync_failed()
    {
        return GetString("sync_failed");
    }
    /// <summary>
    /// Library sync encountered an error.
    /// </summary>
    public static string sync_error()
    {
        return GetString("sync_error");
    }
    /// <summary>
    /// Sync Library Now
    /// </summary>
    public static string menu_sync_library()
    {
        return GetString("menu_sync_library");
    }
    /// <summary>
    /// Open Dashboard
    /// </summary>
    public static string menu_open_dashboard()
    {
        return GetString("menu_open_dashboard");
    }
    /// <summary>
    /// Open Settings
    /// </summary>
    public static string menu_open_settings()
    {
        return GetString("menu_open_settings");
    }
    /// <summary>
    /// Game Scrobbler Stats
    /// </summary>
    public static string menu_game_stats()
    {
        return GetString("menu_game_stats");
    }
    /// <summary>
    /// Game Scrobbler Actions
    /// </summary>
    public static string sidebar_quick_actions()
    {
        return GetString("sidebar_quick_actions");
    }
    /// <summary>
    /// Playtime: {$hours} h
    /// </summary>
    public static string game_stats_playtime(object hours)
    {
        return GetString("game_stats_playtime", ("hours", hours));
    }
    /// <summary>
    /// Times played: {$count}
    /// </summary>
    public static string game_stats_play_count(object count)
    {
        return GetString("game_stats_play_count", ("count", count));
    }
    /// <summary>
    /// Completion status: {$status}
    /// </summary>
    public static string game_stats_completion(object status)
    {
        return GetString("game_stats_completion", ("status", status));
    }
    /// <summary>
    /// Achievements: {$unlocked} of {$total}
    /// </summary>
    public static string game_stats_achievements(object unlocked, object total)
    {
        return GetString("game_stats_achievements", ("unlocked", unlocked), ("total", total));
    }
    /// <summary>
    /// Game Scrobbler has no data for this game yet. It appears after the next library sync.
    /// </summary>
    public static string game_stats_not_synced()
    {
        return GetString("game_stats_not_synced");
    }
    /// <summary>
    /// Game Scrobbler could not load the stats for this game. Please try again later.
    /// </summary>
    public static string game_stats_unavailable()
    {
        return GetString("game_stats_unavailable");
    }
    /// <summary>
    /// Total playtime
    /// </summary>
    public static string native_dashboard_total_playtime()
    {
        return GetString("native_dashboard_total_playtime");
    }
    /// <summary>
    /// Games
    /// </summary>
    public static string native_dashboard_games()
    {
        return GetString("native_dashboard_games");
    }
    /// <summary>
    /// Games played
    /// </summary>
    public static string native_dashboard_games_played()
    {
        return GetString("native_dashboard_games_played");
    }
    /// <summary>
    /// Play sessions
    /// </summary>
    public static string native_dashboard_sessions()
    {
        return GetString("native_dashboard_sessions");
    }
    /// <summary>
    /// Current streak (days)
    /// </summary>
    public static string native_dashboard_streak()
    {
        return GetString("native_dashboard_streak");
    }
    /// <summary>
    /// Achievements unlocked
    /// </summary>
    public static string native_dashboard_achievements()
    {
        return GetString("native_dashboard_achievements");
    }
    /// <summary>
    /// Playtime in the last 14 days
    /// </summary>
    public static string native_dashboard_activity()
    {
        return GetString("native_dashboard_activity");
    }
    /// <summary>
    /// No play sessions
    /// </summary>
    public static string native_dashboard_no_activity()
    {
        return GetString("native_dashboard_no_activity");
    }
    /// <summary>
    /// Most played
    /// </summary>
    public static string native_dashboard_most_played()
    {
        return GetString("native_dashboard_most_played");
    }
    /// <summary>
    /// Top genres
    /// </summary>
    public static string native_dashboard_genres()
    {
        return GetString("native_dashboard_genres");
    }
    /// <summary>
    /// Playtime by library
    /// </summary>
    public static string native_dashboard_by_source()
    {
        return GetString("native_dashboard_by_source");
    }
    /// <summary>
    /// Synced stats from Game Scrobbler, across every platform on your account. Days are in UTC.
    /// </summary>
    public static string native_dashboard_scope()
    {
        return GetString("native_dashboard_scope");
    }
    /// <summary>
    /// Could not load your stats from Game Scrobbler. Check your internet connection, then select Refresh.
    /// </summary>
    public static string native_dashboard_failed()
    {
        return GetString("native_dashboard_failed");
    }
    /// <summary>
    /// Loading your stats...
    /// </summary>
    public static string native_dashboard_loading()
    {
        return GetString("native_dashboard_loading");
    }
    /// <summary>
    /// Refresh
    /// </summary>
    public static string native_dashboard_refresh()
    {
        return GetString("native_dashboard_refresh");
    }
    /// <summary>
    /// < 1 min
    /// </summary>
    public static string native_dashboard_under_a_minute()
    {
        return GetString("native_dashboard_under_a_minute");
    }
    /// <summary>
    /// {$minutes} min
    /// </summary>
    public static string native_dashboard_minutes(object minutes)
    {
        return GetString("native_dashboard_minutes", ("minutes", minutes));
    }
    /// <summary>
    /// {$hours} h
    /// </summary>
    public static string native_dashboard_hours(object hours)
    {
        return GetString("native_dashboard_hours", ("hours", hours));
    }
    /// <summary>
    /// {$hours} h {$minutes} min
    /// </summary>
    public static string native_dashboard_hours_minutes(object hours, object minutes)
    {
        return GetString("native_dashboard_hours_minutes", ("hours", hours), ("minutes", minutes));
    }
    /// <summary>
    /// {$value}%
    /// </summary>
    public static string hub_percent(object value)
    {
        return GetString("hub_percent", ("value", value));
    }
    /// <summary>
    /// Home
    /// </summary>
    public static string hub_tab_home()
    {
        return GetString("hub_tab_home");
    }
    /// <summary>
    /// Universe
    /// </summary>
    public static string hub_tab_universe()
    {
        return GetString("hub_tab_universe");
    }
    /// <summary>
    /// Timeline
    /// </summary>
    public static string hub_tab_timeline()
    {
        return GetString("hub_tab_timeline");
    }
    /// <summary>
    /// Wrapped
    /// </summary>
    public static string hub_tab_wrapped()
    {
        return GetString("hub_tab_wrapped");
    }
    /// <summary>
    /// Dossier
    /// </summary>
    public static string hub_tab_dossier()
    {
        return GetString("hub_tab_dossier");
    }
    /// <summary>
    /// Roast
    /// </summary>
    public static string hub_tab_roast()
    {
        return GetString("hub_tab_roast");
    }
    /// <summary>
    /// Chat
    /// </summary>
    public static string hub_tab_chat()
    {
        return GetString("hub_tab_chat");
    }
    /// <summary>
    /// Recommendations
    /// </summary>
    public static string hub_tab_recommendations()
    {
        return GetString("hub_tab_recommendations");
    }
    /// <summary>
    /// Library
    /// </summary>
    public static string hub_tab_library()
    {
        return GetString("hub_tab_library");
    }
    /// <summary>
    /// Lists
    /// </summary>
    public static string hub_tab_lists()
    {
        return GetString("hub_tab_lists");
    }
    /// <summary>
    /// Achievements
    /// </summary>
    public static string hub_tab_achievements()
    {
        return GetString("hub_tab_achievements");
    }
    /// <summary>
    /// Stats
    /// </summary>
    public static string hub_tab_stats()
    {
        return GetString("hub_tab_stats");
    }
    /// <summary>
    /// Social
    /// </summary>
    public static string hub_tab_social()
    {
        return GetString("hub_tab_social");
    }
    /// <summary>
    /// Account settings
    /// </summary>
    public static string hub_tab_settings()
    {
        return GetString("hub_tab_settings");
    }
    /// <summary>
    /// All
    /// </summary>
    public static string hub_filter_all()
    {
        return GetString("hub_filter_all");
    }
    /// <summary>
    /// Platform
    /// </summary>
    public static string hub_filter_platform()
    {
        return GetString("hub_filter_platform");
    }
    /// <summary>
    /// Show
    /// </summary>
    public static string hub_filter_show()
    {
        return GetString("hub_filter_show");
    }
    /// <summary>
    /// Status
    /// </summary>
    public static string hub_filter_status()
    {
        return GetString("hub_filter_status");
    }
    /// <summary>
    /// Sort by
    /// </summary>
    public static string hub_filter_sort()
    {
        return GetString("hub_filter_sort");
    }
    /// <summary>
    /// List
    /// </summary>
    public static string hub_filter_list()
    {
        return GetString("hub_filter_list");
    }
    /// <summary>
    /// Layout
    /// </summary>
    public static string hub_filter_layout()
    {
        return GetString("hub_filter_layout");
    }
    /// <summary>
    /// Covers
    /// </summary>
    public static string hub_layout_covers()
    {
        return GetString("hub_layout_covers");
    }
    /// <summary>
    /// View game
    /// </summary>
    public static string hub_open_game()
    {
        return GetString("hub_open_game");
    }
    /// <summary>
    /// Play
    /// </summary>
    public static string hub_local_play()
    {
        return GetString("hub_local_play");
    }
    /// <summary>
    /// Play ({$store})
    /// </summary>
    public static string hub_local_play_from(object store)
    {
        return GetString("hub_local_play_from", ("store", store));
    }
    /// <summary>
    /// Install
    /// </summary>
    public static string hub_local_install()
    {
        return GetString("hub_local_install");
    }
    /// <summary>
    /// Install ({$store})
    /// </summary>
    public static string hub_local_install_from(object store)
    {
        return GetString("hub_local_install_from", ("store", store));
    }
    /// <summary>
    /// Show in Playnite
    /// </summary>
    public static string hub_local_show()
    {
        return GetString("hub_local_show");
    }
    /// <summary>
    /// Selected in your Playnite library.
    /// </summary>
    public static string hub_local_shown()
    {
        return GetString("hub_local_shown");
    }
    /// <summary>
    /// A filter in Playnite hides this game.
    /// </summary>
    public static string hub_local_hidden()
    {
        return GetString("hub_local_hidden");
    }
    /// <summary>
    /// Asked Playnite to start {$game}.
    /// </summary>
    public static string hub_local_starting(object game)
    {
        return GetString("hub_local_starting", ("game", game));
    }
    /// <summary>
    /// Asked Playnite to install {$game}.
    /// </summary>
    public static string hub_local_installing(object game)
    {
        return GetString("hub_local_installing", ("game", game));
    }
    /// <summary>
    /// This game is already running, or being installed or removed.
    /// </summary>
    public static string hub_local_busy()
    {
        return GetString("hub_local_busy");
    }
    /// <summary>
    /// This game has changed in Playnite. Refresh the page and try again.
    /// </summary>
    public static string hub_local_changed()
    {
        return GetString("hub_local_changed");
    }
    /// <summary>
    /// Rarity
    /// </summary>
    public static string hub_filter_rarity()
    {
        return GetString("hub_filter_rarity");
    }
    /// <summary>
    /// Period
    /// </summary>
    public static string hub_filter_period()
    {
        return GetString("hub_filter_period");
    }
    /// <summary>
    /// Mood
    /// </summary>
    public static string hub_filter_mood()
    {
        return GetString("hub_filter_mood");
    }
    /// <summary>
    /// Time available
    /// </summary>
    public static string hub_filter_time()
    {
        return GetString("hub_filter_time");
    }
    /// <summary>
    /// Year
    /// </summary>
    public static string hub_filter_year()
    {
        return GetString("hub_filter_year");
    }
    /// <summary>
    /// All time
    /// </summary>
    public static string hub_period_all()
    {
        return GetString("hub_period_all");
    }
    /// <summary>
    /// Last 365 days
    /// </summary>
    public static string hub_period_year()
    {
        return GetString("hub_period_year");
    }
    /// <summary>
    /// Last 30 days
    /// </summary>
    public static string hub_period_month()
    {
        return GetString("hub_period_month");
    }
    /// <summary>
    /// Last 7 days
    /// </summary>
    public static string hub_period_week()
    {
        return GetString("hub_period_week");
    }
    /// <summary>
    /// Playtime
    /// </summary>
    public static string hub_sort_playtime()
    {
        return GetString("hub_sort_playtime");
    }
    /// <summary>
    /// Name
    /// </summary>
    public static string hub_sort_name()
    {
        return GetString("hub_sort_name");
    }
    /// <summary>
    /// Last played
    /// </summary>
    public static string hub_sort_last_played()
    {
        return GetString("hub_sort_last_played");
    }
    /// <summary>
    /// Recently added
    /// </summary>
    public static string hub_sort_recently_added()
    {
        return GetString("hub_sort_recently_added");
    }
    /// <summary>
    /// Critic score
    /// </summary>
    public static string hub_sort_score()
    {
        return GetString("hub_sort_score");
    }
    /// <summary>
    /// List order
    /// </summary>
    public static string hub_sort_list_order()
    {
        return GetString("hub_sort_list_order");
    }
    /// <summary>
    /// Not started
    /// </summary>
    public static string hub_status_not_started()
    {
        return GetString("hub_status_not_started");
    }
    /// <summary>
    /// In progress
    /// </summary>
    public static string hub_status_in_progress()
    {
        return GetString("hub_status_in_progress");
    }
    /// <summary>
    /// Beaten
    /// </summary>
    public static string hub_status_beaten()
    {
        return GetString("hub_status_beaten");
    }
    /// <summary>
    /// Completed
    /// </summary>
    public static string hub_status_completed()
    {
        return GetString("hub_status_completed");
    }
    /// <summary>
    /// Shelved
    /// </summary>
    public static string hub_status_shelved()
    {
        return GetString("hub_status_shelved");
    }
    /// <summary>
    /// Dropped
    /// </summary>
    public static string hub_status_dropped()
    {
        return GetString("hub_status_dropped");
    }
    /// <summary>
    /// Ultra rare
    /// </summary>
    public static string hub_rarity_ultra_rare()
    {
        return GetString("hub_rarity_ultra_rare");
    }
    /// <summary>
    /// Rare
    /// </summary>
    public static string hub_rarity_rare()
    {
        return GetString("hub_rarity_rare");
    }
    /// <summary>
    /// Uncommon
    /// </summary>
    public static string hub_rarity_uncommon()
    {
        return GetString("hub_rarity_uncommon");
    }
    /// <summary>
    /// Common
    /// </summary>
    public static string hub_rarity_common()
    {
        return GetString("hub_rarity_common");
    }
    /// <summary>
    /// Relaxing
    /// </summary>
    public static string hub_mood_relaxing()
    {
        return GetString("hub_mood_relaxing");
    }
    /// <summary>
    /// Challenging
    /// </summary>
    public static string hub_mood_challenging()
    {
        return GetString("hub_mood_challenging");
    }
    /// <summary>
    /// Short
    /// </summary>
    public static string hub_mood_short()
    {
        return GetString("hub_mood_short");
    }
    /// <summary>
    /// Long
    /// </summary>
    public static string hub_mood_long()
    {
        return GetString("hub_mood_long");
    }
    /// <summary>
    /// Add to favorites
    /// </summary>
    public static string hub_action_favorite()
    {
        return GetString("hub_action_favorite");
    }
    /// <summary>
    /// Remove from favorites
    /// </summary>
    public static string hub_action_unfavorite()
    {
        return GetString("hub_action_unfavorite");
    }
    /// <summary>
    /// Hide
    /// </summary>
    public static string hub_action_hide()
    {
        return GetString("hub_action_hide");
    }
    /// <summary>
    /// Unhide
    /// </summary>
    public static string hub_action_unhide()
    {
        return GetString("hub_action_unhide");
    }
    /// <summary>
    /// Remove
    /// </summary>
    public static string hub_action_remove()
    {
        return GetString("hub_action_remove");
    }
    /// <summary>
    /// Mark completed
    /// </summary>
    public static string hub_action_complete()
    {
        return GetString("hub_action_complete");
    }
    /// <summary>
    /// Add to wishlist
    /// </summary>
    public static string hub_action_wishlist()
    {
        return GetString("hub_action_wishlist");
    }
    /// <summary>
    /// Generate
    /// </summary>
    public static string hub_generate()
    {
        return GetString("hub_generate");
    }
    /// <summary>
    /// Generating. This can take a few minutes...
    /// </summary>
    public static string hub_generating()
    {
        return GetString("hub_generating");
    }
    /// <summary>
    /// Search
    /// </summary>
    public static string hub_search()
    {
        return GetString("hub_search");
    }
    /// <summary>
    /// Search by game name
    /// </summary>
    public static string hub_search_hint()
    {
        return GetString("hub_search_hint");
    }
    /// <summary>
    /// Previous
    /// </summary>
    public static string hub_previous()
    {
        return GetString("hub_previous");
    }
    /// <summary>
    /// Next
    /// </summary>
    public static string hub_next()
    {
        return GetString("hub_next");
    }
    /// <summary>
    /// {$first} to {$last} of {$total}
    /// </summary>
    public static string hub_page_position(object first, object last, object total)
    {
        return GetString("hub_page_position", ("first", first), ("last", last), ("total", total));
    }
    /// <summary>
    /// Web version
    /// </summary>
    public static string hub_web_version()
    {
        return GetString("hub_web_version");
    }
    /// <summary>
    /// Native version
    /// </summary>
    public static string hub_native_version()
    {
        return GetString("hub_native_version");
    }
    /// <summary>
    /// Send
    /// </summary>
    public static string hub_chat_send()
    {
        return GetString("hub_chat_send");
    }
    /// <summary>
    /// Ask about your games
    /// </summary>
    public static string hub_chat_hint()
    {
        return GetString("hub_chat_hint");
    }
    /// <summary>
    /// New conversation
    /// </summary>
    public static string hub_chat_new()
    {
        return GetString("hub_chat_new");
    }
    /// <summary>
    /// Game Scrobbler could not answer. Please try again.
    /// </summary>
    public static string hub_chat_failed()
    {
        return GetString("hub_chat_failed");
    }
    /// <summary>
    /// Nothing to show yet.
    /// </summary>
    public static string hub_empty()
    {
        return GetString("hub_empty");
    }
    /// <summary>
    /// This feature uses AI and needs your consent. Select Generate to read the terms.
    /// </summary>
    public static string hub_error_ai_consent()
    {
        return GetString("hub_error_ai_consent");
    }
    /// <summary>
    /// There are no played games in your synced library yet.
    /// </summary>
    public static string hub_error_library_empty()
    {
        return GetString("hub_error_library_empty");
    }
    /// <summary>
    /// Too many requests. Wait a moment, then select Refresh.
    /// </summary>
    public static string hub_error_rate_limited()
    {
        return GetString("hub_error_rate_limited");
    }
    /// <summary>
    /// The change could not be saved. Please try again.
    /// </summary>
    public static string hub_error_change_failed()
    {
        return GetString("hub_error_change_failed");
    }
    /// <summary>
    /// The generation failed. Please try again.
    /// </summary>
    public static string hub_error_generation_failed()
    {
        return GetString("hub_error_generation_failed");
    }
    /// <summary>
    /// The generation is taking longer than usual. Select Refresh in a few minutes.
    /// </summary>
    public static string hub_error_generation_slow()
    {
        return GetString("hub_error_generation_slow");
    }
    /// <summary>
    /// Latest sessions
    /// </summary>
    public static string hub_home_recent_sessions()
    {
        return GetString("hub_home_recent_sessions");
    }
    /// <summary>
    /// Play a game, and your playtime, sessions and most played games show up here.
    /// </summary>
    public static string hub_home_no_playtime()
    {
        return GetString("hub_home_no_playtime");
    }
    /// <summary>
    /// Play next from your library
    /// </summary>
    public static string hub_play_next_title()
    {
        return GetString("hub_play_next_title");
    }
    /// <summary>
    /// Main story: {$time}
    /// </summary>
    public static string hub_main_story(object time)
    {
        return GetString("hub_main_story", ("time", time));
    }
    /// <summary>
    /// Playing now
    /// </summary>
    public static string hub_session_active()
    {
        return GetString("hub_session_active");
    }
    /// <summary>
    /// Added to library
    /// </summary>
    public static string hub_event_game_added()
    {
        return GetString("hub_event_game_added");
    }
    /// <summary>
    /// First played
    /// </summary>
    public static string hub_event_first_played()
    {
        return GetString("hub_event_first_played");
    }
    /// <summary>
    /// Achievement
    /// </summary>
    public static string hub_event_achievement()
    {
        return GetString("hub_event_achievement");
    }
    /// <summary>
    /// Unplayed
    /// </summary>
    public static string hub_library_unplayed()
    {
        return GetString("hub_library_unplayed");
    }
    /// <summary>
    /// Recently added
    /// </summary>
    public static string hub_library_recently_added()
    {
        return GetString("hub_library_recently_added");
    }
    /// <summary>
    /// Favorites
    /// </summary>
    public static string hub_library_favorites()
    {
        return GetString("hub_library_favorites");
    }
    /// <summary>
    /// Hidden
    /// </summary>
    public static string hub_library_hidden()
    {
        return GetString("hub_library_hidden");
    }
    /// <summary>
    /// Not played
    /// </summary>
    public static string hub_library_not_played()
    {
        return GetString("hub_library_not_played");
    }
    /// <summary>
    /// Not matched to a known game
    /// </summary>
    public static string hub_library_unmatched()
    {
        return GetString("hub_library_unmatched");
    }
    /// <summary>
    /// Favorite
    /// </summary>
    public static string hub_library_favorite()
    {
        return GetString("hub_library_favorite");
    }
    /// <summary>
    /// More options
    /// </summary>
    public static string hub_library_options()
    {
        return GetString("hub_library_options");
    }
    /// <summary>
    /// {$count} editions owned
    /// </summary>
    public static string hub_library_editions(object count)
    {
        return GetString("hub_library_editions", ("count", count));
    }
    /// <summary>
    /// Critics: {$score} of 100
    /// </summary>
    public static string hub_library_critics(object score)
    {
        return GetString("hub_library_critics", ("score", score));
    }
    /// <summary>
    /// No games match these filters.
    /// </summary>
    public static string hub_library_empty()
    {
        return GetString("hub_library_empty");
    }
    /// <summary>
    /// {$unlocked} of {$total} achievements
    /// </summary>
    public static string hub_library_achievements(object unlocked, object total)
    {
        return GetString("hub_library_achievements", ("unlocked", unlocked), ("total", total));
    }
    /// <summary>
    /// Last played {$date}
    /// </summary>
    public static string hub_library_last_played(object date)
    {
        return GetString("hub_library_last_played", ("date", date));
    }
    /// <summary>
    /// You have no lists yet.
    /// </summary>
    public static string hub_lists_none()
    {
        return GetString("hub_lists_none");
    }
    /// <summary>
    /// No games in this list match these filters.
    /// </summary>
    public static string hub_lists_empty()
    {
        return GetString("hub_lists_empty");
    }
    /// <summary>
    /// Latest unlocks
    /// </summary>
    public static string hub_achievements_latest()
    {
        return GetString("hub_achievements_latest");
    }
    /// <summary>
    /// By game
    /// </summary>
    public static string hub_achievements_by_game()
    {
        return GetString("hub_achievements_by_game");
    }
    /// <summary>
    /// By rarity
    /// </summary>
    public static string hub_achievements_by_rarity()
    {
        return GetString("hub_achievements_by_rarity");
    }
    /// <summary>
    /// By month
    /// </summary>
    public static string hub_achievements_by_month()
    {
        return GetString("hub_achievements_by_month");
    }
    /// <summary>
    /// Rarest
    /// </summary>
    public static string hub_achievements_showcase()
    {
        return GetString("hub_achievements_showcase");
    }
    /// <summary>
    /// Achievement completion
    /// </summary>
    public static string hub_achievements_completion()
    {
        return GetString("hub_achievements_completion");
    }
    /// <summary>
    /// Ultra rare unlocked
    /// </summary>
    public static string hub_achievements_ultra_rare()
    {
        return GetString("hub_achievements_ultra_rare");
    }
    /// <summary>
    /// Rarest: {$name}
    /// </summary>
    public static string hub_achievements_rarest(object name)
    {
        return GetString("hub_achievements_rarest", ("name", name));
    }
    /// <summary>
    /// Playtime by month
    /// </summary>
    public static string hub_stats_by_month()
    {
        return GetString("hub_stats_by_month");
    }
    /// <summary>
    /// Themes
    /// </summary>
    public static string hub_stats_themes()
    {
        return GetString("hub_stats_themes");
    }
    /// <summary>
    /// Developers and publishers
    /// </summary>
    public static string hub_stats_companies()
    {
        return GetString("hub_stats_companies");
    }
    /// <summary>
    /// Franchises
    /// </summary>
    public static string hub_stats_franchises()
    {
        return GetString("hub_stats_franchises");
    }
    /// <summary>
    /// Game modes
    /// </summary>
    public static string hub_stats_modes()
    {
        return GetString("hub_stats_modes");
    }
    /// <summary>
    /// Perspectives
    /// </summary>
    public static string hub_stats_perspectives()
    {
        return GetString("hub_stats_perspectives");
    }
    /// <summary>
    /// Engines
    /// </summary>
    public static string hub_stats_engines()
    {
        return GetString("hub_stats_engines");
    }
    /// <summary>
    /// Games by release year
    /// </summary>
    public static string hub_stats_release_years()
    {
        return GetString("hub_stats_release_years");
    }
    /// <summary>
    /// Achievements by year
    /// </summary>
    public static string hub_stats_achievement_years()
    {
        return GetString("hub_stats_achievement_years");
    }
    /// <summary>
    /// Story completion
    /// </summary>
    public static string hub_stats_completion()
    {
        return GetString("hub_stats_completion");
    }
    /// <summary>
    /// Past halfway
    /// </summary>
    public static string hub_stats_halfway()
    {
        return GetString("hub_stats_halfway");
    }
    /// <summary>
    /// Beyond the story
    /// </summary>
    public static string hub_stats_overplayed()
    {
        return GetString("hub_stats_overplayed");
    }
    /// <summary>
    /// Almost done
    /// </summary>
    public static string hub_stats_almost_done()
    {
        return GetString("hub_stats_almost_done");
    }
    /// <summary>
    /// Longest streak (days)
    /// </summary>
    public static string hub_stats_longest_streak()
    {
        return GetString("hub_stats_longest_streak");
    }
    /// <summary>
    /// Average session
    /// </summary>
    public static string hub_stats_average_session()
    {
        return GetString("hub_stats_average_session");
    }
    /// <summary>
    /// Longest session
    /// </summary>
    public static string hub_stats_longest_session()
    {
        return GetString("hub_stats_longest_session");
    }
    /// <summary>
    /// Most played weekday
    /// </summary>
    public static string hub_stats_favorite_day()
    {
        return GetString("hub_stats_favorite_day");
    }
    /// <summary>
    /// First game added
    /// </summary>
    public static string hub_stats_oldest_game()
    {
        return GetString("hub_stats_oldest_game");
    }
    /// <summary>
    /// AI picks
    /// </summary>
    public static string hub_ai_picks_title()
    {
        return GetString("hub_ai_picks_title");
    }
    /// <summary>
    /// New games
    /// </summary>
    public static string hub_wrapped_new_games()
    {
        return GetString("hub_wrapped_new_games");
    }
    /// <summary>
    /// Your gaming personality
    /// </summary>
    public static string hub_wrapped_personality()
    {
        return GetString("hub_wrapped_personality");
    }
    /// <summary>
    /// Your year
    /// </summary>
    public static string hub_wrapped_story()
    {
        return GetString("hub_wrapped_story");
    }
    /// <summary>
    /// Friends
    /// </summary>
    public static string hub_social_friends()
    {
        return GetString("hub_social_friends");
    }
    /// <summary>
    /// Games your friends play
    /// </summary>
    public static string hub_social_discovery()
    {
        return GetString("hub_social_discovery");
    }
    /// <summary>
    /// Discord servers
    /// </summary>
    public static string hub_social_servers()
    {
        return GetString("hub_social_servers");
    }
    /// <summary>
    /// Discord connections
    /// </summary>
    public static string hub_social_accounts()
    {
        return GetString("hub_social_accounts");
    }
    /// <summary>
    /// {$time} on average
    /// </summary>
    public static string hub_social_average(object time)
    {
        return GetString("hub_social_average", ("time", time));
    }
    /// <summary>
    /// {$count} games in common
    /// </summary>
    public static string hub_social_shared(object count)
    {
        return GetString("hub_social_shared", ("count", count));
    }
    /// <summary>
    /// Nothing to show. Connect Steam under Account settings first.
    /// </summary>
    public static string hub_social_empty()
    {
        return GetString("hub_social_empty");
    }
    /// <summary>
    /// This is not available for your account. If you have not linked a Game Scrobbler account yet, do that in the plugin settings first.
    /// </summary>
    public static string hub_error_not_available()
    {
        return GetString("hub_error_not_available");
    }
    /// <summary>
    /// Could not copy, because another program is using the clipboard. Please try again.
    /// </summary>
    public static string hub_error_copy()
    {
        return GetString("hub_error_copy");
    }
    /// <summary>
    /// The file could not be downloaded. Please try again.
    /// </summary>
    public static string hub_error_download()
    {
        return GetString("hub_error_download");
    }
    /// <summary>
    /// The file could not be saved there. Choose another folder.
    /// </summary>
    public static string hub_error_save()
    {
        return GetString("hub_error_save");
    }
    /// <summary>
    /// Nothing was saved.
    /// </summary>
    public static string hub_nothing_saved()
    {
        return GetString("hub_nothing_saved");
    }
    /// <summary>
    /// Back
    /// </summary>
    public static string hub_back()
    {
        return GetString("hub_back");
    }
    /// <summary>
    /// Cancel
    /// </summary>
    public static string hub_cancel()
    {
        return GetString("hub_cancel");
    }
    /// <summary>
    /// Save
    /// </summary>
    public static string hub_save()
    {
        return GetString("hub_save");
    }
    /// <summary>
    /// Saved.
    /// </summary>
    public static string hub_saved()
    {
        return GetString("hub_saved");
    }
    /// <summary>
    /// Add
    /// </summary>
    public static string hub_add()
    {
        return GetString("hub_add");
    }
    /// <summary>
    /// Edit
    /// </summary>
    public static string hub_edit()
    {
        return GetString("hub_edit");
    }
    /// <summary>
    /// Create
    /// </summary>
    public static string hub_create()
    {
        return GetString("hub_create");
    }
    /// <summary>
    /// Delete
    /// </summary>
    public static string hub_delete()
    {
        return GetString("hub_delete");
    }
    /// <summary>
    /// Copy text
    /// </summary>
    public static string hub_copy()
    {
        return GetString("hub_copy");
    }
    /// <summary>
    /// Copied.
    /// </summary>
    public static string hub_copied()
    {
        return GetString("hub_copied");
    }
    /// <summary>
    /// Connect
    /// </summary>
    public static string hub_connect()
    {
        return GetString("hub_connect");
    }
    /// <summary>
    /// Opened in your browser. Select Refresh when you are done there.
    /// </summary>
    public static string hub_opened_browser()
    {
        return GetString("hub_opened_browser");
    }
    /// <summary>
    /// Move up
    /// </summary>
    public static string hub_move_up()
    {
        return GetString("hub_move_up");
    }
    /// <summary>
    /// Move down
    /// </summary>
    public static string hub_move_down()
    {
        return GetString("hub_move_down");
    }
    /// <summary>
    /// Not set
    /// </summary>
    public static string hub_none()
    {
        return GetString("hub_none");
    }
    /// <summary>
    /// On
    /// </summary>
    public static string hub_on()
    {
        return GetString("hub_on");
    }
    /// <summary>
    /// Off
    /// </summary>
    public static string hub_off()
    {
        return GetString("hub_off");
    }
    /// <summary>
    /// Turn on
    /// </summary>
    public static string hub_turn_on()
    {
        return GetString("hub_turn_on");
    }
    /// <summary>
    /// Turn off
    /// </summary>
    public static string hub_turn_off()
    {
        return GetString("hub_turn_off");
    }
    /// <summary>
    /// Since {$time}
    /// </summary>
    public static string hub_playing_since(object time)
    {
        return GetString("hub_playing_since", ("time", time));
    }
    /// <summary>
    /// Your status and rating
    /// </summary>
    public static string hub_game_yours()
    {
        return GetString("hub_game_yours");
    }
    /// <summary>
    /// Your rating (1 to 10)
    /// </summary>
    public static string hub_game_rating()
    {
        return GetString("hub_game_rating");
    }
    /// <summary>
    /// Times played
    /// </summary>
    public static string hub_game_play_count()
    {
        return GetString("hub_game_play_count");
    }
    /// <summary>
    /// Main story
    /// </summary>
    public static string hub_game_main_story()
    {
        return GetString("hub_game_main_story");
    }
    /// <summary>
    /// Completionist
    /// </summary>
    public static string hub_game_completionist()
    {
        return GetString("hub_game_completionist");
    }
    /// <summary>
    /// Average player
    /// </summary>
    public static string hub_game_community()
    {
        return GetString("hub_game_community");
    }
    /// <summary>
    /// In this list
    /// </summary>
    public static string hub_game_in_list()
    {
        return GetString("hub_game_in_list");
    }
    /// <summary>
    /// Open game page
    /// </summary>
    public static string hub_game_public_page()
    {
        return GetString("hub_game_public_page");
    }
    /// <summary>
    /// Deals
    /// </summary>
    public static string hub_deals()
    {
        return GetString("hub_deals");
    }
    /// <summary>
    /// There are no deals for games in your library right now.
    /// </summary>
    public static string hub_deals_none()
    {
        return GetString("hub_deals_none");
    }
    /// <summary>
    /// Regular price {$price}
    /// </summary>
    public static string hub_deals_regular(object price)
    {
        return GetString("hub_deals_regular", ("price", price));
    }
    /// <summary>
    /// Lowest price so far
    /// </summary>
    public static string hub_deals_best()
    {
        return GetString("hub_deals_best");
    }
    /// <summary>
    /// Open store
    /// </summary>
    public static string hub_deals_open()
    {
        return GetString("hub_deals_open");
    }
    /// <summary>
    /// Group by
    /// </summary>
    public static string hub_universe_group()
    {
        return GetString("hub_universe_group");
    }
    /// <summary>
    /// Genres
    /// </summary>
    public static string hub_universe_genres()
    {
        return GetString("hub_universe_genres");
    }
    /// <summary>
    /// Libraries
    /// </summary>
    public static string hub_universe_libraries()
    {
        return GetString("hub_universe_libraries");
    }
    /// <summary>
    /// Released on
    /// </summary>
    public static string hub_universe_devices()
    {
        return GetString("hub_universe_devices");
    }
    /// <summary>
    /// These groups are made from the games you have played. Genres and Libraries also show the games you have not played yet.
    /// </summary>
    public static string hub_universe_unplayed()
    {
        return GetString("hub_universe_unplayed");
    }
    /// <summary>
    /// Games by playtime
    /// </summary>
    public static string hub_stats_playtime_spread()
    {
        return GetString("hub_stats_playtime_spread");
    }
    /// <summary>
    /// Backlog
    /// </summary>
    public static string hub_stats_backlog()
    {
        return GetString("hub_stats_backlog");
    }
    /// <summary>
    /// Playtime by release year
    /// </summary>
    public static string hub_stats_release_playtime()
    {
        return GetString("hub_stats_release_playtime");
    }
    /// <summary>
    /// Under {$time}
    /// </summary>
    public static string hub_bucket_under(object time)
    {
        return GetString("hub_bucket_under", ("time", time));
    }
    /// <summary>
    /// Over {$time}
    /// </summary>
    public static string hub_bucket_over(object time)
    {
        return GetString("hub_bucket_over", ("time", time));
    }
    /// <summary>
    /// {$from} to {$to}
    /// </summary>
    public static string hub_bucket_range(object from, object to)
    {
        return GetString("hub_bucket_range", ("from", from), ("to", to));
    }
    /// <summary>
    /// Saved conversations
    /// </summary>
    public static string hub_chat_history()
    {
        return GetString("hub_chat_history");
    }
    /// <summary>
    /// Current conversation
    /// </summary>
    public static string hub_chat_current()
    {
        return GetString("hub_chat_current");
    }
    /// <summary>
    /// More questions
    /// </summary>
    public static string hub_chat_more()
    {
        return GetString("hub_chat_more");
    }
    /// <summary>
    /// What kind of gamer am I?
    /// </summary>
    public static string hub_chat_prompt_kind()
    {
        return GetString("hub_chat_prompt_kind");
    }
    /// <summary>
    /// Describe my gaming personality in 3 words
    /// </summary>
    public static string hub_chat_prompt_three_words()
    {
        return GetString("hub_chat_prompt_three_words");
    }
    /// <summary>
    /// What does my library say about me?
    /// </summary>
    public static string hub_chat_prompt_about_me()
    {
        return GetString("hub_chat_prompt_about_me");
    }
    /// <summary>
    /// What is the most impressive thing in my library?
    /// </summary>
    public static string hub_chat_prompt_impressive()
    {
        return GetString("hub_chat_prompt_impressive");
    }
    /// <summary>
    /// Which of my achievements are rarest?
    /// </summary>
    public static string hub_chat_prompt_rarest()
    {
        return GetString("hub_chat_prompt_rarest");
    }
    /// <summary>
    /// Write a brag-worthy summary of my gaming stats
    /// </summary>
    public static string hub_chat_prompt_brag()
    {
        return GetString("hub_chat_prompt_brag");
    }
    /// <summary>
    /// What genre do I play most?
    /// </summary>
    public static string hub_chat_prompt_genre()
    {
        return GetString("hub_chat_prompt_genre");
    }
    /// <summary>
    /// What are my top 5 most-played games?
    /// </summary>
    public static string hub_chat_prompt_top_games()
    {
        return GetString("hub_chat_prompt_top_games");
    }
    /// <summary>
    /// How many hours have I sunk into my top genre?
    /// </summary>
    public static string hub_chat_prompt_genre_hours()
    {
        return GetString("hub_chat_prompt_genre_hours");
    }
    /// <summary>
    /// Recommend something I might have overlooked
    /// </summary>
    public static string hub_chat_prompt_overlooked()
    {
        return GetString("hub_chat_prompt_overlooked");
    }
    /// <summary>
    /// What games should I play next from my library?
    /// </summary>
    public static string hub_chat_prompt_next()
    {
        return GetString("hub_chat_prompt_next");
    }
    /// <summary>
    /// Suggest games I don't own that match my taste
    /// </summary>
    public static string hub_chat_prompt_not_owned()
    {
        return GetString("hub_chat_prompt_not_owned");
    }
    /// <summary>
    /// What patterns do you see in my gaming habits?
    /// </summary>
    public static string hub_chat_prompt_patterns()
    {
        return GetString("hub_chat_prompt_patterns");
    }
    /// <summary>
    /// Do I tend to finish games or abandon them?
    /// </summary>
    public static string hub_chat_prompt_finish_or_not()
    {
        return GetString("hub_chat_prompt_finish_or_not");
    }
    /// <summary>
    /// Am I a casual or hardcore gamer based on my data?
    /// </summary>
    public static string hub_chat_prompt_casual()
    {
        return GetString("hub_chat_prompt_casual");
    }
    /// <summary>
    /// Which games have I played the most recently?
    /// </summary>
    public static string hub_chat_prompt_recent()
    {
        return GetString("hub_chat_prompt_recent");
    }
    /// <summary>
    /// What era of games dominates my library?
    /// </summary>
    public static string hub_chat_prompt_era()
    {
        return GetString("hub_chat_prompt_era");
    }
    /// <summary>
    /// Which games should I finally finish?
    /// </summary>
    public static string hub_chat_prompt_should_finish()
    {
        return GetString("hub_chat_prompt_should_finish");
    }
    /// <summary>
    /// What hidden gems are buried in my library?
    /// </summary>
    public static string hub_chat_prompt_hidden_gems()
    {
        return GetString("hub_chat_prompt_hidden_gems");
    }
    /// <summary>
    /// Give me an honest review of my gaming habits
    /// </summary>
    public static string hub_chat_prompt_review()
    {
        return GetString("hub_chat_prompt_review");
    }
    /// <summary>
    /// There are no saved conversations.
    /// </summary>
    public static string hub_chat_none()
    {
        return GetString("hub_chat_none");
    }
    /// <summary>
    /// Delete the conversation "{$title}"? This cannot be undone.
    /// </summary>
    public static string hub_chat_delete_confirm(object title)
    {
        return GetString("hub_chat_delete_confirm", ("title", title));
    }
    /// <summary>
    /// One-time consent for the AI features
    /// </summary>
    public static string hub_consent_title()
    {
        return GetString("hub_consent_title");
    }
    /// <summary>
    /// What we share with the AI:
    /// </summary>
    public static string hub_consent_shared()
    {
        return GetString("hub_consent_shared");
    }
    /// <summary>
    /// Game names, playtime, genres, and other library metadata
    /// </summary>
    public static string hub_consent_shared_library()
    {
        return GetString("hub_consent_shared_library");
    }
    /// <summary>
    /// Achievement data (if available)
    /// </summary>
    public static string hub_consent_shared_achievements()
    {
        return GetString("hub_consent_shared_achievements");
    }
    /// <summary>
    /// Your display name, but not your email address or account IDs
    /// </summary>
    public static string hub_consent_shared_name()
    {
        return GetString("hub_consent_shared_name");
    }
    /// <summary>
    /// Your gaming data is sent to OpenAI through Vercel's AI gateway to generate your result. We store results and chats on our servers until they are replaced or deleted. We never sell your data, and we do not use it to train AI models. You can revoke consent at any time in your settings. This does not delete existing AI data. In Chat you can permanently delete saved chats. To permanently delete all your AI data, use "Delete My Data" in your settings; this also deletes your account and gaming data.
    /// </summary>
    public static string hub_consent_privacy()
    {
        return GetString("hub_consent_privacy");
    }
    /// <summary>
    /// This is a one-time consent. All AI features will be unlocked.
    /// </summary>
    public static string hub_consent_scope()
    {
        return GetString("hub_consent_scope");
    }
    /// <summary>
    /// I agree, unlock AI features
    /// </summary>
    public static string hub_consent_agree()
    {
        return GetString("hub_consent_agree");
    }
    /// <summary>
    /// You have agreed to the AI terms below.
    /// </summary>
    public static string hub_consent_given()
    {
        return GetString("hub_consent_given");
    }
    /// <summary>
    /// You have not agreed to the AI terms below, so the AI features are locked.
    /// </summary>
    public static string hub_consent_not_given()
    {
        return GetString("hub_consent_not_given");
    }
    /// <summary>
    /// Withdraw consent
    /// </summary>
    public static string hub_consent_withdraw()
    {
        return GetString("hub_consent_withdraw");
    }
    /// <summary>
    /// Withdraw your consent? The AI features are locked until you agree again. Existing AI texts and chats are kept.
    /// </summary>
    public static string hub_consent_withdraw_confirm()
    {
        return GetString("hub_consent_withdraw_confirm");
    }
    /// <summary>
    /// Create public link
    /// </summary>
    public static string hub_share_create()
    {
        return GetString("hub_share_create");
    }
    /// <summary>
    /// Create a public link? Anyone who has it can see this Wrapped until you stop sharing it.
    /// </summary>
    public static string hub_share_create_confirm()
    {
        return GetString("hub_share_create_confirm");
    }
    /// <summary>
    /// Copy link
    /// </summary>
    public static string hub_share_copy()
    {
        return GetString("hub_share_copy");
    }
    /// <summary>
    /// Open in browser
    /// </summary>
    public static string hub_share_open()
    {
        return GetString("hub_share_open");
    }
    /// <summary>
    /// Show my name
    /// </summary>
    public static string hub_share_show_name()
    {
        return GetString("hub_share_show_name");
    }
    /// <summary>
    /// Hide my name
    /// </summary>
    public static string hub_share_hide_name()
    {
        return GetString("hub_share_hide_name");
    }
    /// <summary>
    /// Stop sharing
    /// </summary>
    public static string hub_share_stop()
    {
        return GetString("hub_share_stop");
    }
    /// <summary>
    /// Stop sharing? The public link stops working.
    /// </summary>
    public static string hub_share_stop_confirm()
    {
        return GetString("hub_share_stop_confirm");
    }
    /// <summary>
    /// Save image
    /// </summary>
    public static string hub_share_save_card()
    {
        return GetString("hub_share_save_card");
    }
    /// <summary>
    /// New list
    /// </summary>
    public static string hub_lists_new()
    {
        return GetString("hub_lists_new");
    }
    /// <summary>
    /// Edit list
    /// </summary>
    public static string hub_lists_edit()
    {
        return GetString("hub_lists_edit");
    }
    /// <summary>
    /// Description
    /// </summary>
    public static string hub_lists_description()
    {
        return GetString("hub_lists_description");
    }
    /// <summary>
    /// Enter a name first.
    /// </summary>
    public static string hub_lists_name_missing()
    {
        return GetString("hub_lists_name_missing");
    }
    /// <summary>
    /// Delete the list "{$name}"? This cannot be undone.
    /// </summary>
    public static string hub_lists_delete_confirm(object name)
    {
        return GetString("hub_lists_delete_confirm", ("name", name));
    }
    /// <summary>
    /// Add a game
    /// </summary>
    public static string hub_lists_add_game()
    {
        return GetString("hub_lists_add_game");
    }
    /// <summary>
    /// Added {$title}.
    /// </summary>
    public static string hub_lists_added(object title)
    {
        return GetString("hub_lists_added", ("title", title));
    }
    /// <summary>
    /// Search for a game to add it to this list.
    /// </summary>
    public static string hub_lists_search_hint()
    {
        return GetString("hub_lists_search_hint");
    }
    /// <summary>
    /// No games found.
    /// </summary>
    public static string hub_lists_not_found()
    {
        return GetString("hub_lists_not_found");
    }
    /// <summary>
    /// Note
    /// </summary>
    public static string hub_lists_note()
    {
        return GetString("hub_lists_note");
    }
    /// <summary>
    /// Choose how you finished this game. It then leaves the list.
    /// </summary>
    public static string hub_lists_finish_hint()
    {
        return GetString("hub_lists_finish_hint");
    }
    /// <summary>
    /// Import
    /// </summary>
    public static string hub_import()
    {
        return GetString("hub_import");
    }
    /// <summary>
    /// Wishlists of your connected accounts
    /// </summary>
    public static string hub_import_wishlists()
    {
        return GetString("hub_import_wishlists");
    }
    /// <summary>
    /// {$platform} wishlist
    /// </summary>
    public static string hub_import_wishlist(object platform)
    {
        return GetString("hub_import_wishlist", ("platform", platform));
    }
    /// <summary>
    /// No Steam or GOG account is connected.
    /// </summary>
    public static string hub_import_no_accounts()
    {
        return GetString("hub_import_no_accounts");
    }
    /// <summary>
    /// Import a file
    /// </summary>
    public static string hub_import_file()
    {
        return GetString("hub_import_file");
    }
    /// <summary>
    /// Exported from
    /// </summary>
    public static string hub_import_format()
    {
        return GetString("hub_import_format");
    }
    /// <summary>
    /// Other (CSV or JSON)
    /// </summary>
    public static string hub_import_generic()
    {
        return GetString("hub_import_generic");
    }
    /// <summary>
    /// Choose file
    /// </summary>
    public static string hub_import_choose()
    {
        return GetString("hub_import_choose");
    }
    /// <summary>
    /// No file was chosen.
    /// </summary>
    public static string hub_import_no_file()
    {
        return GetString("hub_import_no_file");
    }
    /// <summary>
    /// The file is empty or larger than 1 MB.
    /// </summary>
    public static string hub_import_too_large()
    {
        return GetString("hub_import_too_large");
    }
    /// <summary>
    /// The file could not be read.
    /// </summary>
    public static string hub_import_unreadable()
    {
        return GetString("hub_import_unreadable");
    }
    /// <summary>
    /// Preview import
    /// </summary>
    public static string hub_import_preview()
    {
        return GetString("hub_import_preview");
    }
    /// <summary>
    /// Import these games
    /// </summary>
    public static string hub_import_apply()
    {
        return GetString("hub_import_apply");
    }
    /// <summary>
    /// Nothing has been changed yet. Only games that were found are added.
    /// </summary>
    public static string hub_import_apply_hint()
    {
        return GetString("hub_import_apply_hint");
    }
    /// <summary>
    /// {$matched} of {$total} games found
    /// </summary>
    public static string hub_import_matched(object matched, object total)
    {
        return GetString("hub_import_matched", ("matched", matched), ("total", total));
    }
    /// <summary>
    /// Found
    /// </summary>
    public static string hub_import_found()
    {
        return GetString("hub_import_found");
    }
    /// <summary>
    /// Not found
    /// </summary>
    public static string hub_import_not_found()
    {
        return GetString("hub_import_not_found");
    }
    /// <summary>
    /// New games
    /// </summary>
    public static string hub_import_new()
    {
        return GetString("hub_import_new");
    }
    /// <summary>
    /// Already in the list
    /// </summary>
    public static string hub_import_present()
    {
        return GetString("hub_import_present");
    }
    /// <summary>
    /// User name
    /// </summary>
    public static string hub_import_username()
    {
        return GetString("hub_import_username");
    }
    /// <summary>
    /// Web API key
    /// </summary>
    public static string hub_import_key()
    {
        return GetString("hub_import_key");
    }
    /// <summary>
    /// Disconnect
    /// </summary>
    public static string hub_disconnect()
    {
        return GetString("hub_disconnect");
    }
    /// <summary>
    /// Disconnect {$name}? Data that was already synced is kept.
    /// </summary>
    public static string hub_disconnect_confirm(object name)
    {
        return GetString("hub_disconnect_confirm", ("name", name));
    }
    /// <summary>
    /// Disconnect and delete data
    /// </summary>
    public static string hub_disconnect_delete()
    {
        return GetString("hub_disconnect_delete");
    }
    /// <summary>
    /// Disconnect {$name} and delete everything synced from it? This cannot be undone.
    /// </summary>
    public static string hub_disconnect_delete_confirm(object name)
    {
        return GetString("hub_disconnect_delete_confirm", ("name", name));
    }
    /// <summary>
    /// Refresh friends
    /// </summary>
    public static string hub_social_refresh()
    {
        return GetString("hub_social_refresh");
    }
    /// <summary>
    /// Co-op planner
    /// </summary>
    public static string hub_social_coop()
    {
        return GetString("hub_social_coop");
    }
    /// <summary>
    /// Games in common
    /// </summary>
    public static string hub_social_both()
    {
        return GetString("hub_social_both");
    }
    /// <summary>
    /// You: {$time}
    /// </summary>
    public static string hub_social_your_time(object time)
    {
        return GetString("hub_social_your_time", ("time", time));
    }
    /// <summary>
    /// Add 2 to {$max} friends to see games that all of you own.
    /// </summary>
    public static string hub_coop_hint(object max)
    {
        return GetString("hub_coop_hint", ("max", max));
    }
    /// <summary>
    /// You can select up to {$max} friends.
    /// </summary>
    public static string hub_coop_full(object max)
    {
        return GetString("hub_coop_full", ("max", max));
    }
    /// <summary>
    /// Games for {$count} players
    /// </summary>
    public static string hub_coop_games(object count)
    {
        return GetString("hub_coop_games", ("count", count));
    }
    /// <summary>
    /// No multiplayer games in common were found.
    /// </summary>
    public static string hub_coop_none()
    {
        return GetString("hub_coop_none");
    }
    /// <summary>
    /// Online co-op
    /// </summary>
    public static string hub_coop_online()
    {
        return GetString("hub_coop_online");
    }
    /// <summary>
    /// Up to {$count} players
    /// </summary>
    public static string hub_coop_players(object count)
    {
        return GetString("hub_coop_players", ("count", count));
    }
    /// <summary>
    /// Fits your group
    /// </summary>
    public static string hub_coop_fits()
    {
        return GetString("hub_coop_fits");
    }
    /// <summary>
    /// Selected
    /// </summary>
    public static string hub_coop_selected()
    {
        return GetString("hub_coop_selected");
    }
    /// <summary>
    /// Connected accounts
    /// </summary>
    public static string hub_account_connected()
    {
        return GetString("hub_account_connected");
    }
    /// <summary>
    /// Public page
    /// </summary>
    public static string hub_account_public_page()
    {
        return GetString("hub_account_public_page");
    }
    /// <summary>
    /// Now playing
    /// </summary>
    public static string hub_account_now_playing()
    {
        return GetString("hub_account_now_playing");
    }
    /// <summary>
    /// AI features
    /// </summary>
    public static string hub_account_ai()
    {
        return GetString("hub_account_ai");
    }
    /// <summary>
    /// Your data
    /// </summary>
    public static string hub_account_data()
    {
        return GetString("hub_account_data");
    }
    /// <summary>
    /// No accounts are connected.
    /// </summary>
    public static string hub_account_none()
    {
        return GetString("hub_account_none");
    }
    /// <summary>
    /// Connect more
    /// </summary>
    public static string hub_account_more()
    {
        return GetString("hub_account_more");
    }
    /// <summary>
    /// There is nothing else to connect.
    /// </summary>
    public static string hub_account_all_connected()
    {
        return GetString("hub_account_all_connected");
    }
    /// <summary>
    /// You sign in to a platform on its own website, so Connect opens Game Scrobbler in your browser.
    /// </summary>
    public static string hub_account_connect_hint()
    {
        return GetString("hub_account_connect_hint");
    }
    /// <summary>
    /// Last sync failed
    /// </summary>
    public static string hub_account_error()
    {
        return GetString("hub_account_error");
    }
    /// <summary>
    /// Synced {$time}
    /// </summary>
    public static string hub_account_synced(object time)
    {
        return GetString("hub_account_synced", ("time", time));
    }
    /// <summary>
    /// Sync now
    /// </summary>
    public static string hub_account_sync()
    {
        return GetString("hub_account_sync");
    }
    /// <summary>
    /// Name shown for this account
    /// </summary>
    public static string hub_account_label()
    {
        return GetString("hub_account_label");
    }
    /// <summary>
    /// Who can see it
    /// </summary>
    public static string hub_account_privacy()
    {
        return GetString("hub_account_privacy");
    }
    /// <summary>
    /// This is your main account, so it cannot be disconnected.
    /// </summary>
    public static string hub_account_primary()
    {
        return GetString("hub_account_primary");
    }
    /// <summary>
    /// Everyone
    /// </summary>
    public static string hub_privacy_public()
    {
        return GetString("hub_privacy_public");
    }
    /// <summary>
    /// Friends only
    /// </summary>
    public static string hub_privacy_friends()
    {
        return GetString("hub_privacy_friends");
    }
    /// <summary>
    /// Only me
    /// </summary>
    public static string hub_privacy_private()
    {
        return GetString("hub_privacy_private");
    }
    /// <summary>
    /// Your page address
    /// </summary>
    public static string hub_profile_handle_title()
    {
        return GetString("hub_profile_handle_title");
    }
    /// <summary>
    /// Handle (gamescrobbler.com/@handle)
    /// </summary>
    public static string hub_profile_handle()
    {
        return GetString("hub_profile_handle");
    }
    /// <summary>
    /// Change your handle? Links to @{$handle} stop working.
    /// </summary>
    public static string hub_profile_change_confirm(object handle)
    {
        return GetString("hub_profile_change_confirm", ("handle", handle));
    }
    /// <summary>
    /// Give up handle
    /// </summary>
    public static string hub_profile_release()
    {
        return GetString("hub_profile_release");
    }
    /// <summary>
    /// Give up @{$handle}? Links to it stop working, and someone else can take it later.
    /// </summary>
    public static string hub_profile_release_confirm(object handle)
    {
        return GetString("hub_profile_release_confirm", ("handle", handle));
    }
    /// <summary>
    /// This handle is taken.
    /// </summary>
    public static string hub_profile_taken()
    {
        return GetString("hub_profile_taken");
    }
    /// <summary>
    /// A handle needs {$min} to {$max} characters.
    /// </summary>
    public static string hub_profile_length(object min, object max)
    {
        return GetString("hub_profile_length", ("min", min), ("max", max));
    }
    /// <summary>
    /// This handle cannot be used. Try letters and numbers only.
    /// </summary>
    public static string hub_profile_invalid()
    {
        return GetString("hub_profile_invalid");
    }
    /// <summary>
    /// Your public page is off. It can only be turned on from the website.
    /// </summary>
    public static string hub_profile_off()
    {
        return GetString("hub_profile_off");
    }
    /// <summary>
    /// Open website settings
    /// </summary>
    public static string hub_profile_turn_on()
    {
        return GetString("hub_profile_turn_on");
    }
    /// <summary>
    /// What your public page shows
    /// </summary>
    public static string hub_profile_sections()
    {
        return GetString("hub_profile_sections");
    }
    /// <summary>
    /// Appear in search engines
    /// </summary>
    public static string hub_profile_indexing()
    {
        return GetString("hub_profile_indexing");
    }
    /// <summary>
    /// Share what I am playing
    /// </summary>
    public static string hub_playing_share()
    {
        return GetString("hub_playing_share");
    }
    /// <summary>
    /// Anyone with the link can see the game you are playing.
    /// </summary>
    public static string hub_playing_share_hint()
    {
        return GetString("hub_playing_share_hint");
    }
    /// <summary>
    /// Copy image link
    /// </summary>
    public static string hub_playing_copy_image()
    {
        return GetString("hub_playing_copy_image");
    }
    /// <summary>
    /// Copy Markdown
    /// </summary>
    public static string hub_playing_copy_markdown()
    {
        return GetString("hub_playing_copy_markdown");
    }
    /// <summary>
    /// Replace link
    /// </summary>
    public static string hub_playing_rotate()
    {
        return GetString("hub_playing_rotate");
    }
    /// <summary>
    /// Replace the link? Everywhere you used the old one, it stops working.
    /// </summary>
    public static string hub_playing_rotate_confirm()
    {
        return GetString("hub_playing_rotate_confirm");
    }
    /// <summary>
    /// Wishlist history
    /// </summary>
    public static string hub_data_wishlist()
    {
        return GetString("hub_data_wishlist");
    }
    /// <summary>
    /// Keeps a record of when games were added to and removed from your wishlist.
    /// </summary>
    public static string hub_data_wishlist_hint()
    {
        return GetString("hub_data_wishlist_hint");
    }
    /// <summary>
    /// Export
    /// </summary>
    public static string hub_data_export()
    {
        return GetString("hub_data_export");
    }
    /// <summary>
    /// Save a copy of your Game Scrobbler data as a JSON file.
    /// </summary>
    public static string hub_data_export_hint()
    {
        return GetString("hub_data_export_hint");
    }
    /// <summary>
    /// Save my data
    /// </summary>
    public static string hub_data_export_save()
    {
        return GetString("hub_data_export_save");
    }
    /// <summary>
    /// To delete your data, use Delete My Data in the plugin settings.
    /// </summary>
    public static string hub_data_delete_hint()
    {
        return GetString("hub_data_delete_hint");
    }
    /// <summary>
    /// Count by
    /// </summary>
    public static string hub_filter_measure()
    {
        return GetString("hub_filter_measure");
    }
    /// <summary>
    /// Month
    /// </summary>
    public static string hub_filter_month()
    {
        return GetString("hub_filter_month");
    }
    /// <summary>
    /// Calendar
    /// </summary>
    public static string hub_layout_calendar()
    {
        return GetString("hub_layout_calendar");
    }
    /// <summary>
    /// + {$count} more
    /// </summary>
    public static string hub_more(object count)
    {
        return GetString("hub_more", ("count", count));
    }
    /// <summary>
    /// Show more
    /// </summary>
    public static string hub_show_more()
    {
        return GetString("hub_show_more");
    }
    /// <summary>
    /// Show all {$count}
    /// </summary>
    public static string hub_table_all(object count)
    {
        return GetString("hub_table_all", ("count", count));
    }
    /// <summary>
    /// Other
    /// </summary>
    public static string hub_other()
    {
        return GetString("hub_other");
    }
    /// <summary>
    /// {$count} games
    /// </summary>
    public static string hub_games_count(object count)
    {
        return GetString("hub_games_count", ("count", count));
    }
    /// <summary>
    /// Any
    /// </summary>
    public static string hub_any_time()
    {
        return GetString("hub_any_time");
    }
    /// <summary>
    /// Just now
    /// </summary>
    public static string hub_ago_now()
    {
        return GetString("hub_ago_now");
    }
    /// <summary>
    /// {$count} min ago
    /// </summary>
    public static string hub_ago_minutes(object count)
    {
        return GetString("hub_ago_minutes", ("count", count));
    }
    /// <summary>
    /// {$count} h ago
    /// </summary>
    public static string hub_ago_hours(object count)
    {
        return GetString("hub_ago_hours", ("count", count));
    }
    /// <summary>
    /// Today
    /// </summary>
    public static string hub_ago_today()
    {
        return GetString("hub_ago_today");
    }
    /// <summary>
    /// Yesterday
    /// </summary>
    public static string hub_ago_yesterday()
    {
        return GetString("hub_ago_yesterday");
    }
    /// <summary>
    /// {$count} days ago
    /// </summary>
    public static string hub_ago_days(object count)
    {
        return GetString("hub_ago_days", ("count", count));
    }
    /// <summary>
    /// Today, {$date}
    /// </summary>
    public static string hub_day_today(object date)
    {
        return GetString("hub_day_today", ("date", date));
    }
    /// <summary>
    /// Yesterday, {$date}
    /// </summary>
    public static string hub_day_yesterday(object date)
    {
        return GetString("hub_day_yesterday", ("date", date));
    }
    /// <summary>
    /// This was changed on another device in the meantime. Select Refresh, then try again.
    /// </summary>
    public static string hub_error_changed_elsewhere()
    {
        return GetString("hub_error_changed_elsewhere");
    }
    /// <summary>
    /// Play queue
    /// </summary>
    public static string hub_queue()
    {
        return GetString("hub_queue");
    }
    /// <summary>
    /// Your queue is empty. Add games from their page or menu.
    /// </summary>
    public static string hub_queue_empty()
    {
        return GetString("hub_queue_empty");
    }
    /// <summary>
    /// Add to queue
    /// </summary>
    public static string hub_queue_add()
    {
        return GetString("hub_queue_add");
    }
    /// <summary>
    /// Remove from queue
    /// </summary>
    public static string hub_queue_remove()
    {
        return GetString("hub_queue_remove");
    }
    /// <summary>
    /// The queue holds up to {$max} games.
    /// </summary>
    public static string hub_queue_full(object max)
    {
        return GetString("hub_queue_full", ("max", max));
    }
    /// <summary>
    /// Added {$title} to your queue.
    /// </summary>
    public static string hub_queue_added(object title)
    {
        return GetString("hub_queue_added", ("title", title));
    }
    /// <summary>
    /// What to play tonight
    /// </summary>
    public static string hub_tonight()
    {
        return GetString("hub_tonight");
    }
    /// <summary>
    /// Suggestions from your own library that fit your time and mood.
    /// </summary>
    public static string hub_tonight_hint()
    {
        return GetString("hub_tonight_hint");
    }
    /// <summary>
    /// Customize
    /// </summary>
    public static string hub_home_customize()
    {
        return GetString("hub_home_customize");
    }
    /// <summary>
    /// Choose what this page shows. This also applies to the website.
    /// </summary>
    public static string hub_home_customize_hint()
    {
        return GetString("hub_home_customize_hint");
    }
    /// <summary>
    /// Continue playing
    /// </summary>
    public static string hub_home_continue()
    {
        return GetString("hub_home_continue");
    }
    /// <summary>
    /// Your year of play
    /// </summary>
    public static string hub_home_activity()
    {
        return GetString("hub_home_activity");
    }
    /// <summary>
    /// Genres and platforms
    /// </summary>
    public static string hub_home_breakdowns()
    {
        return GetString("hub_home_breakdowns");
    }
    /// <summary>
    /// Fun facts
    /// </summary>
    public static string hub_home_facts()
    {
        return GetString("hub_home_facts");
    }
    /// <summary>
    /// Your library is empty
    /// </summary>
    public static string hub_library_none_title()
    {
        return GetString("hub_library_none_title");
    }
    /// <summary>
    /// Select Sync library above, or connect a platform under Account settings.
    /// </summary>
    public static string hub_library_none()
    {
        return GetString("hub_library_none");
    }
    /// <summary>
    /// The Completionist
    /// </summary>
    public static string hub_persona_completionist()
    {
        return GetString("hub_persona_completionist");
    }
    /// <summary>
    /// You don't just play games, you conquer them.
    /// </summary>
    public static string hub_persona_completionist_text()
    {
        return GetString("hub_persona_completionist_text");
    }
    /// <summary>
    /// The Explorer
    /// </summary>
    public static string hub_persona_explorer()
    {
        return GetString("hub_persona_explorer");
    }
    /// <summary>
    /// Every genre is an invitation. Your library knows no boundaries.
    /// </summary>
    public static string hub_persona_explorer_text()
    {
        return GetString("hub_persona_explorer_text");
    }
    /// <summary>
    /// The Specialist
    /// </summary>
    public static string hub_persona_specialist()
    {
        return GetString("hub_persona_specialist");
    }
    /// <summary>
    /// Few games, deep mastery. Quality over quantity, always.
    /// </summary>
    public static string hub_persona_specialist_text()
    {
        return GetString("hub_persona_specialist_text");
    }
    /// <summary>
    /// The Dedicated
    /// </summary>
    public static string hub_persona_dedicated()
    {
        return GetString("hub_persona_dedicated");
    }
    /// <summary>
    /// Gaming isn't a hobby, it's a lifestyle. Always online.
    /// </summary>
    public static string hub_persona_dedicated_text()
    {
        return GetString("hub_persona_dedicated_text");
    }
    /// <summary>
    /// The Collector
    /// </summary>
    public static string hub_persona_collector()
    {
        return GetString("hub_persona_collector");
    }
    /// <summary>
    /// Your backlog is legendary. So many games, so little time.
    /// </summary>
    public static string hub_persona_collector_text()
    {
        return GetString("hub_persona_collector_text");
    }
    /// <summary>
    /// The Loyalist
    /// </summary>
    public static string hub_persona_loyalist()
    {
        return GetString("hub_persona_loyalist");
    }
    /// <summary>
    /// You know what you like and you stick to it.
    /// </summary>
    public static string hub_persona_loyalist_text()
    {
        return GetString("hub_persona_loyalist_text");
    }
    /// <summary>
    /// The Gamer
    /// </summary>
    public static string hub_persona_gamer()
    {
        return GetString("hub_persona_gamer");
    }
    /// <summary>
    /// A well-rounded player with diverse tastes.
    /// </summary>
    public static string hub_persona_gamer_text()
    {
        return GetString("hub_persona_gamer_text");
    }
    /// <summary>
    /// You have spent {$time} in {$genre} games.
    /// </summary>
    public static string hub_insight_genre(object time, object genre)
    {
        return GetString("hub_insight_genre", ("time", time), ("genre", genre));
    }
    /// <summary>
    /// You have played {$time} across {$count} games.
    /// </summary>
    public static string hub_insight_total(object time, object count)
    {
        return GetString("hub_insight_total", ("time", time), ("count", count));
    }
    /// <summary>
    /// Your average session lasts {$time}.
    /// </summary>
    public static string hub_insight_session(object time)
    {
        return GetString("hub_insight_session", ("time", time));
    }
    /// <summary>
    /// You are on a {$count}-day streak. Keep it going.
    /// </summary>
    public static string hub_insight_streak(object count)
    {
        return GetString("hub_insight_streak", ("count", count));
    }
    /// <summary>
    /// {$count} played
    /// </summary>
    public static string hub_tile_played(object count)
    {
        return GetString("hub_tile_played", ("count", count));
    }
    /// <summary>
    /// Best: {$count}
    /// </summary>
    public static string hub_tile_best(object count)
    {
        return GetString("hub_tile_best", ("count", count));
    }
    /// <summary>
    /// Of {$total}
    /// </summary>
    public static string hub_tile_of(object total)
    {
        return GetString("hub_tile_of", ("total", total));
    }
    /// <summary>
    /// {$count} ultra rare
    /// </summary>
    public static string hub_tile_ultra_rare(object count)
    {
        return GetString("hub_tile_ultra_rare", ("count", count));
    }
    /// <summary>
    /// Backlog
    /// </summary>
    public static string hub_tile_backlog()
    {
        return GetString("hub_tile_backlog");
    }
    /// <summary>
    /// To finish the main stories
    /// </summary>
    public static string hub_tile_backlog_note()
    {
        return GetString("hub_tile_backlog_note");
    }
    /// <summary>
    /// Top genre
    /// </summary>
    public static string hub_tile_genre()
    {
        return GetString("hub_tile_genre");
    }
    /// <summary>
    /// Top franchise
    /// </summary>
    public static string hub_tile_franchise()
    {
        return GetString("hub_tile_franchise");
    }
    /// <summary>
    /// {$percent} of your playtime
    /// </summary>
    public static string hub_share_of_playtime(object percent)
    {
        return GetString("hub_share_of_playtime", ("percent", percent));
    }
    /// <summary>
    /// Library explored
    /// </summary>
    public static string hub_fact_depth()
    {
        return GetString("hub_fact_depth");
    }
    /// <summary>
    /// You have played {$played} of {$total} games
    /// </summary>
    public static string hub_fact_depth_text(object played, object total)
    {
        return GetString("hub_fact_depth_text", ("played", played), ("total", total));
    }
    /// <summary>
    /// What {$time} could have been
    /// </summary>
    public static string hub_convert_title(object time)
    {
        return GetString("hub_convert_title", ("time", time));
    }
    /// <summary>
    /// Soccer matches
    /// </summary>
    public static string hub_convert_matches()
    {
        return GetString("hub_convert_matches");
    }
    /// <summary>
    /// Feature films
    /// </summary>
    public static string hub_convert_films()
    {
        return GetString("hub_convert_films");
    }
    /// <summary>
    /// Marathons
    /// </summary>
    public static string hub_convert_marathons()
    {
        return GetString("hub_convert_marathons");
    }
    /// <summary>
    /// Long-haul flights
    /// </summary>
    public static string hub_convert_flights()
    {
        return GetString("hub_convert_flights");
    }
    /// <summary>
    /// Trips to the Moon
    /// </summary>
    public static string hub_convert_moon()
    {
        return GetString("hub_convert_moon");
    }
    /// <summary>
    /// Non-stop years
    /// </summary>
    public static string hub_convert_years()
    {
        return GetString("hub_convert_years");
    }
    /// <summary>
    /// Playtime by day
    /// </summary>
    public static string hub_stats_by_day()
    {
        return GetString("hub_stats_by_day");
    }
    /// <summary>
    /// Overview
    /// </summary>
    public static string hub_stats_overview()
    {
        return GetString("hub_stats_overview");
    }
    /// <summary>
    /// Charts
    /// </summary>
    public static string hub_stats_charts()
    {
        return GetString("hub_stats_charts");
    }
    /// <summary>
    /// Tables
    /// </summary>
    public static string hub_stats_tables()
    {
        return GetString("hub_stats_tables");
    }
    /// <summary>
    /// This period
    /// </summary>
    public static string hub_stats_this_year()
    {
        return GetString("hub_stats_this_year");
    }
    /// <summary>
    /// A year earlier
    /// </summary>
    public static string hub_stats_year_before()
    {
        return GetString("hub_stats_year_before");
    }
    /// <summary>
    /// Playtime by genre
    /// </summary>
    public static string hub_stats_genre_share()
    {
        return GetString("hub_stats_genre_share");
    }
    /// <summary>
    /// Sessions by length
    /// </summary>
    public static string hub_stats_session_lengths()
    {
        return GetString("hub_stats_session_lengths");
    }
    /// <summary>
    /// Achievement completion by game
    /// </summary>
    public static string hub_stats_completion_rates()
    {
        return GetString("hub_stats_completion_rates");
    }
    /// <summary>
    /// Achievements over time
    /// </summary>
    public static string hub_stats_achievement_progress()
    {
        return GetString("hub_stats_achievement_progress");
    }
    /// <summary>
    /// Achievements by rarity and age
    /// </summary>
    public static string hub_stats_achievement_rarity()
    {
        return GetString("hub_stats_achievement_rarity");
    }
    /// <summary>
    /// {$count} achievements that about {$percent} of players have
    /// </summary>
    public static string hub_stats_rarity_point(object count, object percent)
    {
        return GetString("hub_stats_rarity_point", ("count", count), ("percent", percent));
    }
    /// <summary>
    /// Players who have it
    /// </summary>
    public static string hub_stats_rarity_axis()
    {
        return GetString("hub_stats_rarity_axis");
    }
    /// <summary>
    /// More recent
    /// </summary>
    public static string hub_stats_recency_axis()
    {
        return GetString("hub_stats_recency_axis");
    }
    /// <summary>
    /// Charts appear once there are play sessions in this period.
    /// </summary>
    public static string hub_stats_charts_hint()
    {
        return GetString("hub_stats_charts_hint");
    }
    /// <summary>
    /// No play sessions in this period.
    /// </summary>
    public static string hub_stats_no_sessions()
    {
        return GetString("hub_stats_no_sessions");
    }
    /// <summary>
    /// Game
    /// </summary>
    public static string hub_column_game()
    {
        return GetString("hub_column_game");
    }
    /// <summary>
    /// Share
    /// </summary>
    public static string hub_column_share()
    {
        return GetString("hub_column_share");
    }
    /// <summary>
    /// Of library
    /// </summary>
    public static string hub_column_of_games()
    {
        return GetString("hub_column_of_games");
    }
    /// <summary>
    /// {$count} games added
    /// </summary>
    public static string hub_event_games_added(object count)
    {
        return GetString("hub_event_games_added", ("count", count));
    }
    /// <summary>
    /// {$count} sessions
    /// </summary>
    public static string hub_event_sessions(object count)
    {
        return GetString("hub_event_sessions", ("count", count));
    }
    /// <summary>
    /// Between {$from} and {$to}
    /// </summary>
    public static string hub_event_between(object from, object to)
    {
        return GetString("hub_event_between", ("from", from), ("to", to));
    }
    /// <summary>
    /// You
    /// </summary>
    public static string hub_universe_you()
    {
        return GetString("hub_universe_you");
    }
    /// <summary>
    /// Not played yet
    /// </summary>
    public static string hub_universe_not_played()
    {
        return GetString("hub_universe_not_played");
    }
    /// <summary>
    /// Drag to turn or move. Use the wheel to zoom. Select a circle for more.
    /// </summary>
    public static string hub_universe_help()
    {
        return GetString("hub_universe_help");
    }
    /// <summary>
    /// Find a group or game
    /// </summary>
    public static string hub_universe_search()
    {
        return GetString("hub_universe_search");
    }
    /// <summary>
    /// Nothing in the map matches. Show more games to find others.
    /// </summary>
    public static string hub_universe_not_found()
    {
        return GetString("hub_universe_not_found");
    }
    /// <summary>
    /// Zoom in
    /// </summary>
    public static string hub_universe_zoom_in()
    {
        return GetString("hub_universe_zoom_in");
    }
    /// <summary>
    /// Zoom out
    /// </summary>
    public static string hub_universe_zoom_out()
    {
        return GetString("hub_universe_zoom_out");
    }
    /// <summary>
    /// Reset the view
    /// </summary>
    public static string hub_universe_reset()
    {
        return GetString("hub_universe_reset");
    }
    /// <summary>
    /// 3D
    /// </summary>
    public static string hub_universe_space()
    {
        return GetString("hub_universe_space");
    }
    /// <summary>
    /// Flat
    /// </summary>
    public static string hub_universe_flat()
    {
        return GetString("hub_universe_flat");
    }
    /// <summary>
    /// Mind map
    /// </summary>
    public static string hub_universe_mind_map()
    {
        return GetString("hub_universe_mind_map");
    }
    /// <summary>
    /// Display
    /// </summary>
    public static string hub_universe_display()
    {
        return GetString("hub_universe_display");
    }
    /// <summary>
    /// Most played games
    /// </summary>
    public static string hub_universe_game_count()
    {
        return GetString("hub_universe_game_count");
    }
    /// <summary>
    /// Games per group, at least
    /// </summary>
    public static string hub_universe_min_group()
    {
        return GetString("hub_universe_min_group");
    }
    /// <summary>
    /// Size of games
    /// </summary>
    public static string hub_universe_game_size()
    {
        return GetString("hub_universe_game_size");
    }
    /// <summary>
    /// Game covers
    /// </summary>
    public static string hub_universe_covers()
    {
        return GetString("hub_universe_covers");
    }
    /// <summary>
    /// Names
    /// </summary>
    public static string hub_universe_names()
    {
        return GetString("hub_universe_names");
    }
    /// <summary>
    /// Groups
    /// </summary>
    public static string hub_universe_show_groups()
    {
        return GetString("hub_universe_show_groups");
    }
    /// <summary>
    /// Size by playtime
    /// </summary>
    public static string hub_universe_by_playtime()
    {
        return GetString("hub_universe_by_playtime");
    }
    /// <summary>
    /// Turn slowly
    /// </summary>
    public static string hub_universe_rotate()
    {
        return GetString("hub_universe_rotate");
    }
    /// <summary>
    /// {$shown} of {$total} games
    /// </summary>
    public static string hub_universe_shown(object shown, object total)
    {
        return GetString("hub_universe_shown", ("shown", shown), ("total", total));
    }
    /// <summary>
    /// Less: {$name}
    /// </summary>
    public static string hub_universe_less(object name)
    {
        return GetString("hub_universe_less", ("name", name));
    }
    /// <summary>
    /// More: {$name}
    /// </summary>
    public static string hub_universe_more(object name)
    {
        return GetString("hub_universe_more", ("name", name));
    }
    /// <summary>
    /// View games
    /// </summary>
    public static string hub_universe_view_games()
    {
        return GetString("hub_universe_view_games");
    }
    /// <summary>
    /// Close
    /// </summary>
    public static string hub_universe_clear()
    {
        return GetString("hub_universe_clear");
    }
    /// <summary>
    /// All groups
    /// </summary>
    public static string hub_universe_all_groups()
    {
        return GetString("hub_universe_all_groups");
    }
    /// <summary>
    /// Fresh out of the box: you play what just came out.
    /// </summary>
    public static string hub_age_fresh()
    {
        return GetString("hub_age_fresh");
    }
    /// <summary>
    /// Guess your Game Age
    /// </summary>
    public static string hub_age_guess()
    {
        return GetString("hub_age_guess");
    }
    /// <summary>
    /// Old soul: you keep the classics running.
    /// </summary>
    public static string hub_age_old()
    {
        return GetString("hub_age_old");
    }
    /// <summary>
    /// Oldest: {$game} ({$year})
    /// </summary>
    public static string hub_age_oldest(object game, object year)
    {
        return GetString("hub_age_oldest", ("game", game), ("year", year));
    }
    /// <summary>
    /// Retro legend: your library belongs in a museum.
    /// </summary>
    public static string hub_age_retro()
    {
        return GetString("hub_age_retro");
    }
    /// <summary>
    /// Seasoned: your favorites have a few birthdays behind them.
    /// </summary>
    public static string hub_age_seasoned()
    {
        return GetString("hub_age_seasoned");
    }
    /// <summary>
    /// Your Game Age
    /// </summary>
    public static string hub_age_title()
    {
        return GetString("hub_age_title");
    }
    /// <summary>
    /// Young at heart: you live in the last few years of releases.
    /// </summary>
    public static string hub_age_young()
    {
        return GetString("hub_age_young");
    }
    /// <summary>
    /// The Brawler
    /// </summary>
    public static string hub_archetype_brawler()
    {
        return GetString("hub_archetype_brawler");
    }
    /// <summary>
    /// Fast hands, no pause button.
    /// </summary>
    public static string hub_archetype_brawler_text()
    {
        return GetString("hub_archetype_brawler_text");
    }
    /// <summary>
    /// The Devotee
    /// </summary>
    public static string hub_archetype_devotee()
    {
        return GetString("hub_archetype_devotee");
    }
    /// <summary>
    /// One world carried my {$year}.
    /// </summary>
    public static string hub_archetype_devotee_none(object year)
    {
        return GetString("hub_archetype_devotee_none", ("year", year));
    }
    /// <summary>
    /// My {$year} was all about {$game}.
    /// </summary>
    public static string hub_archetype_devotee_one(object year, object game)
    {
        return GetString("hub_archetype_devotee_one", ("year", year), ("game", game));
    }
    /// <summary>
    /// {$game} and I had a {$percent} kind of year.
    /// </summary>
    public static string hub_archetype_devotee_text(object game, object percent)
    {
        return GetString("hub_archetype_devotee_text", ("game", game), ("percent", percent));
    }
    /// <summary>
    /// The Explorer
    /// </summary>
    public static string hub_archetype_explorer()
    {
        return GetString("hub_archetype_explorer");
    }
    /// <summary>
    /// {$count} worlds this year. Why settle for one?
    /// </summary>
    public static string hub_archetype_explorer_text(object count)
    {
        return GetString("hub_archetype_explorer_text", ("count", count));
    }
    /// <summary>
    /// The Lore Seeker
    /// </summary>
    public static string hub_archetype_lore()
    {
        return GetString("hub_archetype_lore");
    }
    /// <summary>
    /// Give me a long story and a big map.
    /// </summary>
    public static string hub_archetype_lore_text()
    {
        return GetString("hub_archetype_lore_text");
    }
    /// <summary>
    /// The Marathoner
    /// </summary>
    public static string hub_archetype_marathon()
    {
        return GetString("hub_archetype_marathon");
    }
    /// <summary>
    /// Long sessions, deep runs.
    /// </summary>
    public static string hub_archetype_marathon_text()
    {
        return GetString("hub_archetype_marathon_text");
    }
    /// <summary>
    /// Night Owl
    /// </summary>
    public static string hub_archetype_night()
    {
        return GetString("hub_archetype_night");
    }
    /// <summary>
    /// My best saves happen after midnight.
    /// </summary>
    public static string hub_archetype_night_text()
    {
        return GetString("hub_archetype_night_text");
    }
    /// <summary>
    /// The Launcher Nomad
    /// </summary>
    public static string hub_archetype_nomad()
    {
        return GetString("hub_archetype_nomad");
    }
    /// <summary>
    /// My library has no borders.
    /// </summary>
    public static string hub_archetype_nomad_none()
    {
        return GetString("hub_archetype_nomad_none");
    }
    /// <summary>
    /// {$stores}: my library has no borders.
    /// </summary>
    public static string hub_archetype_nomad_text(object stores)
    {
        return GetString("hub_archetype_nomad_text", ("stores", stores));
    }
    /// <summary>
    /// The Spark
    /// </summary>
    public static string hub_archetype_spark()
    {
        return GetString("hub_archetype_spark");
    }
    /// <summary>
    /// My {$year} was the tutorial. {$next} is the main quest.
    /// </summary>
    public static string hub_archetype_spark_text(object year, object next)
    {
        return GetString("hub_archetype_spark_text", ("year", year), ("next", next));
    }
    /// <summary>
    /// The Tactician
    /// </summary>
    public static string hub_archetype_tactician()
    {
        return GetString("hub_archetype_tactician");
    }
    /// <summary>
    /// I'd rather out-think than out-shoot.
    /// </summary>
    public static string hub_archetype_tactician_text()
    {
        return GetString("hub_archetype_tactician_text");
    }
    /// <summary>
    /// The Time Traveler
    /// </summary>
    public static string hub_archetype_time()
    {
        return GetString("hub_archetype_time");
    }
    /// <summary>
    /// New releases can wait. The classics can't.
    /// </summary>
    public static string hub_archetype_time_text()
    {
        return GetString("hub_archetype_time_text");
    }
    /// <summary>
    /// The Trailblazer
    /// </summary>
    public static string hub_archetype_trail()
    {
        return GetString("hub_archetype_trail");
    }
    /// <summary>
    /// I play it while it's still new.
    /// </summary>
    public static string hub_archetype_trail_text()
    {
        return GetString("hub_archetype_trail_text");
    }
    /// <summary>
    /// Weekend Warrior
    /// </summary>
    public static string hub_archetype_weekend()
    {
        return GetString("hub_archetype_weekend");
    }
    /// <summary>
    /// Monday to Friday is just the loading screen.
    /// </summary>
    public static string hub_archetype_weekend_text()
    {
        return GetString("hub_archetype_weekend_text");
    }
    /// <summary>
    /// The Wildcard
    /// </summary>
    public static string hub_archetype_wildcard()
    {
        return GetString("hub_archetype_wildcard");
    }
    /// <summary>
    /// Every session took a different turn.
    /// </summary>
    public static string hub_archetype_wildcard_none()
    {
        return GetString("hub_archetype_wildcard_none");
    }
    /// <summary>
    /// {$game} was my main quest this year.
    /// </summary>
    public static string hub_archetype_wildcard_text(object game)
    {
        return GetString("hub_archetype_wildcard_text", ("game", game));
    }
    /// <summary>
    /// Case file
    /// </summary>
    public static string hub_board_case()
    {
        return GetString("hub_board_case");
    }
    /// <summary>
    /// Classified
    /// </summary>
    public static string hub_board_classified()
    {
        return GetString("hub_board_classified");
    }
    /// <summary>
    /// Drag notes to move them. Double-click a note to read it.
    /// </summary>
    public static string hub_board_help()
    {
        return GetString("hub_board_help");
    }
    /// <summary>
    /// Magnifier
    /// </summary>
    public static string hub_board_magnifier()
    {
        return GetString("hub_board_magnifier");
    }
    /// <summary>
    /// Missing
    /// </summary>
    public static string hub_board_missing()
    {
        return GetString("hub_board_missing");
    }
    /// <summary>
    /// Save as image
    /// </summary>
    public static string hub_board_save()
    {
        return GetString("hub_board_save");
    }
    /// <summary>
    /// Tidy up
    /// </summary>
    public static string hub_board_tidy()
    {
        return GetString("hub_board_tidy");
    }
    /// <summary>
    /// Format
    /// </summary>
    public static string hub_card_format()
    {
        return GetString("hub_card_format");
    }
    /// <summary>
    /// Choose what the image shows, then save it to share it anywhere.
    /// </summary>
    public static string hub_card_hint()
    {
        return GetString("hub_card_hint");
    }
    /// <summary>
    /// Shows
    /// </summary>
    public static string hub_card_kind()
    {
        return GetString("hub_card_kind");
    }
    /// <summary>
    /// Landscape
    /// </summary>
    public static string hub_card_landscape()
    {
        return GetString("hub_card_landscape");
    }
    /// <summary>
    /// Save
    /// </summary>
    public static string hub_card_save()
    {
        return GetString("hub_card_save");
    }
    /// <summary>
    /// Square
    /// </summary>
    public static string hub_card_square()
    {
        return GetString("hub_card_square");
    }
    /// <summary>
    /// {$count} days
    /// </summary>
    public static string hub_days_count(object count)
    {
        return GetString("hub_days_count", ("count", count));
    }
    /// <summary>
    /// Get a detective's report on your gaming habits, pinned to an evidence board.
    /// </summary>
    public static string hub_dossier_about()
    {
        return GetString("hub_dossier_about");
    }
    /// <summary>
    /// Board
    /// </summary>
    public static string hub_dossier_board()
    {
        return GetString("hub_dossier_board");
    }
    /// <summary>
    /// Copy report
    /// </summary>
    public static string hub_dossier_copy()
    {
        return GetString("hub_dossier_copy");
    }
    /// <summary>
    /// Note {$number}
    /// </summary>
    public static string hub_dossier_note(object number)
    {
        return GetString("hub_dossier_note", ("number", number));
    }
    /// <summary>
    /// Report
    /// </summary>
    public static string hub_dossier_report()
    {
        return GetString("hub_dossier_report");
    }
    /// <summary>
    /// Written by AI from your playtime, achievements and library.
    /// </summary>
    public static string hub_dossier_scope()
    {
        return GetString("hub_dossier_scope");
    }
    /// <summary>
    /// No dossier yet
    /// </summary>
    public static string hub_dossier_start()
    {
        return GetString("hub_dossier_start");
    }
    /// <summary>
    /// {$percent} new releases
    /// </summary>
    public static string hub_evidence_new(object percent)
    {
        return GetString("hub_evidence_new", ("percent", percent));
    }
    /// <summary>
    /// {$percent} after midnight
    /// </summary>
    public static string hub_evidence_night(object percent)
    {
        return GetString("hub_evidence_night", ("percent", percent));
    }
    /// <summary>
    /// {$percent} older games
    /// </summary>
    public static string hub_evidence_old(object percent)
    {
        return GetString("hub_evidence_old", ("percent", percent));
    }
    /// <summary>
    /// {$time} per session
    /// </summary>
    public static string hub_evidence_session(object time)
    {
        return GetString("hub_evidence_session", ("time", time));
    }
    /// <summary>
    /// {$percent} in this style
    /// </summary>
    public static string hub_evidence_style(object percent)
    {
        return GetString("hub_evidence_style", ("percent", percent));
    }
    /// <summary>
    /// {$percent} in {$game}
    /// </summary>
    public static string hub_evidence_top(object percent, object game)
    {
        return GetString("hub_evidence_top", ("percent", percent), ("game", game));
    }
    /// <summary>
    /// {$percent} on weekends
    /// </summary>
    public static string hub_evidence_weekend(object percent)
    {
        return GetString("hub_evidence_weekend", ("percent", percent));
    }
    /// <summary>
    /// Acclaimed
    /// </summary>
    public static string hub_factor_acclaimed()
    {
        return GetString("hub_factor_acclaimed");
    }
    /// <summary>
    /// Art style
    /// </summary>
    public static string hub_factor_art()
    {
        return GetString("hub_factor_art");
    }
    /// <summary>
    /// Award winner
    /// </summary>
    public static string hub_factor_award()
    {
        return GetString("hub_factor_award");
    }
    /// <summary>
    /// Good to complete
    /// </summary>
    public static string hub_factor_completion()
    {
        return GetString("hub_factor_completion");
    }
    /// <summary>
    /// Same creator
    /// </summary>
    public static string hub_factor_creator()
    {
        return GetString("hub_factor_creator");
    }
    /// <summary>
    /// Same developer
    /// </summary>
    public static string hub_factor_developer()
    {
        return GetString("hub_factor_developer");
    }
    /// <summary>
    /// Your difficulty
    /// </summary>
    public static string hub_factor_difficulty()
    {
        return GetString("hub_factor_difficulty");
    }
    /// <summary>
    /// Same franchise
    /// </summary>
    public static string hub_factor_franchise()
    {
        return GetString("hub_factor_franchise");
    }
    /// <summary>
    /// Similar gameplay
    /// </summary>
    public static string hub_factor_gameplay()
    {
        return GetString("hub_factor_gameplay");
    }
    /// <summary>
    /// Hidden gem
    /// </summary>
    public static string hub_factor_gem()
    {
        return GetString("hub_factor_gem");
    }
    /// <summary>
    /// Your genre
    /// </summary>
    public static string hub_factor_genre()
    {
        return GetString("hub_factor_genre");
    }
    /// <summary>
    /// Multiplayer
    /// </summary>
    public static string hub_factor_multiplayer()
    {
        return GetString("hub_factor_multiplayer");
    }
    /// <summary>
    /// Something different
    /// </summary>
    public static string hub_factor_new_experience()
    {
        return GetString("hub_factor_new_experience");
    }
    /// <summary>
    /// New genre
    /// </summary>
    public static string hub_factor_new_genre()
    {
        return GetString("hub_factor_new_genre");
    }
    /// <summary>
    /// Your pace
    /// </summary>
    public static string hub_factor_pace()
    {
        return GetString("hub_factor_pace");
    }
    /// <summary>
    /// Same publisher
    /// </summary>
    public static string hub_factor_publisher()
    {
        return GetString("hub_factor_publisher");
    }
    /// <summary>
    /// Replay value
    /// </summary>
    public static string hub_factor_replay()
    {
        return GetString("hub_factor_replay");
    }
    /// <summary>
    /// Fits your sessions
    /// </summary>
    public static string hub_factor_session()
    {
        return GetString("hub_factor_session");
    }
    /// <summary>
    /// Rich story
    /// </summary>
    public static string hub_factor_story()
    {
        return GetString("hub_factor_story");
    }
    /// <summary>
    /// Spiritual successor
    /// </summary>
    public static string hub_factor_successor()
    {
        return GetString("hub_factor_successor");
    }
    /// <summary>
    /// Your themes
    /// </summary>
    public static string hub_factor_theme()
    {
        return GetString("hub_factor_theme");
    }
    /// <summary>
    /// One of only {$players} players of {$game} in {$year}
    /// </summary>
    public static string hub_gem_few(object players, object game, object year)
    {
        return GetString("hub_gem_few", ("players", players), ("game", game), ("year", year));
    }
    /// <summary>
    /// The only one playing {$game}
    /// </summary>
    public static string hub_gem_only(object game)
    {
        return GetString("hub_gem_only", ("game", game));
    }
    /// <summary>
    /// Almost nobody else played {$game} in {$year}
    /// </summary>
    public static string hub_gem_rare(object game, object year)
    {
        return GetString("hub_gem_rare", ("game", game), ("year", year));
    }
    /// <summary>
    /// Hidden gem
    /// </summary>
    public static string hub_gem_title()
    {
        return GetString("hub_gem_title");
    }
    /// <summary>
    /// Generate again
    /// </summary>
    public static string hub_generate_again()
    {
        return GetString("hub_generate_again");
    }
    /// <summary>
    /// You can generate a new one from {$time}.
    /// </summary>
    public static string hub_generate_next(object time)
    {
        return GetString("hub_generate_next", ("time", time));
    }
    /// <summary>
    /// Generated {$time}
    /// </summary>
    public static string hub_generated(object time)
    {
        return GetString("hub_generated", ("time", time));
    }
    /// <summary>
    /// Goals
    /// </summary>
    public static string hub_goals()
    {
        return GetString("hub_goals");
    }
    /// <summary>
    /// Add goal
    /// </summary>
    public static string hub_goals_add()
    {
        return GetString("hub_goals_add");
    }
    /// <summary>
    /// Active days
    /// </summary>
    public static string hub_goals_days()
    {
        return GetString("hub_goals_days");
    }
    /// <summary>
    /// You can have up to {$count} goals.
    /// </summary>
    public static string hub_goals_full(object count)
    {
        return GetString("hub_goals_full", ("count", count));
    }
    /// <summary>
    /// Enter a name, and a target from 1 to 10,000. Only hours can have decimals.
    /// </summary>
    public static string hub_goals_invalid()
    {
        return GetString("hub_goals_invalid");
    }
    /// <summary>
    /// Measure
    /// </summary>
    public static string hub_goals_metric()
    {
        return GetString("hub_goals_metric");
    }
    /// <summary>
    /// New goal for this month
    /// </summary>
    public static string hub_goals_new()
    {
        return GetString("hub_goals_new");
    }
    /// <summary>
    /// No goals for this month yet.
    /// </summary>
    public static string hub_goals_none()
    {
        return GetString("hub_goals_none");
    }
    /// <summary>
    /// Reached
    /// </summary>
    public static string hub_goals_reached()
    {
        return GetString("hub_goals_reached");
    }
    /// <summary>
    /// Remove
    /// </summary>
    public static string hub_goals_remove()
    {
        return GetString("hub_goals_remove");
    }
    /// <summary>
    /// Target
    /// </summary>
    public static string hub_goals_target()
    {
        return GetString("hub_goals_target");
    }
    /// <summary>
    /// {$change}, was {$before}
    /// </summary>
    public static string hub_month_change(object change, object before)
    {
        return GetString("hub_month_change", ("change", change), ("before", before));
    }
    /// <summary>
    /// Nothing played this month yet.
    /// </summary>
    public static string hub_month_none()
    {
        return GetString("hub_month_none");
    }
    /// <summary>
    /// Open website
    /// </summary>
    public static string hub_open_website()
    {
        return GetString("hub_open_website");
    }
    /// <summary>
    /// Get suggestions based on what you play and how you play it.
    /// </summary>
    public static string hub_picks_about()
    {
        return GetString("hub_picks_about");
    }
    /// <summary>
    /// How well it matches you
    /// </summary>
    public static string hub_picks_match()
    {
        return GetString("hub_picks_match");
    }
    /// <summary>
    /// Because you play {$games}
    /// </summary>
    public static string hub_picks_related(object games)
    {
        return GetString("hub_picks_related", ("games", games));
    }
    /// <summary>
    /// Achievements this year
    /// </summary>
    public static string hub_quick_achievements()
    {
        return GetString("hub_quick_achievements");
    }
    /// <summary>
    /// Your all-time favorites
    /// </summary>
    public static string hub_quick_games()
    {
        return GetString("hub_quick_games");
    }
    /// <summary>
    /// Your year at a glance
    /// </summary>
    public static string hub_quick_intro()
    {
        return GetString("hub_quick_intro");
    }
    /// <summary>
    /// Not enough play sessions were recorded this year for the full story, so this one looks at your whole library.
    /// </summary>
    public static string hub_quick_intro_text()
    {
        return GetString("hub_quick_intro_text");
    }
    /// <summary>
    /// Your profile on this platform is private, so some playtime may be missing.
    /// </summary>
    public static string hub_quick_private()
    {
        return GetString("hub_quick_private");
    }
    /// <summary>
    /// Games this year
    /// </summary>
    public static string hub_quick_this_year()
    {
        return GetString("hub_quick_this_year");
    }
    /// <summary>
    /// Your all-time favorite
    /// </summary>
    public static string hub_quick_top()
    {
        return GetString("hub_quick_top");
    }
    /// <summary>
    /// Last two weeks
    /// </summary>
    public static string hub_quick_two_weeks()
    {
        return GetString("hub_quick_two_weeks");
    }
    /// <summary>
    /// What you have been up to lately.
    /// </summary>
    public static string hub_quick_two_weeks_text()
    {
        return GetString("hub_quick_two_weeks_text");
    }
    /// <summary>
    /// Choose
    /// </summary>
    public static string hub_rate_choose()
    {
        return GetString("hub_rate_choose");
    }
    /// <summary>
    /// Not for me
    /// </summary>
    public static string hub_rate_down()
    {
        return GetString("hub_rate_down");
    }
    /// <summary>
    /// Why not this one?
    /// </summary>
    public static string hub_rate_down_title()
    {
        return GetString("hub_rate_down_title");
    }
    /// <summary>
    /// Interested
    /// </summary>
    public static string hub_rate_interested()
    {
        return GetString("hub_rate_interested");
    }
    /// <summary>
    /// It is too long
    /// </summary>
    public static string hub_rate_long()
    {
        return GetString("hub_rate_long");
    }
    /// <summary>
    /// Another reason
    /// </summary>
    public static string hub_rate_other()
    {
        return GetString("hub_rate_other");
    }
    /// <summary>
    /// I already played it
    /// </summary>
    public static string hub_rate_played()
    {
        return GetString("hub_rate_played");
    }
    /// <summary>
    /// Hide it until tomorrow
    /// </summary>
    public static string hub_rate_skip()
    {
        return GetString("hub_rate_skip");
    }
    /// <summary>
    /// Not now, ask again in 30 days
    /// </summary>
    public static string hub_rate_snooze()
    {
        return GetString("hub_rate_snooze");
    }
    /// <summary>
    /// Not my style
    /// </summary>
    public static string hub_rate_style()
    {
        return GetString("hub_rate_style");
    }
    /// <summary>
    /// Undo
    /// </summary>
    public static string hub_rate_undo()
    {
        return GetString("hub_rate_undo");
    }
    /// <summary>
    /// Hidden until {$date}
    /// </summary>
    public static string hub_rate_until(object date)
    {
        return GetString("hub_rate_until", ("date", date));
    }
    /// <summary>
    /// Your ratings
    /// </summary>
    public static string hub_ratings()
    {
        return GetString("hub_ratings");
    }
    /// <summary>
    /// You have rated or hidden all of these. Undo that under "Your ratings", or generate new ones.
    /// </summary>
    public static string hub_ratings_hide_all()
    {
        return GetString("hub_ratings_hide_all");
    }
    /// <summary>
    /// Let AI make fun of your gaming habits.
    /// </summary>
    public static string hub_roast_about()
    {
        return GetString("hub_roast_about");
    }
    /// <summary>
    /// Copy all
    /// </summary>
    public static string hub_roast_copy_all()
    {
        return GetString("hub_roast_copy_all");
    }
    /// <summary>
    /// Roast #{$number}
    /// </summary>
    public static string hub_roast_number(object number)
    {
        return GetString("hub_roast_number", ("number", number));
    }
    /// <summary>
    /// Slideshow
    /// </summary>
    public static string hub_roast_slides()
    {
        return GetString("hub_roast_slides");
    }
    /// <summary>
    /// Ready to be roasted?
    /// </summary>
    public static string hub_roast_start()
    {
        return GetString("hub_roast_start");
    }
    /// <summary>
    /// More than {$percent} of players
    /// </summary>
    public static string hub_standing_beat(object percent)
    {
        return GetString("hub_standing_beat", ("percent", percent));
    }
    /// <summary>
    /// Days played in {$year}
    /// </summary>
    public static string hub_standing_days(object year)
    {
        return GetString("hub_standing_days", ("year", year));
    }
    /// <summary>
    /// Hours played in {$year}
    /// </summary>
    public static string hub_standing_hours(object year)
    {
        return GetString("hub_standing_hours", ("year", year));
    }
    /// <summary>
    /// Your time in {$game}
    /// </summary>
    public static string hub_standing_peer(object game)
    {
        return GetString("hub_standing_peer", ("game", game));
    }
    /// <summary>
    /// Compared with {$count} players
    /// </summary>
    public static string hub_standing_players(object count)
    {
        return GetString("hub_standing_players", ("count", count));
    }
    /// <summary>
    /// Longest session, in {$game}
    /// </summary>
    public static string hub_standing_session_game(object game)
    {
        return GetString("hub_standing_session_game", ("game", game));
    }
    /// <summary>
    /// How you compare
    /// </summary>
    public static string hub_standing_title()
    {
        return GetString("hub_standing_title");
    }
    /// <summary>
    /// Top {$percent}
    /// </summary>
    public static string hub_standing_top(object percent)
    {
        return GetString("hub_standing_top", ("percent", percent));
    }
    /// <summary>
    /// Across {$games} games and {$sessions} sessions
    /// </summary>
    public static string hub_story_across(object games, object sessions)
    {
        return GetString("hub_story_across", ("games", games), ("sessions", sessions));
    }
    /// <summary>
    /// Back
    /// </summary>
    public static string hub_story_back()
    {
        return GetString("hub_story_back");
    }
    /// <summary>
    /// That was {$year}
    /// </summary>
    public static string hub_story_end(object year)
    {
        return GetString("hub_story_end", ("year", year));
    }
    /// <summary>
    /// Thanks for playing. Share your report, or see the whole year in figures.
    /// </summary>
    public static string hub_story_end_text()
    {
        return GetString("hub_story_end_text");
    }
    /// <summary>
    /// That is {$count} full days.
    /// </summary>
    public static string hub_story_full_days(object count)
    {
        return GetString("hub_story_full_days", ("count", count));
    }
    /// <summary>
    /// Guess your most played game
    /// </summary>
    public static string hub_story_guess_game()
    {
        return GetString("hub_story_guess_game");
    }
    /// <summary>
    /// Guess how long you played
    /// </summary>
    public static string hub_story_guess_hours()
    {
        return GetString("hub_story_guess_hours");
    }
    /// <summary>
    /// Your Play Report
    /// </summary>
    public static string hub_story_intro()
    {
        return GetString("hub_story_intro");
    }
    /// <summary>
    /// You played on {$count} platforms
    /// </summary>
    public static string hub_story_launchers(object count)
    {
        return GetString("hub_story_launchers", ("count", count));
    }
    /// <summary>
    /// Moments
    /// </summary>
    public static string hub_story_moments()
    {
        return GetString("hub_story_moments");
    }
    /// <summary>
    /// Next
    /// </summary>
    public static string hub_story_next()
    {
        return GetString("hub_story_next");
    }
    /// <summary>
    /// {$percent} of your playtime was outside Steam
    /// </summary>
    public static string hub_story_outside_steam(object percent)
    {
        return GetString("hub_story_outside_steam", ("percent", percent));
    }
    /// <summary>
    /// Pause
    /// </summary>
    public static string hub_story_pause()
    {
        return GetString("hub_story_pause");
    }
    /// <summary>
    /// {$month} was your biggest month
    /// </summary>
    public static string hub_story_peak(object month)
    {
        return GetString("hub_story_peak", ("month", month));
    }
    /// <summary>
    /// Play
    /// </summary>
    public static string hub_story_play()
    {
        return GetString("hub_story_play");
    }
    /// <summary>
    /// You played for
    /// </summary>
    public static string hub_story_played()
    {
        return GetString("hub_story_played");
    }
    /// <summary>
    /// {$number} of {$total}
    /// </summary>
    public static string hub_story_position(object number, object total)
    {
        return GetString("hub_story_position", ("number", number), ("total", total));
    }
    /// <summary>
    /// Let's look back at your year in games.
    /// </summary>
    public static string hub_story_rewind()
    {
        return GetString("hub_story_rewind");
    }
    /// <summary>
    /// Correct!
    /// </summary>
    public static string hub_story_right()
    {
        return GetString("hub_story_right");
    }
    /// <summary>
    /// Skip
    /// </summary>
    public static string hub_story_skip()
    {
        return GetString("hub_story_skip");
    }
    /// <summary>
    /// Your game of the year
    /// </summary>
    public static string hub_story_top_game()
    {
        return GetString("hub_story_top_game");
    }
    /// <summary>
    /// Your most played games
    /// </summary>
    public static string hub_story_top_games()
    {
        return GetString("hub_story_top_games");
    }
    /// <summary>
    /// Not quite: you guessed {$guess}.
    /// </summary>
    public static string hub_story_wrong(object guess)
    {
        return GetString("hub_story_wrong", ("guess", guess));
    }
    /// <summary>
    /// Busiest month
    /// </summary>
    public static string hub_wrapped_busiest_month()
    {
        return GetString("hub_wrapped_busiest_month");
    }
    /// <summary>
    /// Play a bit more, and your story grows with every session.
    /// </summary>
    public static string hub_wrapped_grows()
    {
        return GetString("hub_wrapped_grows");
    }
    /// <summary>
    /// Month
    /// </summary>
    public static string hub_wrapped_month()
    {
        return GetString("hub_wrapped_month");
    }
    /// <summary>
    /// Month by month
    /// </summary>
    public static string hub_wrapped_months()
    {
        return GetString("hub_wrapped_months");
    }
    /// <summary>
    /// Story
    /// </summary>
    public static string hub_wrapped_play()
    {
        return GetString("hub_wrapped_play");
    }
    /// <summary>
    /// There are few recorded play sessions for this year, so this uses the all-time playtime of your platforms.
    /// </summary>
    public static string hub_wrapped_quick()
    {
        return GetString("hub_wrapped_quick");
    }
    /// <summary>
    /// Based on the play sessions recorded in this year.
    /// </summary>
    public static string hub_wrapped_scope()
    {
        return GetString("hub_wrapped_scope");
    }
    /// <summary>
    /// Your {$year} so far
    /// </summary>
    public static string hub_wrapped_so_far(object year)
    {
        return GetString("hub_wrapped_so_far", ("year", year));
    }
    /// <summary>
    /// Standouts
    /// </summary>
    public static string hub_wrapped_standouts()
    {
        return GetString("hub_wrapped_standouts");
    }
    /// <summary>
    /// Your {$year}
    /// </summary>
    public static string hub_wrapped_title(object year)
    {
        return GetString("hub_wrapped_title", ("year", year));
    }
    /// <summary>
    /// Rarest achievement
    /// </summary>
    public static string hub_wrapped_trophy()
    {
        return GetString("hub_wrapped_trophy");
    }
    /// <summary>
    /// {$percent} of players have it
    /// </summary>
    public static string hub_wrapped_unlocked_by(object percent)
    {
        return GetString("hub_wrapped_unlocked_by", ("percent", percent));
    }
    /// <summary>
    /// Updated {$time}
    /// </summary>
    public static string hub_wrapped_updated(object time)
    {
        return GetString("hub_wrapped_updated", ("time", time));
    }
    /// <summary>
    /// Year
    /// </summary>
    public static string hub_wrapped_year()
    {
        return GetString("hub_wrapped_year");
    }
    /// <summary>
    /// {$count} selected
    /// </summary>
    public static string hub_select_count(object count)
    {
        return GetString("hub_select_count", ("count", count));
    }
    /// <summary>
    /// Select games
    /// </summary>
    public static string hub_select_start()
    {
        return GetString("hub_select_start");
    }
    /// <summary>
    /// Stop selecting
    /// </summary>
    public static string hub_select_stop()
    {
        return GetString("hub_select_stop");
    }
    /// <summary>
    /// Select all on this page
    /// </summary>
    public static string hub_select_all()
    {
        return GetString("hub_select_all");
    }
    /// <summary>
    /// Clear selection
    /// </summary>
    public static string hub_select_none()
    {
        return GetString("hub_select_none");
    }
    /// <summary>
    /// Change
    /// </summary>
    public static string hub_select_action()
    {
        return GetString("hub_select_action");
    }
    /// <summary>
    /// List
    /// </summary>
    public static string hub_select_list()
    {
        return GetString("hub_select_list");
    }
    /// <summary>
    /// Apply to selected games
    /// </summary>
    public static string hub_select_apply()
    {
        return GetString("hub_select_apply");
    }
    /// <summary>
    /// Select some games first.
    /// </summary>
    public static string hub_select_missing()
    {
        return GetString("hub_select_missing");
    }
    /// <summary>
    /// {$done} changed, {$failed} failed. The ones that failed are still selected.
    /// </summary>
    public static string hub_select_failed(object done, object failed)
    {
        return GetString("hub_select_failed", ("done", done), ("failed", failed));
    }
    /// <summary>
    /// Multiple editions
    /// </summary>
    public static string hub_library_variants()
    {
        return GetString("hub_library_variants");
    }
    /// <summary>
    /// {$count} played
    /// </summary>
    public static string hub_library_played(object count)
    {
        return GetString("hub_library_played", ("count", count));
    }
    /// <summary>
    /// {$count} platforms
    /// </summary>
    public static string hub_library_platforms(object count)
    {
        return GetString("hub_library_platforms", ("count", count));
    }
    /// <summary>
    /// Your library is empty. Use the arrow button above to sync it from Playnite.
    /// </summary>
    public static string hub_library_nothing()
    {
        return GetString("hub_library_nothing");
    }
    /// <summary>
    /// Table
    /// </summary>
    public static string hub_layout_table()
    {
        return GetString("hub_layout_table");
    }
    /// <summary>
    /// Add to list
    /// </summary>
    public static string hub_action_lists()
    {
        return GetString("hub_action_lists");
    }
    /// <summary>
    /// Set status
    /// </summary>
    public static string hub_action_status()
    {
        return GetString("hub_action_status");
    }
    /// <summary>
    /// Current
    /// </summary>
    public static string hub_status_current()
    {
        return GetString("hub_status_current");
    }
    /// <summary>
    /// Use synced status
    /// </summary>
    public static string hub_status_synced()
    {
        return GetString("hub_status_synced");
    }
    /// <summary>
    /// Filters
    /// </summary>
    public static string hub_filters()
    {
        return GetString("hub_filters");
    }
    /// <summary>
    /// Filters ({$count})
    /// </summary>
    public static string hub_filters_active(object count)
    {
        return GetString("hub_filters_active", ("count", count));
    }
    /// <summary>
    /// Genre
    /// </summary>
    public static string hub_filters_genre()
    {
        return GetString("hub_filters_genre");
    }
    /// <summary>
    /// Story hours, at most
    /// </summary>
    public static string hub_filters_hours()
    {
        return GetString("hub_filters_hours");
    }
    /// <summary>
    /// Not played for at least (days)
    /// </summary>
    public static string hub_filters_idle()
    {
        return GetString("hub_filters_idle");
    }
    /// <summary>
    /// Cloud gaming
    /// </summary>
    public static string hub_filters_cloud()
    {
        return GetString("hub_filters_cloud");
    }
    /// <summary>
    /// Apply
    /// </summary>
    public static string hub_filters_apply()
    {
        return GetString("hub_filters_apply");
    }
    /// <summary>
    /// Clear all filters
    /// </summary>
    public static string hub_filters_clear()
    {
        return GetString("hub_filters_clear");
    }
    /// <summary>
    /// Enter up to 1,000 hours and 3,650 days.
    /// </summary>
    public static string hub_filters_invalid()
    {
        return GetString("hub_filters_invalid");
    }
    /// <summary>
    /// Games with an unknown length are left out when you limit the hours.
    /// </summary>
    public static string hub_filters_hint()
    {
        return GetString("hub_filters_hint");
    }
    /// <summary>
    /// Saved views
    /// </summary>
    public static string hub_views()
    {
        return GetString("hub_views");
    }
    /// <summary>
    /// Show
    /// </summary>
    public static string hub_views_apply()
    {
        return GetString("hub_views_apply");
    }
    /// <summary>
    /// No saved views yet.
    /// </summary>
    public static string hub_views_none()
    {
        return GetString("hub_views_none");
    }
    /// <summary>
    /// Save the current filters
    /// </summary>
    public static string hub_views_new()
    {
        return GetString("hub_views_new");
    }
    /// <summary>
    /// You can have up to {$count} saved views.
    /// </summary>
    public static string hub_views_full(object count)
    {
        return GetString("hub_views_full", ("count", count));
    }
    /// <summary>
    /// Delete the view "{$name}"?
    /// </summary>
    public static string hub_views_delete_confirm(object name)
    {
        return GetString("hub_views_delete_confirm", ("name", name));
    }
    /// <summary>
    /// Saved views also appear on the website.
    /// </summary>
    public static string hub_views_hint()
    {
        return GetString("hub_views_hint");
    }
    /// <summary>
    /// Not in your library
    /// </summary>
    public static string hub_game_not_owned()
    {
        return GetString("hub_game_not_owned");
    }
    /// <summary>
    /// Ratings
    /// </summary>
    public static string hub_game_ratings()
    {
        return GetString("hub_game_ratings");
    }
    /// <summary>
    /// Your copies
    /// </summary>
    public static string hub_game_platforms()
    {
        return GetString("hub_game_platforms");
    }
    /// <summary>
    /// Your editions
    /// </summary>
    public static string hub_game_editions()
    {
        return GetString("hub_game_editions");
    }
    /// <summary>
    /// About this game
    /// </summary>
    public static string hub_game_about()
    {
        return GetString("hub_game_about");
    }
    /// <summary>
    /// Add-ons
    /// </summary>
    public static string hub_game_add_ons()
    {
        return GetString("hub_game_add_ons");
    }
    /// <summary>
    /// Your journey
    /// </summary>
    public static string hub_game_journey()
    {
        return GetString("hub_game_journey");
    }
    /// <summary>
    /// Backlog priority
    /// </summary>
    public static string hub_game_priority()
    {
        return GetString("hub_game_priority");
    }
    /// <summary>
    /// Developers
    /// </summary>
    public static string hub_game_developers()
    {
        return GetString("hub_game_developers");
    }
    /// <summary>
    /// Publishers
    /// </summary>
    public static string hub_game_publishers()
    {
        return GetString("hub_game_publishers");
    }
    /// <summary>
    /// Available on
    /// </summary>
    public static string hub_game_released_on()
    {
        return GetString("hub_game_released_on");
    }
    /// <summary>
    /// Speedrun
    /// </summary>
    public static string hub_game_speedrun()
    {
        return GetString("hub_game_speedrun");
    }
    /// <summary>
    /// {$count} ratings
    /// </summary>
    public static string hub_game_votes(object count)
    {
        return GetString("hub_game_votes", ("count", count));
    }
    /// <summary>
    /// Similar games
    /// </summary>
    public static string hub_game_similar()
    {
        return GetString("hub_game_similar");
    }
    /// <summary>
    /// Same series
    /// </summary>
    public static string hub_game_series()
    {
        return GetString("hub_game_series");
    }
    /// <summary>
    /// Same developer
    /// </summary>
    public static string hub_game_same_developer()
    {
        return GetString("hub_game_same_developer");
    }
    /// <summary>
    /// Owned
    /// </summary>
    public static string hub_game_owned()
    {
        return GetString("hub_game_owned");
    }
    /// <summary>
    /// Ready to play
    /// </summary>
    public static string hub_cloud_ready()
    {
        return GetString("hub_cloud_ready");
    }
    /// <summary>
    /// Install to play
    /// </summary>
    public static string hub_cloud_install()
    {
        return GetString("hub_cloud_install");
    }
    /// <summary>
    /// Play
    /// </summary>
    public static string hub_cloud_play()
    {
        return GetString("hub_cloud_play");
    }
    /// <summary>
    /// All
    /// </summary>
    public static string hub_achievements_all()
    {
        return GetString("hub_achievements_all");
    }
    /// <summary>
    /// Unlocked
    /// </summary>
    public static string hub_achievements_unlocked()
    {
        return GetString("hub_achievements_unlocked");
    }
    /// <summary>
    /// of {$total}
    /// </summary>
    public static string hub_achievements_of(object total)
    {
        return GetString("hub_achievements_of", ("total", total));
    }
    /// <summary>
    /// Games with achievements
    /// </summary>
    public static string hub_achievements_games()
    {
        return GetString("hub_achievements_games");
    }
    /// <summary>
    /// {$percent} average completion
    /// </summary>
    public static string hub_achievements_average(object percent)
    {
        return GetString("hub_achievements_average", ("percent", percent));
    }
    /// <summary>
    /// under {$percent} of players
    /// </summary>
    public static string hub_achievements_below(object percent)
    {
        return GetString("hub_achievements_below", ("percent", percent));
    }
    /// <summary>
    /// Latest unlock
    /// </summary>
    public static string hub_achievements_last()
    {
        return GetString("hub_achievements_last");
    }
    /// <summary>
    /// Share of players who unlocked it: ultra rare is under {$ultra}, rare under {$rare}, uncommon under {$uncommon}.
    /// </summary>
    public static string hub_achievements_legend(object ultra, object rare, object uncommon)
    {
        return GetString("hub_achievements_legend", ("ultra", ultra), ("rare", rare), ("uncommon", uncommon));
    }
    /// <summary>
    /// No achievements found.
    /// </summary>
    public static string hub_achievements_none()
    {
        return GetString("hub_achievements_none");
    }
    /// <summary>
    /// {$count} unlocked
    /// </summary>
    public static string hub_achievements_count(object count)
    {
        return GetString("hub_achievements_count", ("count", count));
    }
    /// <summary>
    /// Show all
    /// </summary>
    public static string hub_achievements_show_all()
    {
        return GetString("hub_achievements_show_all");
    }
    /// <summary>
    /// {$count} more
    /// </summary>
    public static string hub_achievements_more(object count)
    {
        return GetString("hub_achievements_more", ("count", count));
    }
    /// <summary>
    /// You have not made a list yet
    /// </summary>
    public static string hub_lists_first()
    {
        return GetString("hub_lists_first");
    }
    /// <summary>
    /// Make one to sort games you want to play. Wishlist and Backlog are always there.
    /// </summary>
    public static string hub_lists_first_hint()
    {
        return GetString("hub_lists_first_hint");
    }
    /// <summary>
    /// Imported
    /// </summary>
    public static string hub_lists_imported()
    {
        return GetString("hub_lists_imported");
    }
    /// <summary>
    /// Fills itself with games you own and have not finished.
    /// </summary>
    public static string hub_lists_smart()
    {
        return GetString("hub_lists_smart");
    }
    /// <summary>
    /// This list fills itself from your library with games you have not started or are still playing. A game leaves when you mark it beaten, completed, shelved or dropped.
    /// </summary>
    public static string hub_lists_smart_hint()
    {
        return GetString("hub_lists_smart_hint");
    }
    /// <summary>
    /// Your backlog is empty.
    /// </summary>
    public static string hub_lists_finished()
    {
        return GetString("hub_lists_finished");
    }
    /// <summary>
    /// This list is empty. Add games here, from your library or from a game's page.
    /// </summary>
    public static string hub_lists_nothing()
    {
        return GetString("hub_lists_nothing");
    }
    /// <summary>
    /// View on Backloggd
    /// </summary>
    public static string hub_lists_backloggd()
    {
        return GetString("hub_lists_backloggd");
    }
    /// <summary>
    /// Import games into your lists. An import changes neither what you own nor your playtime.
    /// </summary>
    public static string hub_import_hint()
    {
        return GetString("hub_import_hint");
    }
    /// <summary>
    /// Linked list (the wishlist, if none)
    /// </summary>
    public static string hub_import_linked_list()
    {
        return GetString("hub_import_linked_list");
    }
    /// <summary>
    /// Adds missing games to your list and to your IsThereAnyDeal waitlist.
    /// </summary>
    public static string hub_import_itad()
    {
        return GetString("hub_import_itad");
    }
    /// <summary>
    /// Adds the games of your itch.io collections. Nothing is changed on itch.io.
    /// </summary>
    public static string hub_import_itchio()
    {
        return GetString("hub_import_itchio");
    }
    /// <summary>
    /// Adds games you played on RetroAchievements.
    /// </summary>
    public static string hub_import_retro()
    {
        return GetString("hub_import_retro");
    }
    /// <summary>
    /// Adds games in which you hold a personal best.
    /// </summary>
    public static string hub_import_speedrun()
    {
        return GetString("hub_import_speedrun");
    }
    /// <summary>
    /// Remove here what was removed there
    /// </summary>
    public static string hub_import_pull_removals()
    {
        return GetString("hub_import_pull_removals");
    }
    /// <summary>
    /// Remove there what was removed here
    /// </summary>
    public static string hub_import_push_removals()
    {
        return GetString("hub_import_push_removals");
    }
    /// <summary>
    /// Games to import
    /// </summary>
    public static string hub_import_games()
    {
        return GetString("hub_import_games");
    }
    /// <summary>
    /// All played
    /// </summary>
    public static string hub_import_all_played()
    {
        return GetString("hub_import_all_played");
    }
    /// <summary>
    /// Beaten or better
    /// </summary>
    public static string hub_import_beaten()
    {
        return GetString("hub_import_beaten");
    }
    /// <summary>
    /// Mastered
    /// </summary>
    public static string hub_import_mastered()
    {
        return GetString("hub_import_mastered");
    }
    /// <summary>
    /// Daily updates
    /// </summary>
    public static string hub_import_daily()
    {
        return GetString("hub_import_daily");
    }
    /// <summary>
    /// Adds missing games once a day.
    /// </summary>
    public static string hub_import_daily_hint()
    {
        return GetString("hub_import_daily_hint");
    }
    /// <summary>
    /// Missing games are added to this list once a day. Nothing is ever removed.
    /// </summary>
    public static string hub_import_daily_about()
    {
        return GetString("hub_import_daily_about");
    }
    /// <summary>
    /// The last update failed
    /// </summary>
    public static string hub_import_daily_failed()
    {
        return GetString("hub_import_daily_failed");
    }
    /// <summary>
    /// Connect one of the services above first.
    /// </summary>
    public static string hub_import_daily_none()
    {
        return GetString("hub_import_daily_none");
    }
    /// <summary>
    /// Account
    /// </summary>
    public static string hub_import_account()
    {
        return GetString("hub_import_account");
    }
    /// <summary>
    /// Add "{$name}" to
    /// </summary>
    public static string hub_import_target(object name)
    {
        return GetString("hub_import_target", ("name", name));
    }
    /// <summary>
    /// Wishlist
    /// </summary>
    public static string hub_import_default()
    {
        return GetString("hub_import_default");
    }
    /// <summary>
    /// A new list
    /// </summary>
    public static string hub_import_new_list()
    {
        return GetString("hub_import_new_list");
    }
    /// <summary>
    /// Several matches
    /// </summary>
    public static string hub_import_ambiguous()
    {
        return GetString("hub_import_ambiguous");
    }
    /// <summary>
    /// This preview is no longer valid. Go back and create a new one.
    /// </summary>
    public static string hub_import_expired()
    {
        return GetString("hub_import_expired");
    }
    /// <summary>
    /// Import finished
    /// </summary>
    public static string hub_import_done()
    {
        return GetString("hub_import_done");
    }
    /// <summary>
    /// Added
    /// </summary>
    public static string hub_import_added()
    {
        return GetString("hub_import_added");
    }
    /// <summary>
    /// Added there
    /// </summary>
    public static string hub_import_pushed()
    {
        return GetString("hub_import_pushed");
    }
    /// <summary>
    /// Removed here
    /// </summary>
    public static string hub_import_removed()
    {
        return GetString("hub_import_removed");
    }
    /// <summary>
    /// Removed there
    /// </summary>
    public static string hub_import_removed_there()
    {
        return GetString("hub_import_removed_there");
    }
    /// <summary>
    /// To add there
    /// </summary>
    public static string hub_import_to_push()
    {
        return GetString("hub_import_to_push");
    }
    /// <summary>
    /// To remove here
    /// </summary>
    public static string hub_import_to_remove()
    {
        return GetString("hub_import_to_remove");
    }
    /// <summary>
    /// To remove there
    /// </summary>
    public static string hub_import_to_remove_there()
    {
        return GetString("hub_import_to_remove_there");
    }
    /// <summary>
    /// Disconnect {$name}? Games that were already imported stay in your lists.
    /// </summary>
    public static string hub_import_disconnect(object name)
    {
        return GetString("hub_import_disconnect", ("name", name));
    }
    /// <summary>
    /// Connected
    /// </summary>
    public static string hub_connected()
    {
        return GetString("hub_connected");
    }
    /// <summary>
    /// Not connected
    /// </summary>
    public static string hub_not_connected()
    {
        return GetString("hub_not_connected");
    }
    /// <summary>
    /// Connect in the browser
    /// </summary>
    public static string hub_connect_browser()
    {
        return GetString("hub_connect_browser");
    }
    /// <summary>
    /// Longest friends
    /// </summary>
    public static string hub_social_longest()
    {
        return GetString("hub_social_longest");
    }
    /// <summary>
    /// Most in common
    /// </summary>
    public static string hub_social_closest()
    {
        return GetString("hub_social_closest");
    }
    /// <summary>
    /// Friends since {$date}
    /// </summary>
    public static string hub_social_since(object date)
    {
        return GetString("hub_social_since", ("date", date));
    }
    /// <summary>
    /// Suggest a co-op game
    /// </summary>
    public static string hub_social_suggest()
    {
        return GetString("hub_social_suggest");
    }
    /// <summary>
    /// Finds a co-op game that all of you own: you, {$names}.
    /// </summary>
    public static string hub_social_suggest_hint(object names)
    {
        return GetString("hub_social_suggest_hint", ("names", names));
    }
    /// <summary>
    /// Copy invite link
    /// </summary>
    public static string hub_social_invite()
    {
        return GetString("hub_social_invite");
    }
    /// <summary>
    /// Copy my page link
    /// </summary>
    public static string hub_social_invite_page()
    {
        return GetString("hub_social_invite_page");
    }
    /// <summary>
    /// Anyone with your page link sees only the sections you chose to make public.
    /// </summary>
    public static string hub_social_invite_hint()
    {
        return GetString("hub_social_invite_hint");
    }
    /// <summary>
    /// Your Steam friends list is private. Set it to public in Steam's privacy settings to see your friends here.
    /// </summary>
    public static string hub_social_private()
    {
        return GetString("hub_social_private");
    }
    /// <summary>
    /// Your Steam friends have not been synced yet. Select Refresh friends to fetch them.
    /// </summary>
    public static string hub_social_not_synced()
    {
        return GetString("hub_social_not_synced");
    }
    /// <summary>
    /// Your Steam friends could not be loaded.
    /// </summary>
    public static string hub_social_failed()
    {
        return GetString("hub_social_failed");
    }
    /// <summary>
    /// The library of {$name} is private or has not been synced yet.
    /// </summary>
    public static string hub_social_library_private(object name)
    {
        return GetString("hub_social_library_private", ("name", name));
    }
    /// <summary>
    /// Their playtime
    /// </summary>
    public static string hub_social_their_playtime()
    {
        return GetString("hub_social_their_playtime");
    }
    /// <summary>
    /// My playtime
    /// </summary>
    public static string hub_social_my_playtime()
    {
        return GetString("hub_social_my_playtime");
    }
    /// <summary>
    /// Games that at least two of your friends play and you do not own.
    /// </summary>
    public static string hub_social_discovery_hint()
    {
        return GetString("hub_social_discovery_hint");
    }
    /// <summary>
    /// Nothing yet. Games that at least two of your friends play and you do not own appear here.
    /// </summary>
    public static string hub_social_discovery_none()
    {
        return GetString("hub_social_discovery_none");
    }
    /// <summary>
    /// {$count} friends play it
    /// </summary>
    public static string hub_social_friend_count(object count)
    {
        return GetString("hub_social_friend_count", ("count", count));
    }
    /// <summary>
    /// Joined {$date}
    /// </summary>
    public static string hub_social_joined(object date)
    {
        return GetString("hub_social_joined", ("date", date));
    }
    /// <summary>
    /// Owner
    /// </summary>
    public static string hub_social_owner()
    {
        return GetString("hub_social_owner");
    }
    /// <summary>
    /// Verified
    /// </summary>
    public static string hub_social_verified()
    {
        return GetString("hub_social_verified");
    }
    /// <summary>
    /// Partnered
    /// </summary>
    public static string hub_social_partnered()
    {
        return GetString("hub_social_partnered");
    }
    /// <summary>
    /// Community
    /// </summary>
    public static string hub_social_community()
    {
        return GetString("hub_social_community");
    }
    /// <summary>
    /// Nothing to show. Connect Discord under Account settings first.
    /// </summary>
    public static string hub_social_no_discord()
    {
        return GetString("hub_social_no_discord");
    }
    /// <summary>
    /// The gaming accounts on your Discord profile, and which of them Game Scrobbler can sync.
    /// </summary>
    public static string hub_social_accounts_hint()
    {
        return GetString("hub_social_accounts_hint");
    }
    /// <summary>
    /// Not supported
    /// </summary>
    public static string hub_social_unsupported()
    {
        return GetString("hub_social_unsupported");
    }
    /// <summary>
    /// Saved groups
    /// </summary>
    public static string hub_coop_saved()
    {
        return GetString("hub_coop_saved");
    }
    /// <summary>
    /// Save this group
    /// </summary>
    public static string hub_coop_save()
    {
        return GetString("hub_coop_save");
    }
    /// <summary>
    /// Select up to {$max} games to save with your group. Only you can see it.
    /// </summary>
    public static string hub_coop_save_hint(object max)
    {
        return GetString("hub_coop_save_hint", ("max", max));
    }
    /// <summary>
    /// You can save up to {$max} groups.
    /// </summary>
    public static string hub_coop_saved_full(object max)
    {
        return GetString("hub_coop_saved_full", ("max", max));
    }
    /// <summary>
    /// Remove the saved group "{$name}"?
    /// </summary>
    public static string hub_coop_remove_confirm(object name)
    {
        return GetString("hub_coop_remove_confirm", ("name", name));
    }
    /// <summary>
    /// Start over
    /// </summary>
    public static string hub_coop_clear()
    {
        return GetString("hub_coop_clear");
    }
    /// <summary>
    /// Co-op
    /// </summary>
    public static string hub_coop_mode()
    {
        return GetString("hub_coop_mode");
    }
    /// <summary>
    /// Group size
    /// </summary>
    public static string hub_coop_size()
    {
        return GetString("hub_coop_size");
    }
    /// <summary>
    /// Owned by
    /// </summary>
    public static string hub_coop_owned()
    {
        return GetString("hub_coop_owned");
    }
    /// <summary>
    /// Everyone on Steam
    /// </summary>
    public static string hub_coop_everyone_steam()
    {
        return GetString("hub_coop_everyone_steam");
    }
    /// <summary>
    /// {$choice}, or unknown
    /// </summary>
    public static string hub_coop_or_unknown(object choice)
    {
        return GetString("hub_coop_or_unknown", ("choice", choice));
    }
    /// <summary>
    /// No online co-op
    /// </summary>
    public static string hub_coop_offline()
    {
        return GetString("hub_coop_offline");
    }
    /// <summary>
    /// Online co-op unknown
    /// </summary>
    public static string hub_coop_unknown()
    {
        return GetString("hub_coop_unknown");
    }
    /// <summary>
    /// Enter a name first.
    /// </summary>
    public static string hub_error_name()
    {
        return GetString("hub_error_name");
    }
    /// <summary>
    /// Open
    /// </summary>
    public static string hub_open_page()
    {
        return GetString("hub_open_page");
    }
    /// <summary>
    /// The platforms Game Scrobbler syncs from, and how each one is doing.
    /// </summary>
    public static string hub_account_about()
    {
        return GetString("hub_account_about");
    }
    /// <summary>
    /// Your name, picture, handle and public page.
    /// </summary>
    public static string hub_account_about_profile()
    {
        return GetString("hub_account_about_profile");
    }
    /// <summary>
    /// Which tabs are at the top and what Home shows, on all your devices.
    /// </summary>
    public static string hub_account_about_layout()
    {
        return GetString("hub_account_about_layout");
    }
    /// <summary>
    /// A live picture of the game you are playing, for your own website or profile.
    /// </summary>
    public static string hub_account_about_playing()
    {
        return GetString("hub_account_about_playing");
    }
    /// <summary>
    /// What the AI features may use, and which apps can reach your account.
    /// </summary>
    public static string hub_account_about_ai()
    {
        return GetString("hub_account_about_ai");
    }
    /// <summary>
    /// Export, disconnect or delete your data.
    /// </summary>
    public static string hub_account_about_data()
    {
        return GetString("hub_account_about_data");
    }
    /// <summary>
    /// Layout
    /// </summary>
    public static string hub_account_layout()
    {
        return GetString("hub_account_layout");
    }
    /// <summary>
    /// Accounts that need your attention: {$count}
    /// </summary>
    public static string hub_account_attention(object count)
    {
        return GetString("hub_account_attention", ("count", count));
    }
    /// <summary>
    /// Sync all
    /// </summary>
    public static string hub_account_sync_all()
    {
        return GetString("hub_account_sync_all");
    }
    /// <summary>
    /// The sync has started. New data appears in a few minutes.
    /// </summary>
    public static string hub_account_sync_started()
    {
        return GetString("hub_account_sync_started");
    }
    /// <summary>
    /// {$failed} of {$count} accounts could not be synced. Please try again later.
    /// </summary>
    public static string hub_account_sync_some(object failed, object count)
    {
        return GetString("hub_account_sync_some", ("failed", failed), ("count", count));
    }
    /// <summary>
    /// Never synced
    /// </summary>
    public static string hub_account_never()
    {
        return GetString("hub_account_never");
    }
    /// <summary>
    /// No successful sync in over a week.
    /// </summary>
    public static string hub_account_stale()
    {
        return GetString("hub_account_stale");
    }
    /// <summary>
    /// No sync in over a week. Open Playnite on that PC to sync its library.
    /// </summary>
    public static string hub_account_stale_playnite()
    {
        return GetString("hub_account_stale_playnite");
    }
    /// <summary>
    /// Reconnect
    /// </summary>
    public static string hub_account_reconnect()
    {
        return GetString("hub_account_reconnect");
    }
    /// <summary>
    /// Sign in to this platform again on the website.
    /// </summary>
    public static string hub_account_reconnect_hint()
    {
        return GetString("hub_account_reconnect_hint");
    }
    /// <summary>
    /// Reconnect needed
    /// </summary>
    public static string hub_account_health_reconnect()
    {
        return GetString("hub_account_health_reconnect");
    }
    /// <summary>
    /// Pending
    /// </summary>
    public static string hub_account_health_paused()
    {
        return GetString("hub_account_health_paused");
    }
    /// <summary>
    /// Retired
    /// </summary>
    public static string hub_account_health_retired()
    {
        return GetString("hub_account_health_retired");
    }
    /// <summary>
    /// Out of date
    /// </summary>
    public static string hub_account_health_stale()
    {
        return GetString("hub_account_health_stale");
    }
    /// <summary>
    /// Synced
    /// </summary>
    public static string hub_account_health_synced()
    {
        return GetString("hub_account_health_synced");
    }
    /// <summary>
    /// Main
    /// </summary>
    public static string hub_account_main()
    {
        return GetString("hub_account_main");
    }
    /// <summary>
    /// Connected services
    /// </summary>
    public static string hub_account_services()
    {
        return GetString("hub_account_services");
    }
    /// <summary>
    /// IsThereAnyDeal, itch.io, RetroAchievements and Speedrun.com
    /// </summary>
    public static string hub_account_services_hint()
    {
        return GetString("hub_account_services_hint");
    }
    /// <summary>
    /// Shows your channel and live status. Connect it on the website.
    /// </summary>
    public static string hub_account_twitch()
    {
        return GetString("hub_account_twitch");
    }
    /// <summary>
    /// Name of this PC
    /// </summary>
    public static string hub_account_pc_name()
    {
        return GetString("hub_account_pc_name");
    }
    /// <summary>
    /// Include DLC
    /// </summary>
    public static string hub_account_steam_dlc()
    {
        return GetString("hub_account_steam_dlc");
    }
    /// <summary>
    /// Track achievements
    /// </summary>
    public static string hub_account_steam_achievements()
    {
        return GetString("hub_account_steam_achievements");
    }
    /// <summary>
    /// Gamer ID
    /// </summary>
    public static string hub_account_gamer_id()
    {
        return GetString("hub_account_gamer_id");
    }
    /// <summary>
    /// I no longer use this PC
    /// </summary>
    public static string hub_account_retire()
    {
        return GetString("hub_account_retire");
    }
    /// <summary>
    /// Retiring a PC stops its sync and keeps the games and hours recorded on it. Disconnecting removes what was recorded only there.
    /// </summary>
    public static string hub_account_retire_hint()
    {
        return GetString("hub_account_retire_hint");
    }
    /// <summary>
    /// Retire {$name}? Its sync stops. Its games and hours are kept, and you can resume at any time.
    /// </summary>
    public static string hub_account_retire_confirm(object name)
    {
        return GetString("hub_account_retire_confirm", ("name", name));
    }
    /// <summary>
    /// Resume syncing
    /// </summary>
    public static string hub_account_resume()
    {
        return GetString("hub_account_resume");
    }
    /// <summary>
    /// Email
    /// </summary>
    public static string hub_account_email()
    {
        return GetString("hub_account_email");
    }
    /// <summary>
    /// The address for sign-in codes and account notices is changed on the website.
    /// </summary>
    public static string hub_account_email_hint()
    {
        return GetString("hub_account_email_hint");
    }
    /// <summary>
    /// Authorized apps
    /// </summary>
    public static string hub_account_apps()
    {
        return GetString("hub_account_apps");
    }
    /// <summary>
    /// Apps you have let into your account are listed on the website, where you can remove them.
    /// </summary>
    public static string hub_account_apps_hint()
    {
        return GetString("hub_account_apps_hint");
    }
    /// <summary>
    /// Name and picture
    /// </summary>
    public static string hub_profile_identity()
    {
        return GetString("hub_profile_identity");
    }
    /// <summary>
    /// Name from
    /// </summary>
    public static string hub_profile_name_source()
    {
        return GetString("hub_profile_name_source");
    }
    /// <summary>
    /// Picture from
    /// </summary>
    public static string hub_profile_picture_source()
    {
        return GetString("hub_profile_picture_source");
    }
    /// <summary>
    /// Turn off or replace the page on the website
    /// </summary>
    public static string hub_profile_turn_off()
    {
        return GetString("hub_profile_turn_off");
    }
    /// <summary>
    /// Pinned tabs
    /// </summary>
    public static string hub_pinned()
    {
        return GetString("hub_pinned");
    }
    /// <summary>
    /// Pinned
    /// </summary>
    public static string hub_pinned_yes()
    {
        return GetString("hub_pinned_yes");
    }
    /// <summary>
    /// You can pin up to {$max} tabs.
    /// </summary>
    public static string hub_pinned_full(object max)
    {
        return GetString("hub_pinned_full", ("max", max));
    }
    /// <summary>
    /// Pin
    /// </summary>
    public static string hub_pin()
    {
        return GetString("hub_pin");
    }
    /// <summary>
    /// Unpin
    /// </summary>
    public static string hub_unpin()
    {
        return GetString("hub_unpin");
    }
    /// <summary>
    /// Data of disconnected accounts
    /// </summary>
    public static string hub_data_kept()
    {
        return GetString("hub_data_kept");
    }
    /// <summary>
    /// No longer synced, data kept
    /// </summary>
    public static string hub_data_kept_hint()
    {
        return GetString("hub_data_kept_hint");
    }
    /// <summary>
    /// Delete everything that was synced from {$name}? This cannot be undone.
    /// </summary>
    public static string hub_data_kept_confirm(object name)
    {
        return GetString("hub_data_kept_confirm", ("name", name));
    }
    /// <summary>
    /// Disconnect all platforms
    /// </summary>
    public static string hub_data_disconnect_all()
    {
        return GetString("hub_data_disconnect_all");
    }
    /// <summary>
    /// Stops the sync of every platform. Your stored data and your main account stay.
    /// </summary>
    public static string hub_data_disconnect_all_hint()
    {
        return GetString("hub_data_disconnect_all_hint");
    }
    /// <summary>
    /// Disconnect every platform except your main account?
    /// </summary>
    public static string hub_data_disconnect_all_confirm()
    {
        return GetString("hub_data_disconnect_all_confirm");
    }
    /// <summary>
    /// Delete your data
    /// </summary>
    public static string hub_data_delete()
    {
        return GetString("hub_data_delete");
    }
    /// <summary>
    /// Choose what Home shows
    /// </summary>
    public static string hub_account_layout_home()
    {
        return GetString("hub_account_layout_home");
    }
    /// <summary>
    /// Go to a page, list or game
    /// </summary>
    public static string hub_find_text()
    {
        return GetString("hub_find_text");
    }
    /// <summary>
    /// Search pages, lists and games (Ctrl+K)
    /// </summary>
    public static string hub_find_hint()
    {
        return GetString("hub_find_hint");
    }
    /// <summary>
    /// Page
    /// </summary>
    public static string hub_find_page()
    {
        return GetString("hub_find_page");
    }
    /// <summary>
    /// List
    /// </summary>
    public static string hub_find_list()
    {
        return GetString("hub_find_list");
    }
    /// <summary>
    /// Website
    /// </summary>
    public static string hub_find_website()
    {
        return GetString("hub_find_website");
    }
    /// <summary>
    /// Browse all games
    /// </summary>
    public static string hub_find_catalog()
    {
        return GetString("hub_find_catalog");
    }
    /// <summary>
    /// Gaming events
    /// </summary>
    public static string hub_find_events()
    {
        return GetString("hub_find_events");
    }
    /// <summary>
    /// New results
    /// </summary>
    public static string hub_tab_news()
    {
        return GetString("hub_tab_news");
    }
    /// <summary>
    /// Your library is syncing. This page updates once it is done.
    /// </summary>
    public static string hub_sync_running()
    {
        return GetString("hub_sync_running");
    }
    /// <summary>
    /// Syncing {$names}. This page updates once it is done.
    /// </summary>
    public static string hub_sync_running_names(object names)
    {
        return GetString("hub_sync_running_names", ("names", names));
    }
    /// <summary>
    /// This PC is not linked to a Game Scrobbler account yet
    /// </summary>
    public static string hub_link_title()
    {
        return GetString("hub_link_title");
    }
    /// <summary>
    /// Link this PC to keep your games in your own account, connect platforms like Steam and Xbox, and see everything on the website.
    /// </summary>
    public static string hub_link_text()
    {
        return GetString("hub_link_text");
    }
    /// <summary>
    /// Link this PC
    /// </summary>
    public static string hub_link_open()
    {
        return GetString("hub_link_open");
    }
    /// <summary>
    /// Not now
    /// </summary>
    public static string hub_link_later()
    {
        return GetString("hub_link_later");
    }
    /// <summary>
    /// Sign in, or create an account, in your browser and link this PC there. Then confirm it in Playnite. The dashboard updates by itself.
    /// </summary>
    public static string hub_link_waiting()
    {
        return GetString("hub_link_waiting");
    }
    /// <summary>
    /// Link this PC to your account first. After that you can connect platforms like Steam, Xbox and Discord.
    /// </summary>
    public static string hub_link_first()
    {
        return GetString("hub_link_first");
    }
    /// <summary>
    /// No playtime yet
    /// </summary>
    public static string hub_no_playtime_title()
    {
        return GetString("hub_no_playtime_title");
    }
    /// <summary>
    /// This needs games you have played. Play something, sync your library, then come back.
    /// </summary>
    public static string hub_no_playtime_text()
    {
        return GetString("hub_no_playtime_text");
    }
    /// <summary>
    /// Notifications
    /// </summary>
    public static string hub_notifications()
    {
        return GetString("hub_notifications");
    }
    /// <summary>
    /// Inbox
    /// </summary>
    public static string hub_notifications_active()
    {
        return GetString("hub_notifications_active");
    }
    /// <summary>
    /// Needs an answer
    /// </summary>
    public static string hub_notifications_attention()
    {
        return GetString("hub_notifications_attention");
    }
    /// <summary>
    /// History
    /// </summary>
    public static string hub_notifications_history()
    {
        return GetString("hub_notifications_history");
    }
    /// <summary>
    /// Type
    /// </summary>
    public static string hub_notifications_type()
    {
        return GetString("hub_notifications_type");
    }
    /// <summary>
    /// Information
    /// </summary>
    public static string hub_notifications_info()
    {
        return GetString("hub_notifications_info");
    }
    /// <summary>
    /// Success
    /// </summary>
    public static string hub_notifications_success()
    {
        return GetString("hub_notifications_success");
    }
    /// <summary>
    /// Warnings
    /// </summary>
    public static string hub_notifications_warning()
    {
        return GetString("hub_notifications_warning");
    }
    /// <summary>
    /// Errors
    /// </summary>
    public static string hub_notifications_error()
    {
        return GetString("hub_notifications_error");
    }
    /// <summary>
    /// Announcements
    /// </summary>
    public static string hub_notifications_announcement()
    {
        return GetString("hub_notifications_announcement");
    }
    /// <summary>
    /// Priority
    /// </summary>
    public static string hub_notifications_priority()
    {
        return GetString("hub_notifications_priority");
    }
    /// <summary>
    /// Low
    /// </summary>
    public static string hub_notifications_low()
    {
        return GetString("hub_notifications_low");
    }
    /// <summary>
    /// Normal
    /// </summary>
    public static string hub_notifications_normal()
    {
        return GetString("hub_notifications_normal");
    }
    /// <summary>
    /// High
    /// </summary>
    public static string hub_notifications_high()
    {
        return GetString("hub_notifications_high");
    }
    /// <summary>
    /// Urgent
    /// </summary>
    public static string hub_notifications_urgent()
    {
        return GetString("hub_notifications_urgent");
    }
    /// <summary>
    /// New
    /// </summary>
    public static string hub_notifications_new()
    {
        return GetString("hub_notifications_new");
    }
    /// <summary>
    /// There are no notifications.
    /// </summary>
    public static string hub_notifications_none()
    {
        return GetString("hub_notifications_none");
    }
    /// <summary>
    /// Mark as read
    /// </summary>
    public static string hub_notifications_read()
    {
        return GetString("hub_notifications_read");
    }
    /// <summary>
    /// Mark all as read
    /// </summary>
    public static string hub_notifications_read_all()
    {
        return GetString("hub_notifications_read_all");
    }
    /// <summary>
    /// OK, understood
    /// </summary>
    public static string hub_notifications_acknowledge()
    {
        return GetString("hub_notifications_acknowledge");
    }
    /// <summary>
    /// Dismiss
    /// </summary>
    public static string hub_notifications_dismiss()
    {
        return GetString("hub_notifications_dismiss");
    }
    /// <summary>
    /// Answered in {$seconds} s
    /// </summary>
    public static string hub_chat_responded(object seconds)
    {
        return GetString("hub_chat_responded", ("seconds", seconds));
    }
    /// <summary>
    /// {$count} messages
    /// </summary>
    public static string hub_chat_messages(object count)
    {
        return GetString("hub_chat_messages", ("count", count));
    }
    /// <summary>
    /// Continue a recent conversation
    /// </summary>
    public static string hub_chat_recent()
    {
        return GetString("hub_chat_recent");
    }
    /// <summary>
    /// All platforms
    /// </summary>
    public static string hub_chat_all_platforms()
    {
        return GetString("hub_chat_all_platforms");
    }
    /// <summary>
    /// Which platform to ask about
    /// </summary>
    public static string hub_chat_scope()
    {
        return GetString("hub_chat_scope");
    }
    /// <summary>
    /// Enter sends, Shift+Enter starts a new line
    /// </summary>
    public static string hub_chat_keys()
    {
        return GetString("hub_chat_keys");
    }
    /// <summary>
    /// This answer did not finish. What arrived is kept.
    /// </summary>
    public static string hub_chat_incomplete()
    {
        return GetString("hub_chat_incomplete");
    }
    /// <summary>
    /// Ask again
    /// </summary>
    public static string hub_chat_reuse()
    {
        return GetString("hub_chat_reuse");
    }
    /// <summary>
    /// 1 game
    /// </summary>
    public static string hub_games_one()
    {
        return GetString("hub_games_one");
    }
    /// <summary>
    /// 1 day
    /// </summary>
    public static string hub_days_one()
    {
        return GetString("hub_days_one");
    }
    /// <summary>
    /// 1 session
    /// </summary>
    public static string hub_event_session_one()
    {
        return GetString("hub_event_session_one");
    }
    /// <summary>
    /// 1 game added
    /// </summary>
    public static string hub_event_game_added_one()
    {
        return GetString("hub_event_game_added_one");
    }
    /// <summary>
    /// 1 game in common
    /// </summary>
    public static string hub_social_shared_one()
    {
        return GetString("hub_social_shared_one");
    }
    /// <summary>
    /// 1 friend plays it
    /// </summary>
    public static string hub_social_friend_one()
    {
        return GetString("hub_social_friend_one");
    }
    /// <summary>
    /// Last synced: 1 game · {$time}
    /// </summary>
    public static string last_synced_one(object time)
    {
        return GetString("last_synced_one", ("time", time));
    }
    /// <summary>
    /// Search by name
    /// </summary>
    public static string hub_search_name()
    {
        return GetString("hub_search_name");
    }
    /// <summary>
    /// No achievements yet
    /// </summary>
    public static string hub_achievements_start()
    {
        return GetString("hub_achievements_start");
    }
    /// <summary>
    /// Playnite imports achievements itself. Sign in to the Steam or GOG add-on in Playnite, then update your library. A connected account such as Steam also works.
    /// </summary>
    public static string hub_achievements_start_hint()
    {
        return GetString("hub_achievements_start_hint");
    }
    /// <summary>
    /// Currently playing
    /// </summary>
    public static string hub_reason_playing()
    {
        return GetString("hub_reason_playing");
    }
    /// <summary>
    /// Started but unfinished
    /// </summary>
    public static string hub_reason_unfinished()
    {
        return GetString("hub_reason_unfinished");
    }
    /// <summary>
    /// Priority {$priority}
    /// </summary>
    public static string hub_reason_priority(object priority)
    {
        return GetString("hub_reason_priority", ("priority", priority));
    }
    /// <summary>
    /// Worth another visit
    /// </summary>
    public static string hub_reason_revisit()
    {
        return GetString("hub_reason_revisit");
    }
    /// <summary>
    /// {$time} left
    /// </summary>
    public static string hub_reason_remaining(object time)
    {
        return GetString("hub_reason_remaining", ("time", time));
    }
    /// <summary>
    /// Short game
    /// </summary>
    public static string hub_reason_short()
    {
        return GetString("hub_reason_short");
    }
    /// <summary>
    /// Epic adventure
    /// </summary>
    public static string hub_reason_epic()
    {
        return GetString("hub_reason_epic");
    }
    /// <summary>
    /// Matches your taste
    /// </summary>
    public static string hub_reason_taste()
    {
        return GetString("hub_reason_taste");
    }
    /// <summary>
    /// Relaxing
    /// </summary>
    public static string hub_reason_relaxing()
    {
        return GetString("hub_reason_relaxing");
    }
    /// <summary>
    /// Challenging
    /// </summary>
    public static string hub_reason_challenging()
    {
        return GetString("hub_reason_challenging");
    }
    /// <summary>
    /// Game Scrobbler library sync
    /// </summary>
    public static string sync_operation_name()
    {
        return GetString("sync_operation_name");
    }
    /// <summary>
    /// Syncing library...
    /// </summary>
    public static string sync_in_progress()
    {
        return GetString("sync_in_progress");
    }
    /// <summary>
    /// One of your games could not be identified, so it is not shown here.
    /// </summary>
    public static string hub_universe_unmatched_one()
    {
        return GetString("hub_universe_unmatched_one");
    }
    /// <summary>
    /// {$count} of your games could not be identified, so they are not shown here.
    /// </summary>
    public static string hub_universe_unmatched_count(object count)
    {
        return GetString("hub_universe_unmatched_count", ("count", count));
    }
    /// <summary>
    /// This could not be saved, because it was not found. It may have been removed in the meantime. Select Refresh to see the current state.
    /// </summary>
    public static string hub_error_change_gone()
    {
        return GetString("hub_error_change_gone");
    }
    /// <summary>
    /// The game could not be added to this list. If the list still exists, link this PC to your account first.
    /// </summary>
    public static string hub_lists_link_first()
    {
        return GetString("hub_lists_link_first");
    }
    /// <summary>
    /// At least {$count} of your games could not be identified, so most charts and tables leave them out.
    /// </summary>
    public static string hub_games_unidentified(object count)
    {
        return GetString("hub_games_unidentified", ("count", count));
    }
    /// <summary>
    /// Achievements from Playnite are not sent, because "{$setting}" is turned off in the plugin settings. Turn it on to see them here. A connected account such as Steam also works.
    /// </summary>
    public static string hub_achievements_start_off(object setting)
    {
        return GetString("hub_achievements_start_off", ("setting", setting));
    }
    /// <summary>
    /// Confirm Account Linking
    /// </summary>
    public static string confirm_linking_title()
    {
        return GetString("confirm_linking_title");
    }
    /// <summary>
    /// A website is requesting to link this Playnite installation to a GameScrobbler account.
    /// 
    /// Only continue if you just clicked "Link Playnite" on gamescrobbler.com yourself.
    /// </summary>
    public static string confirm_linking_body()
    {
        return GetString("confirm_linking_body");
    }
    /// <summary>
    /// Invalid user ID format received from server
    /// </summary>
    public static string invalid_user_id_format()
    {
        return GetString("invalid_user_id_format");
    }
    /// <summary>
    /// The installation changed or was disabled during this request. Please try again.
    /// </summary>
    public static string identity_changed_during_request()
    {
        return GetString("identity_changed_during_request");
    }
    /// <summary>
    /// Couldn't reach GameScrobbler to authorize the deletion. Check your internet connection and try again.
    /// </summary>
    public static string delete_no_token()
    {
        return GetString("delete_no_token");
    }
    /// <summary>
    /// Your data has already been deleted. The plugin is now disabled.
    /// </summary>
    public static string delete_already_done()
    {
        return GetString("delete_already_done");
    }
    /// <summary>
    /// This installation couldn't be verified. Reconnect your account, then try deleting again.
    /// </summary>
    public static string delete_auth_failed()
    {
        return GetString("delete_auth_failed");
    }
    /// <summary>
    /// Game Scrobbler could not read its saved data and is disabled for this session. The file was left untouched at {$path} so it can be repaired or removed.
    /// </summary>
    public static string data_unreadable(object path)
    {
        return GetString("data_unreadable", ("path", path));
    }
    /// <summary>
    /// Game Scrobbler could not open a private browser profile for the dashboard, so it was not loaded. Restart Playnite to try again.
    /// </summary>
    public static string dashboard_profile_failed()
    {
        return GetString("dashboard_profile_failed");
    }
    /// <summary>
    /// en
    /// </summary>
    public static string language_code()
    {
        return GetString("language_code");
    }
    /// <summary>
    /// Plugin is disabled. Opt back in to link your account.
    /// </summary>
    public static string link_opted_out()
    {
        return GetString("link_opted_out");
    }
    /// <summary>
    /// Failed to load the Game Scrobbler dashboard. Please try again later.
    /// </summary>
    public static string dashboard_load_failed()
    {
        return GetString("dashboard_load_failed");
    }
    /// <summary>
    /// Failed to load the Game Scrobbler dashboard. The WebView2 runtime may not be installed.
    /// </summary>
    public static string dashboard_webview_missing()
    {
        return GetString("dashboard_webview_missing");
    }
    /// <summary>
    /// Dark
    /// </summary>
    public static string theme_dark()
    {
        return GetString("theme_dark");
    }
    /// <summary>
    /// Light
    /// </summary>
    public static string theme_light()
    {
        return GetString("theme_light");
    }
    /// <summary>
    /// System
    /// </summary>
    public static string theme_system()
    {
        return GetString("theme_system");
    }
    /// <summary>
    /// Playnite play history
    /// </summary>
    public static string history_import_title()
    {
        return GetString("history_import_title");
    }
    /// <summary>
    /// Adds the sessions from Playnite's own play history, including those from before you installed Game Scrobbler. Sessions you already have are not added twice.
    /// </summary>
    public static string history_import_hint()
    {
        return GetString("history_import_hint");
    }
    /// <summary>
    /// Import sessions
    /// </summary>
    public static string history_import_button()
    {
        return GetString("history_import_button");
    }
    /// <summary>
    /// Remove imported sessions
    /// </summary>
    public static string history_import_remove_button()
    {
        return GetString("history_import_remove_button");
    }
    /// <summary>
    /// Reading your play history...
    /// </summary>
    public static string history_import_reading()
    {
        return GetString("history_import_reading");
    }
    /// <summary>
    /// Import your play history into Game Scrobbler?
    /// 
    /// Play sessions: {$sessions}
    /// Games: {$games}
    /// 
    /// This sends the game, the start time and the length of each session. You can remove the imported sessions again at any time.
    /// </summary>
    public static string history_import_confirm_body(object sessions, object games)
    {
        return GetString("history_import_confirm_body", ("sessions", sessions), ("games", games));
    }
    /// <summary>
    /// Sessions sent: {$sent} of {$total}...
    /// </summary>
    public static string history_import_progress(object sent, object total)
    {
        return GetString("history_import_progress", ("sent", sent), ("total", total));
    }
    /// <summary>
    /// Sessions sent: {$count}. The ones you did not have yet will appear on your dashboard soon.
    /// </summary>
    public static string history_import_done(object count)
    {
        return GetString("history_import_done", ("count", count));
    }
    /// <summary>
    /// There were no sessions to import.
    /// </summary>
    public static string history_import_nothing()
    {
        return GetString("history_import_nothing");
    }
    /// <summary>
    /// The import stopped. Sessions sent: {$sent} of {$total}. Import again to send the rest. Nothing is added twice.
    /// </summary>
    public static string history_import_stopped(object sent, object total)
    {
        return GetString("history_import_stopped", ("sent", sent), ("total", total));
    }
    /// <summary>
    /// Sessions sent: {$sent} of {$total}. That is the limit for now. Import again in an hour to send the rest.
    /// </summary>
    public static string history_import_rate_limited(object sent, object total)
    {
        return GetString("history_import_rate_limited", ("sent", sent), ("total", total));
    }
    /// <summary>
    /// Already imported before: {$count}.
    /// </summary>
    public static string history_import_already(object count)
    {
        return GetString("history_import_already", ("count", count));
    }
    /// <summary>
    /// Left out, because the time or length cannot be right: {$count}.
    /// </summary>
    public static string history_import_rejected(object count)
    {
        return GetString("history_import_rejected", ("count", count));
    }
    /// <summary>
    /// Skipped, because the game is no longer in Playnite or its library is not supported: {$count}.
    /// </summary>
    public static string history_import_skipped(object count)
    {
        return GetString("history_import_skipped", ("count", count));
    }
    /// <summary>
    /// Sessions typed in by hand are not shown: {$count}.
    /// </summary>
    public static string history_import_hand_entered(object count)
    {
        return GetString("history_import_hand_entered", ("count", count));
    }
    /// <summary>
    /// Couldn't reach GameScrobbler. Check your internet connection and try again.
    /// </summary>
    public static string history_import_no_token()
    {
        return GetString("history_import_no_token");
    }
    /// <summary>
    /// Remove every session you imported from Playnite's play history? Sessions Game Scrobbler recorded stay. You can import again later.
    /// </summary>
    public static string history_import_remove_confirm_body()
    {
        return GetString("history_import_remove_confirm_body");
    }
    /// <summary>
    /// Removing...
    /// </summary>
    public static string history_import_removing()
    {
        return GetString("history_import_removing");
    }
    /// <summary>
    /// Imported sessions removed: {$count}.
    /// </summary>
    public static string history_import_removed(object count)
    {
        return GetString("history_import_removed", ("count", count));
    }
    /// <summary>
    /// The imported sessions could not be removed. Please try again later.
    /// </summary>
    public static string history_import_remove_failed()
    {
        return GetString("history_import_remove_failed");
    }
    /// <summary>
    /// PC / Device Name (optional)
    /// </summary>
    public static string device_label_title()
    {
        return GetString("device_label_title");
    }
    /// <summary>
    /// Give this Playnite installation a friendly name to identify it on gamescrobbler.com (e.g., Gaming PC, Living Room, Steam Deck). Leave blank to omit.
    /// </summary>
    public static string device_label_description()
    {
        return GetString("device_label_description");
    }
    /// <summary>
    /// Optional label for this PC or device (max 50 characters)
    /// </summary>
    public static string device_label_tooltip()
    {
        return GetString("device_label_tooltip");
    }
    /// <summary>
    /// Device label must be {$count} characters or fewer.
    /// </summary>
    public static string device_label_too_long(object count)
    {
        return GetString("device_label_too_long", ("count", count));
    }
    /// <summary>
    /// Already use GameScrobbler? Link this PC in your browser to sync with your existing account.
    /// </summary>
    public static string first_run_link_prompt()
    {
        return GetString("first_run_link_prompt");
    }
    /// <summary>
    /// Leaderboard
    /// </summary>
    public static string hub_social_leaderboard()
    {
        return GetString("hub_social_leaderboard");
    }
    /// <summary>
    /// You and your friends ranked by total playtime. Friends with a public Steam profile are listed whether or not they use GameScrobbler. Your total counts only Steam, plus Xbox when Xbox friends are listed.
    /// </summary>
    public static string hub_social_leaderboard_intro()
    {
        return GetString("hub_social_leaderboard_intro");
    }
    /// <summary>
    /// No friends to rank yet
    /// </summary>
    public static string hub_social_leaderboard_none()
    {
        return GetString("hub_social_leaderboard_none");
    }
    /// <summary>
    /// Friends with a public Steam profile appear here once their libraries are synced.
    /// </summary>
    public static string hub_social_leaderboard_none_hint()
    {
        return GetString("hub_social_leaderboard_none_hint");
    }
    /// <summary>
    /// You
    /// </summary>
    public static string hub_social_leaderboard_you()
    {
        return GetString("hub_social_leaderboard_you");
    }
    /// <summary>
    /// Attach a game list file
    /// </summary>
    public static string hub_chat_file_attach()
    {
        return GetString("hub_chat_file_attach");
    }
    /// <summary>
    /// Remove file
    /// </summary>
    public static string hub_chat_file_remove()
    {
        return GetString("hub_chat_file_remove");
    }
    /// <summary>
    /// Reading the file...
    /// </summary>
    public static string hub_chat_file_reading()
    {
        return GetString("hub_chat_file_reading");
    }
    /// <summary>
    /// {$count} games recognized, {$left} left out
    /// </summary>
    public static string hub_chat_file_ready(object count, object left)
    {
        return GetString("hub_chat_file_ready", ("count", count), ("left", left));
    }
    /// <summary>
    /// 1 game recognized, {$left} left out
    /// </summary>
    public static string hub_chat_file_ready_one(object left)
    {
        return GetString("hub_chat_file_ready_one", ("left", left));
    }
    /// <summary>
    /// This file could not be read. Attach a CSV or Grouvee JSON export of up to 1 MB.
    /// </summary>
    public static string hub_chat_file_failed()
    {
        return GetString("hub_chat_file_failed");
    }
    /// <summary>
    /// No game in this file was recognized.
    /// </summary>
    public static string hub_chat_file_empty()
    {
        return GetString("hub_chat_file_empty");
    }
    /// <summary>
    /// Import this file.
    /// </summary>
    public static string hub_chat_file_import()
    {
        return GetString("hub_chat_file_import");
    }
    /// <summary>
    /// File attached
    /// </summary>
    public static string hub_chat_file_attached()
    {
        return GetString("hub_chat_file_attached");
    }
    /// <summary>
    /// The chat reads only the numbers, not the contents of the file.
    /// </summary>
    public static string hub_chat_file_privacy()
    {
        return GetString("hub_chat_file_privacy");
    }
    /// <summary>
    /// Shorten the question a little so that it can be sent with the file.
    /// </summary>
    public static string hub_chat_file_too_long()
    {
        return GetString("hub_chat_file_too_long");
    }
    /// <summary>
    /// Ask about this
    /// </summary>
    public static string hub_scope_ask()
    {
        return GetString("hub_scope_ask");
    }
    /// <summary>
    /// Find unplayed
    /// </summary>
    public static string hub_scope_unplayed()
    {
        return GetString("hub_scope_unplayed");
    }
    /// <summary>
    /// Save to list
    /// </summary>
    public static string hub_scope_save()
    {
        return GetString("hub_scope_save");
    }
    /// <summary>
    /// Name of the new list
    /// </summary>
    public static string hub_scope_list_name()
    {
        return GetString("hub_scope_list_name");
    }
    /// <summary>
    /// The list was created, but its games were not saved. Try again to add them to the same list.
    /// </summary>
    public static string hub_scope_save_retry()
    {
        return GetString("hub_scope_save_retry");
    }
    /// <summary>
    /// Choose a smaller group to ask about it or save it (up to {$count} games).
    /// </summary>
    public static string hub_scope_limit(object count)
    {
        return GetString("hub_scope_limit", ("count", count));
    }
    /// <summary>
    /// Top played games in this period
    /// </summary>
    public static string hub_scope_top_played()
    {
        return GetString("hub_scope_top_played");
    }
    /// <summary>
    /// Games played in {$month}
    /// </summary>
    public static string hub_scope_month(object month)
    {
        return GetString("hub_scope_month", ("month", month));
    }
    /// <summary>
    /// Help me understand this selection: {$title}. Use my actual recorded activity and explain any missing coverage.
    /// </summary>
    public static string hub_scope_prompt(object title)
    {
        return GetString("hub_scope_prompt", ("title", title));
    }
    /// <summary>
    /// Brought into this chat
    /// </summary>
    public static string hub_scope_title()
    {
        return GetString("hub_scope_title");
    }
    /// <summary>
    /// Use this question
    /// </summary>
    public static string hub_scope_use_prompt()
    {
        return GetString("hub_scope_use_prompt");
    }
    /// <summary>
    /// Clear context
    /// </summary>
    public static string hub_scope_clear()
    {
        return GetString("hub_scope_clear");
    }
    /// <summary>
    /// Copy image
    /// </summary>
    public static string hub_copy_image()
    {
        return GetString("hub_copy_image");
    }
    /// <summary>
    /// Could not make the image. Please try again.
    /// </summary>
    public static string hub_error_image()
    {
        return GetString("hub_error_image");
    }
    /// <summary>
    /// Image
    /// </summary>
    public static string hub_picture_slide()
    {
        return GetString("hub_picture_slide");
    }
    /// <summary>
    /// Size
    /// </summary>
    public static string hub_picture_size()
    {
        return GetString("hub_picture_size");
    }
    /// <summary>
    /// Wide (16:9)
    /// </summary>
    public static string hub_picture_wide()
    {
        return GetString("hub_picture_wide");
    }
    /// <summary>
    /// Story (9:16)
    /// </summary>
    public static string hub_picture_story()
    {
        return GetString("hub_picture_story");
    }
    /// <summary>
    /// Post (4:5)
    /// </summary>
    public static string hub_picture_post()
    {
        return GetString("hub_picture_post");
    }
    /// <summary>
    /// Headline game
    /// </summary>
    public static string hub_picture_game()
    {
        return GetString("hub_picture_game");
    }
    /// <summary>
    /// Card with all figures
    /// </summary>
    public static string hub_picture_card()
    {
        return GetString("hub_picture_card");
    }
    /// <summary>
    /// My year
    /// </summary>
    public static string hub_picture_year()
    {
        return GetString("hub_picture_year");
    }
    /// <summary>
    /// My gaming so far
    /// </summary>
    public static string hub_picture_so_far()
    {
        return GetString("hub_picture_so_far");
    }
    /// <summary>
    /// Top games
    /// </summary>
    public static string hub_picture_top_games()
    {
        return GetString("hub_picture_top_games");
    }
    /// <summary>
    /// My months
    /// </summary>
    public static string hub_picture_months()
    {
        return GetString("hub_picture_months");
    }
    /// <summary>
    /// My Game Age
    /// </summary>
    public static string hub_picture_age()
    {
        return GetString("hub_picture_age");
    }
    /// <summary>
    /// Where I stand
    /// </summary>
    public static string hub_picture_standing()
    {
        return GetString("hub_picture_standing");
    }
    /// <summary>
    /// Gaming personality
    /// </summary>
    public static string hub_picture_personality()
    {
        return GetString("hub_picture_personality");
    }
    /// <summary>
    /// Share on {$site}
    /// </summary>
    public static string hub_share_on(object site)
    {
        return GetString("hub_share_on", ("site", site));
    }
    /// <summary>
    /// Copy text for Discord
    /// </summary>
    public static string hub_share_discord()
    {
        return GetString("hub_share_discord");
    }
    /// <summary>
    /// My {$year} GS Play Report: {$hours}, {$games}, #1 {$title}. Get yours: {$link}
    /// </summary>
    public static string hub_share_discord_text(object year, object hours, object games, object title, object link)
    {
        return GetString("hub_share_discord_text", ("year", year), ("hours", hours), ("games", games), ("title", title), ("link", link));
    }
    /// <summary>
    /// My GS Play Report so far: {$hours} played all-time, #1 {$title}. Get yours: {$link}
    /// </summary>
    public static string hub_share_discord_quick(object hours, object title, object link)
    {
        return GetString("hub_share_discord_quick", ("hours", hours), ("title", title), ("link", link));
    }
    /// <summary>
    /// Challenge a friend
    /// </summary>
    public static string hub_share_challenge()
    {
        return GetString("hub_share_challenge");
    }
    /// <summary>
    /// Can you guess my number 1 game of {$year}? {$link}
    /// </summary>
    public static string hub_share_challenge_text(object year, object link)
    {
        return GetString("hub_share_challenge_text", ("year", year), ("link", link));
    }
    /// <summary>
    /// Fullscreen
    /// </summary>
    public static string hub_fullscreen()
    {
        return GetString("hub_fullscreen");
    }
    /// <summary>
    /// Exit fullscreen
    /// </summary>
    public static string hub_fullscreen_exit()
    {
        return GetString("hub_fullscreen_exit");
    }
    /// <summary>
    /// Handwriting font
    /// </summary>
    public static string hub_board_font()
    {
        return GetString("hub_board_font");
    }
    /// <summary>
    /// Copy caption
    /// </summary>
    public static string hub_dossier_caption()
    {
        return GetString("hub_dossier_caption");
    }
    /// <summary>
    /// My gaming case file is open, and the evidence is all over the board. {$link}
    /// </summary>
    public static string hub_dossier_caption_text(object link)
    {
        return GetString("hub_dossier_caption_text", ("link", link));
    }
    /// <summary>
    /// Share profile
    /// </summary>
    public static string hub_profile_share()
    {
        return GetString("hub_profile_share");
    }
    /// <summary>
    /// Share your gaming profile
    /// </summary>
    public static string hub_profile_share_title()
    {
        return GetString("hub_profile_share_title");
    }
    /// <summary>
    /// Live link sharing is off
    /// </summary>
    public static string hub_profile_link_off()
    {
        return GetString("hub_profile_link_off");
    }
    /// <summary>
    /// The live page shows your archetype, game and playtime totals, achievements, streak, genres and top games. The link also grants read access to your library, recommendations and mind map. Live now-playing sharing is separate.
    /// </summary>
    public static string hub_profile_link_shows()
    {
        return GetString("hub_profile_link_shows");
    }
    /// <summary>
    /// Platform display
    /// </summary>
    public static string hub_stores()
    {
        return GetString("hub_stores");
    }
    /// <summary>
    /// Merged
    /// </summary>
    public static string hub_stores_merged()
    {
        return GetString("hub_stores_merged");
    }
    /// <summary>
    /// Combine direct and aggregated copies, such as those from Playnite, into one entry
    /// </summary>
    public static string hub_stores_merged_hint()
    {
        return GetString("hub_stores_merged_hint");
    }
    /// <summary>
    /// Separate
    /// </summary>
    public static string hub_stores_separate()
    {
        return GetString("hub_stores_separate");
    }
    /// <summary>
    /// Show direct and aggregated copies separately
    /// </summary>
    public static string hub_stores_separate_hint()
    {
        return GetString("hub_stores_separate_hint");
    }
    /// <summary>
    /// Direct only
    /// </summary>
    public static string hub_stores_direct()
    {
        return GetString("hub_stores_direct");
    }
    /// <summary>
    /// Prefer direct integrations when a game appears more than once
    /// </summary>
    public static string hub_stores_direct_hint()
    {
        return GetString("hub_stores_direct_hint");
    }
    /// <summary>
    /// Per platform
    /// </summary>
    public static string hub_stores_each()
    {
        return GetString("hub_stores_each");
    }
    /// <summary>
    /// Show a separate card for each platform with its own playtime
    /// </summary>
    public static string hub_stores_each_hint()
    {
        return GetString("hub_stores_each_hint");
    }
    /// <summary>
    /// {$store} via {$source}
    /// </summary>
    public static string hub_stores_via(object store, object source)
    {
        return GetString("hub_stores_via", ("store", store), ("source", source));
    }
    /// <summary>
    /// Kills
    /// </summary>
    public static string hub_match_kills()
    {
        return GetString("hub_match_kills");
    }
    /// <summary>
    /// Deaths
    /// </summary>
    public static string hub_match_deaths()
    {
        return GetString("hub_match_deaths");
    }
    /// <summary>
    /// Assists
    /// </summary>
    public static string hub_match_assists()
    {
        return GetString("hub_match_assists");
    }
    /// <summary>
    /// K/D ratio
    /// </summary>
    public static string hub_match_ratio()
    {
        return GetString("hub_match_ratio");
    }
    /// <summary>
    /// Outcome
    /// </summary>
    public static string hub_match_outcome()
    {
        return GetString("hub_match_outcome");
    }
    /// <summary>
    /// Victory
    /// </summary>
    public static string hub_match_victory()
    {
        return GetString("hub_match_victory");
    }
    /// <summary>
    /// Defeat
    /// </summary>
    public static string hub_match_defeat()
    {
        return GetString("hub_match_defeat");
    }
    /// <summary>
    /// Draw
    /// </summary>
    public static string hub_match_draw()
    {
        return GetString("hub_match_draw");
    }
    /// <summary>
    /// Mode
    /// </summary>
    public static string hub_match_mode()
    {
        return GetString("hub_match_mode");
    }
    /// <summary>
    /// Ranked
    /// </summary>
    public static string hub_match_ranked()
    {
        return GetString("hub_match_ranked");
    }
    /// <summary>
    /// Map
    /// </summary>
    public static string hub_match_map()
    {
        return GetString("hub_match_map");
    }
    /// <summary>
    /// Character
    /// </summary>
    public static string hub_match_character()
    {
        return GetString("hub_match_character");
    }
    /// <summary>
    /// Rounds
    /// </summary>
    public static string hub_match_rounds()
    {
        return GetString("hub_match_rounds");
    }
    /// <summary>
    /// Match ID
    /// </summary>
    public static string hub_match_id()
    {
        return GetString("hub_match_id");
    }
    /// <summary>
    /// Match data coverage
    /// </summary>
    public static string hub_stats_matches()
    {
        return GetString("hub_stats_matches");
    }
    /// <summary>
    /// Sessions with match data
    /// </summary>
    public static string hub_stats_matches_share()
    {
        return GetString("hub_stats_matches_share");
    }
    /// <summary>
    /// {$count} of {$total} sessions
    /// </summary>
    public static string hub_stats_matches_count(object count, object total)
    {
        return GetString("hub_stats_matches_count", ("count", count), ("total", total));
    }
    /// <summary>
    /// {$metric}: how it is calculated
    /// </summary>
    public static string hub_metric_open(object metric)
    {
        return GetString("hub_metric_open", ("metric", metric));
    }
    /// <summary>
    /// Total playtime can include history imported before tracking started. Timeline and recaps use recorded sessions, so their totals can differ.
    /// </summary>
    public static string hub_metric_lifetime()
    {
        return GetString("hub_metric_lifetime");
    }
    /// <summary>
    /// Editions are grouped into one game for library totals.
    /// </summary>
    public static string hub_metric_merge()
    {
        return GetString("hub_metric_merge");
    }
    /// <summary>
    /// With a platform selected, only the games you own there count, and only what was recorded there.
    /// </summary>
    public static string hub_metric_source()
    {
        return GetString("hub_metric_source");
    }
    /// <summary>
    /// The playtime of the sessions recorded in the last 7 days. A day starts at midnight UTC.
    /// </summary>
    public static string hub_metric_week()
    {
        return GetString("hub_metric_week");
    }
    /// <summary>
    /// The games in your library, including those that could not be identified.
    /// </summary>
    public static string hub_metric_games()
    {
        return GetString("hub_metric_games");
    }
    /// <summary>
    /// Every game with playtime, even if no session was recorded for it.
    /// </summary>
    public static string hub_metric_played()
    {
        return GetString("hub_metric_played");
    }
    /// <summary>
    /// The sessions that were recorded. Playtime from before tracking started has no sessions.
    /// </summary>
    public static string hub_metric_sessions()
    {
        return GetString("hub_metric_sessions");
    }
    /// <summary>
    /// Days in a row with at least one recorded session. A day starts at midnight UTC, and the current streak still counts if the last session was yesterday.
    /// </summary>
    public static string hub_metric_streak()
    {
        return GetString("hub_metric_streak");
    }
    /// <summary>
    /// Unlocked achievements and available achievements arrive separately. An unknown total means the data is incomplete, not that all achievements are unlocked.
    /// </summary>
    public static string hub_metric_achievements()
    {
        return GetString("hub_metric_achievements");
    }
    /// <summary>
    /// The share of achievements you unlocked, in games where the total is known.
    /// </summary>
    public static string hub_metric_completion()
    {
        return GetString("hub_metric_completion");
    }
    /// <summary>
    /// Unlocked achievements of the rarest tier. Those whose rarity is unknown are not counted.
    /// </summary>
    public static string hub_metric_ultra_rare()
    {
        return GetString("hub_metric_ultra_rare");
    }
    /// <summary>
    /// Only sessions with a measured length of up to 24 hours count. Playtime that was only noticed at a sync is left out here.
    /// </summary>
    public static string hub_metric_session_length()
    {
        return GetString("hub_metric_session_length");
    }
    /// <summary>
    /// The day of the week with the most playtime in recorded sessions. A day starts at midnight UTC.
    /// </summary>
    public static string hub_metric_favorite_day()
    {
        return GetString("hub_metric_favorite_day");
    }
    /// <summary>
    /// The game with the earliest known date since which you have owned it.
    /// </summary>
    public static string hub_metric_oldest_game()
    {
        return GetString("hub_metric_oldest_game");
    }
    /// <summary>
    /// How long the main stories take of the games you have not played on any platform. Games of unknown length are not counted.
    /// </summary>
    public static string hub_metric_backlog()
    {
        return GetString("hub_metric_backlog");
    }
    /// <summary>
    /// The one with the most playtime. Games that could not be identified are not counted.
    /// </summary>
    public static string hub_metric_top()
    {
        return GetString("hub_metric_top");
    }
    /// <summary>
    /// Account freshness
    /// </summary>
    public static string hub_metric_freshness()
    {
        return GetString("hub_metric_freshness");
    }
    /// <summary>
    /// Something looks wrong?
    /// </summary>
    public static string hub_metric_report()
    {
        return GetString("hub_metric_report");
    }
    /// <summary>
    /// Describe what is wrong, copy the details and send them to {$address}. Nothing is sent automatically.
    /// </summary>
    public static string hub_metric_report_hint(object address)
    {
        return GetString("hub_metric_report_hint", ("address", address));
    }
    /// <summary>
    /// What is wrong?
    /// </summary>
    public static string hub_metric_question()
    {
        return GetString("hub_metric_question");
    }
    /// <summary>
    /// Copy details
    /// </summary>
    public static string hub_metric_report_copy()
    {
        return GetString("hub_metric_report_copy");
    }
    /// <summary>
    /// Describe what is wrong first.
    /// </summary>
    public static string hub_metric_report_empty()
    {
        return GetString("hub_metric_report_empty");
    }
    /// <summary>
    /// Content
    /// </summary>
    public static string hub_account_content()
    {
        return GetString("hub_account_content");
    }
    /// <summary>
    /// Show adult images (I am 18 or older)
    /// </summary>
    public static string hub_adult_images()
    {
        return GetString("hub_adult_images");
    }
    /// <summary>
    /// Art of games with explicit adult content is hidden by default. Turn this on only if you are at least 18. Covers from your Playnite library are always shown.
    /// </summary>
    public static string hub_adult_images_hint()
    {
        return GetString("hub_adult_images_hint");
    }
    /// <summary>
    /// While it is on, anyone with the link can see your public page and share links. Turning it off hides all of them at once.
    /// </summary>
    public static string hub_profile_effect()
    {
        return GetString("hub_profile_effect");
    }
    /// <summary>
    /// Connect a web account before you turn on your public profile.
    /// </summary>
    public static string hub_profile_web_account()
    {
        return GetString("hub_profile_web_account");
    }
    /// <summary>
    /// No email address yet
    /// </summary>
    public static string hub_account_email_none()
    {
        return GetString("hub_account_email_none");
    }
    /// <summary>
    /// Verified
    /// </summary>
    public static string hub_account_email_verified()
    {
        return GetString("hub_account_email_verified");
    }
    /// <summary>
    /// Not verified yet
    /// </summary>
    public static string hub_account_email_unverified()
    {
        return GetString("hub_account_email_unverified");
    }
    /// <summary>
    /// Theme
    /// </summary>
    public static string hub_playing_theme()
    {
        return GetString("hub_playing_theme");
    }
    /// <summary>
    /// Transparent
    /// </summary>
    public static string hub_playing_transparent()
    {
        return GetString("hub_playing_transparent");
    }
    /// <summary>
    /// Card
    /// </summary>
    public static string hub_playing_card()
    {
        return GetString("hub_playing_card");
    }
    /// <summary>
    /// Compact
    /// </summary>
    public static string hub_playing_compact()
    {
        return GetString("hub_playing_compact");
    }
    /// <summary>
    /// Copy HTML
    /// </summary>
    public static string hub_playing_copy_html()
    {
        return GetString("hub_playing_copy_html");
    }
    /// <summary>
    /// Copy BBCode for forums
    /// </summary>
    public static string hub_playing_copy_bbcode()
    {
        return GetString("hub_playing_copy_bbcode");
    }
    /// <summary>
    /// Copy JSON link
    /// </summary>
    public static string hub_playing_copy_json()
    {
        return GetString("hub_playing_copy_json");
    }
    /// <summary>
    /// Last used: {$time}
    /// </summary>
    public static string hub_account_apps_used(object time)
    {
        return GetString("hub_account_apps_used", ("time", time));
    }
    /// <summary>
    /// Not used yet
    /// </summary>
    public static string hub_account_apps_unused()
    {
        return GetString("hub_account_apps_unused");
    }
    /// <summary>
    /// Stay connected: yes
    /// </summary>
    public static string hub_account_apps_stay()
    {
        return GetString("hub_account_apps_stay");
    }
    /// <summary>
    /// Stay connected: no
    /// </summary>
    public static string hub_account_apps_leave()
    {
        return GetString("hub_account_apps_leave");
    }
    /// <summary>
    /// Verified
    /// </summary>
    public static string hub_account_apps_verified()
    {
        return GetString("hub_account_apps_verified");
    }
    /// <summary>
    /// No apps have access to your account.
    /// </summary>
    public static string hub_account_apps_none()
    {
        return GetString("hub_account_apps_none");
    }
    /// <summary>
    /// Apps could not be loaded.
    /// </summary>
    public static string hub_account_apps_failed()
    {
        return GetString("hub_account_apps_failed");
    }
    /// <summary>
    /// You can end an app's access on the website, which stops it right away. Anything it already wrote to your account stays.
    /// </summary>
    public static string hub_account_apps_end()
    {
        return GetString("hub_account_apps_end");
    }
    /// <summary>
    /// Games you have hidden are not counted.
    /// </summary>
    public static string hub_metric_hidden()
    {
        return GetString("hub_metric_hidden");
    }
    /// <summary>
    /// This figure is always for all time, whatever period is selected.
    /// </summary>
    public static string hub_metric_all_time()
    {
        return GetString("hub_metric_all_time");
    }
    /// <summary>
    /// Only what happened in the selected period counts.
    /// </summary>
    public static string hub_metric_in_period()
    {
        return GetString("hub_metric_in_period");
    }
    /// <summary>
    /// This is not the playtime within the selected period, but the playtime of all time of the games with a session recorded in it. Games that could not be identified always count. If there is no session in the period, all games count.
    /// </summary>
    public static string hub_metric_playtime_period()
    {
        return GetString("hub_metric_playtime_period");
    }
    /// <summary>
    /// The games with playtime and a session recorded in the selected period. Games that could not be identified always count. If there is no session in the period, all games with playtime count.
    /// </summary>
    public static string hub_metric_played_period()
    {
        return GetString("hub_metric_played_period");
    }
    /// <summary>
    /// Only achievements unlocked in the selected period count. The number of available achievements is for all time.
    /// </summary>
    public static string hub_metric_achievements_period()
    {
        return GetString("hub_metric_achievements_period");
    }
    /// <summary>
    /// The achievements unlocked in the selected period are divided by all available achievements of your games, so the figure is small for a short period.
    /// </summary>
    public static string hub_metric_completion_period()
    {
        return GetString("hub_metric_completion_period");
    }
    /// <summary>
    /// The share of the sessions recorded by Overwolf that have match details.
    /// </summary>
    public static string hub_metric_matches()
    {
        return GetString("hub_metric_matches");
    }
}

public static partial class LocId
{

    /// <summary>
    /// Installation ID
    /// </summary>
    public const string install_id_section_title = "install_id_section_title";
    /// <summary>
    /// Your unique plugin installation identifier, used to link your account.
    /// </summary>
    public const string install_id_description = "install_id_description";
    /// <summary>
    /// Click the ID above to copy it to your clipboard.
    /// </summary>
    public const string install_id_copy_hint = "install_id_copy_hint";
    /// <summary>
    /// Click to copy ID to clipboard
    /// </summary>
    public const string install_id_copy_tooltip = "install_id_copy_tooltip";
    /// <summary>
    /// Theme & Dashboard
    /// </summary>
    public const string theme_section_title = "theme_section_title";
    /// <summary>
    /// Theme of the web dashboard. The native dashboard follows your Playnite theme.
    /// </summary>
    public const string theme_description = "theme_description";
    /// <summary>
    /// Choose which dashboard Game Scrobbler opens in Playnite.
    /// </summary>
    public const string dashboard_interface_description = "dashboard_interface_description";
    /// <summary>
    /// Web dashboard: the full Game Scrobbler hub, with charts and insights. Needs an internet connection.
    /// </summary>
    public const string dashboard_interface_web = "dashboard_interface_web";
    /// <summary>
    /// Native dashboard: the hub in your Playnite theme, with your synced stats, library, lists and achievements. Needs an internet connection.
    /// </summary>
    public const string dashboard_interface_native = "dashboard_interface_native";
    /// <summary>
    /// New Dashboard Experience
    /// </summary>
    public const string new_dashboard_experience_label = "new_dashboard_experience_label";
    /// <summary>
    /// Enable the new dashboard experience with enhanced features
    /// </summary>
    public const string new_dashboard_experience_tooltip = "new_dashboard_experience_tooltip";
    /// <summary>
    /// Account Linking
    /// </summary>
    public const string account_linking_section_title = "account_linking_section_title";
    /// <summary>
    /// Link Account on Website
    /// </summary>
    public const string link_on_website_button = "link_on_website_button";
    /// <summary>
    /// or enter your token manually
    /// </summary>
    public const string manual_token_separator = "manual_token_separator";
    /// <summary>
    /// Link Account
    /// </summary>
    public const string link_account_button = "link_account_button";
    /// <summary>
    /// Disconnect Account
    /// </summary>
    public const string disconnect_account_button = "disconnect_account_button";
    /// <summary>
    /// Disconnects your account from GameScrobbler. Your game data is kept on the server.
    /// </summary>
    public const string disconnect_account_tooltip = "disconnect_account_tooltip";
    /// <summary>
    /// Disconnect Account
    /// </summary>
    public const string disconnect_dialog_title = "disconnect_dialog_title";
    /// <summary>
    /// Disconnect your account? Your game data will be kept on the server.
    /// You can re-link anytime.
    /// </summary>
    public const string disconnect_dialog_body = "disconnect_dialog_body";
    /// <summary>
    /// No account is currently linked.
    /// </summary>
    public const string disconnect_no_account = "disconnect_no_account";
    /// <summary>
    /// Account disconnected.
    /// </summary>
    public const string status_disconnected = "status_disconnected";
    /// <summary>
    /// Token expired — click "Open website to link" to get a new one.
    /// </summary>
    public const string status_token_expired = "status_token_expired";
    /// <summary>
    /// Token expires in ~{$minutes}:{$seconds}
    /// </summary>
    public const string token_countdown_format = "token_countdown_format";
    /// <summary>
    /// Token Expired
    /// </summary>
    public const string token_expired_dialog_title = "token_expired_dialog_title";
    /// <summary>
    /// Your link token has expired.
    /// 
    /// Would you like to open the linking page to get a new one?
    /// </summary>
    public const string token_expired_dialog_body = "token_expired_dialog_body";
    /// <summary>
    /// Account Linking Success
    /// </summary>
    public const string link_success_dialog_title = "link_success_dialog_title";
    /// <summary>
    /// Account successfully linked!
    /// User ID: {$userId}
    /// </summary>
    public const string link_success_dialog_body = "link_success_dialog_body";
    /// <summary>
    /// Account Linking Failed
    /// </summary>
    public const string link_failed_dialog_title = "link_failed_dialog_title";
    /// <summary>
    /// Account Linking Failed — Retry?
    /// </summary>
    public const string link_failed_retry_dialog_title = "link_failed_retry_dialog_title";
    /// <summary>
    /// Account linking failed after multiple attempts:
    /// {$error}
    /// 
    /// Please try again later.
    /// </summary>
    public const string link_failed_retries_body = "link_failed_retries_body";
    /// <summary>
    /// Account linking failed due to a network error:
    /// {$error}
    /// 
    /// Would you like to retry?
    /// </summary>
    public const string link_failed_network_body = "link_failed_network_body";
    /// <summary>
    /// Account linking failed: {$error}
    /// </summary>
    public const string link_failed_body = "link_failed_body";
    /// <summary>
    /// Sync Settings
    /// </summary>
    public const string sync_settings_section_title = "sync_settings_section_title";
    /// <summary>
    /// Library Sync:
    /// </summary>
    public const string library_sync_label = "library_sync_label";
    /// <summary>
    /// Notifications
    /// </summary>
    public const string notifications_section_title = "notifications_section_title";
    /// <summary>
    /// Show version update notifications
    /// </summary>
    public const string show_update_notifications_label = "show_update_notifications_label";
    /// <summary>
    /// Show important notifications from GameScrobbler
    /// </summary>
    public const string show_important_notifications_label = "show_important_notifications_label";
    /// <summary>
    /// Privacy Controls
    /// </summary>
    public const string privacy_section_title = "privacy_section_title";
    /// <summary>
    /// Disable error reporting (Sentry)
    /// </summary>
    public const string disable_sentry_label = "disable_sentry_label";
    /// <summary>
    /// Disable analytics (PostHog)
    /// </summary>
    public const string disable_posthog_label = "disable_posthog_label";
    /// <summary>
    /// Sync achievements
    /// </summary>
    public const string sync_achievements_label = "sync_achievements_label";
    /// <summary>
    /// Disable game activity tracking (Scrobbling)
    /// </summary>
    public const string disable_scrobbling_label = "disable_scrobbling_label";
    /// <summary>
    /// You will not be able to benefit from features that rely on session data
    /// </summary>
    public const string scrobbling_disabled_warning = "scrobbling_disabled_warning";
    /// <summary>
    /// Danger Zone
    /// </summary>
    public const string danger_zone_section_title = "danger_zone_section_title";
    /// <summary>
    /// Please only use this option if you want to delete your Playnite data in the GameScrobbler servers. After your delete request you cannot continue using the GameScrobbler addon without opting in again.
    /// </summary>
    public const string danger_zone_warning = "danger_zone_warning";
    /// <summary>
    /// Delete My Data
    /// </summary>
    public const string delete_my_data_button = "delete_my_data_button";
    /// <summary>
    /// Opt Back In
    /// </summary>
    public const string opt_back_in_button = "opt_back_in_button";
    /// <summary>
    /// Link your plugin to your GS account to own and persist your data. Visit
    /// </summary>
    public const string account_linking_hint_prefix = "account_linking_hint_prefix";
    /// <summary>
    /// to get started.
    /// </summary>
    public const string account_linking_hint_suffix = "account_linking_hint_suffix";
    /// <summary>
    /// Status:
    /// </summary>
    public const string status_label = "status_label";
    /// <summary>
    /// Connected to GameScrobbler
    /// </summary>
    public const string connection_status_connected = "connection_status_connected";
    /// <summary>
    /// Disconnected
    /// </summary>
    public const string connection_status_disconnected = "connection_status_disconnected";
    /// <summary>
    /// Opted Out
    /// </summary>
    public const string connection_status_opted_out = "connection_status_opted_out";
    /// <summary>
    /// Linking...
    /// </summary>
    public const string linking_in_progress = "linking_in_progress";
    /// <summary>
    /// Opens gamescrobbler.com in your browser to link your account automatically
    /// </summary>
    public const string open_website_to_link_tooltip = "open_website_to_link_tooltip";
    /// <summary>
    /// Enter your account linking token here
    /// </summary>
    public const string token_input_tooltip = "token_input_tooltip";
    /// <summary>
    /// ✓ Token: Active
    /// </summary>
    public const string token_status_active = "token_status_active";
    /// <summary>
    /// ⚠ Token: Pending registration
    /// </summary>
    public const string token_status_pending = "token_status_pending";
    /// <summary>
    /// {$count} scrobbles queued — will retry automatically
    /// </summary>
    public const string pending_scrobbles_format = "pending_scrobbles_format";
    /// <summary>
    /// {$count} scrobbles lost due to server errors
    /// </summary>
    public const string dropped_scrobbles_format = "dropped_scrobbles_format";
    /// <summary>
    /// Never synced
    /// </summary>
    public const string never_synced = "never_synced";
    /// <summary>
    /// Last synced: {$count} games · {$time}
    /// </summary>
    public const string last_synced_format = "last_synced_format";
    /// <summary>
    /// just now
    /// </summary>
    public const string elapsed_just_now = "elapsed_just_now";
    /// <summary>
    /// {$count} minutes ago
    /// </summary>
    public const string elapsed_minutes_format = "elapsed_minutes_format";
    /// <summary>
    /// {$count} hours ago
    /// </summary>
    public const string elapsed_hours_format = "elapsed_hours_format";
    /// <summary>
    /// {$count} days ago
    /// </summary>
    public const string elapsed_days_format = "elapsed_days_format";
    /// <summary>
    /// less than a minute
    /// </summary>
    public const string remaining_less_than_minute = "remaining_less_than_minute";
    /// <summary>
    /// {$count} minutes
    /// </summary>
    public const string remaining_minutes_format = "remaining_minutes_format";
    /// <summary>
    /// {$hours} hours {$minutes} minutes
    /// </summary>
    public const string remaining_hours_minutes_format = "remaining_hours_minutes_format";
    /// <summary>
    /// {$count} hours
    /// </summary>
    public const string remaining_hours_format = "remaining_hours_format";
    /// <summary>
    /// Show a notification in Playnite when a new plugin version is available
    /// </summary>
    public const string show_update_notifications_tooltip = "show_update_notifications_tooltip";
    /// <summary>
    /// Show notifications about important updates and announcements
    /// </summary>
    public const string show_important_notifications_tooltip = "show_important_notifications_tooltip";
    /// <summary>
    /// Prevents sending crash reports and diagnostic data to improve the plugin
    /// </summary>
    public const string disable_sentry_tooltip = "disable_sentry_tooltip";
    /// <summary>
    /// Prevents sending anonymous usage analytics to help improve the plugin
    /// </summary>
    public const string disable_posthog_tooltip = "disable_posthog_tooltip";
    /// <summary>
    /// Sends the achievements Playnite has imported for your games. Your sessions and playtime sync either way.
    /// </summary>
    public const string sync_achievements_tooltip = "sync_achievements_tooltip";
    /// <summary>
    /// Prevents scrobbling of your game playing activity
    /// </summary>
    public const string disable_scrobbling_tooltip = "disable_scrobbling_tooltip";
    /// <summary>
    /// Re-enable the plugin and resume syncing
    /// </summary>
    public const string opt_back_in_tooltip = "opt_back_in_tooltip";
    /// <summary>
    /// Text copied to clipboard!
    /// </summary>
    public const string copied_to_clipboard = "copied_to_clipboard";
    /// <summary>
    /// Success
    /// </summary>
    public const string copied_dialog_title = "copied_dialog_title";
    /// <summary>
    /// Failed to copy text: {$error}
    /// </summary>
    public const string copy_failed_format = "copy_failed_format";
    /// <summary>
    /// Failed to open URL: {$error}
    /// </summary>
    public const string open_url_failed_format = "open_url_failed_format";
    /// <summary>
    /// Error
    /// </summary>
    public const string error_dialog_title = "error_dialog_title";
    /// <summary>
    /// Are you sure you want to delete all your data from GameScrobbler servers?
    /// 
    /// This will:
    /// • Remove your library, sessions, and achievements from our servers
    /// • Disable all plugin features
    /// • Require you to opt in again to resume using the plugin
    /// 
    /// This action cannot be undone.
    /// </summary>
    public const string delete_confirm_body = "delete_confirm_body";
    /// <summary>
    /// Delete My Data
    /// </summary>
    public const string delete_confirm_title = "delete_confirm_title";
    /// <summary>
    /// Are you absolutely sure? Your data will be permanently deleted from the GameScrobbler servers.
    /// </summary>
    public const string delete_final_body = "delete_final_body";
    /// <summary>
    /// Final Confirmation
    /// </summary>
    public const string delete_final_title = "delete_final_title";
    /// <summary>
    /// Deleting...
    /// </summary>
    public const string deleting_in_progress = "deleting_in_progress";
    /// <summary>
    /// Re-enable the GameScrobbler plugin?
    /// 
    /// You will need to restart Playnite for all features to resume.
    /// </summary>
    public const string opt_back_in_confirm_body = "opt_back_in_confirm_body";
    /// <summary>
    /// Opt Back In
    /// </summary>
    public const string opt_back_in_confirm_title = "opt_back_in_confirm_title";
    /// <summary>
    /// Please enter a token
    /// </summary>
    public const string please_enter_token = "please_enter_token";
    /// <summary>
    /// Verifying token...
    /// </summary>
    public const string verifying_token = "verifying_token";
    /// <summary>
    /// Successfully linked account!
    /// </summary>
    public const string link_success = "link_success";
    /// <summary>
    /// {$error} Click "Link Account" to retry.
    /// </summary>
    public const string network_error_retry_format = "network_error_retry_format";
    /// <summary>
    /// Error: {$error} Click "Link Account" to retry.
    /// </summary>
    public const string error_retry_format = "error_retry_format";
    /// <summary>
    /// Error: {$error}
    /// </summary>
    public const string error_format = "error_format";
    /// <summary>
    /// Unknown error occurred during linking
    /// </summary>
    public const string unknown_linking_error = "unknown_linking_error";
    /// <summary>
    /// Error during linking: {$error}
    /// </summary>
    public const string linking_error_format = "linking_error_format";
    /// <summary>
    /// Network error — could not reach the server. Please try again.
    /// </summary>
    public const string network_error = "network_error";
    /// <summary>
    /// Failed to disconnect account.
    /// </summary>
    public const string unlink_failed = "unlink_failed";
    /// <summary>
    /// Account is already linked to User ID: {$userId}
    /// 
    /// Do you want to link to a different account?
    /// </summary>
    public const string already_linked_body = "already_linked_body";
    /// <summary>
    /// Account Already Linked
    /// </summary>
    public const string already_linked_title = "already_linked_title";
    /// <summary>
    /// Requesting data deletion...
    /// </summary>
    public const string deleting_requesting = "deleting_requesting";
    /// <summary>
    /// Your data has been deleted. The plugin is now disabled.
    /// </summary>
    public const string delete_success = "delete_success";
    /// <summary>
    /// Too many deletion requests. Please wait 15 minutes and try again.
    /// </summary>
    public const string delete_rate_limited = "delete_rate_limited";
    /// <summary>
    /// Failed to request data deletion. Please try again later.
    /// </summary>
    public const string delete_failed = "delete_failed";
    /// <summary>
    /// An error occurred. Please try again later.
    /// </summary>
    public const string delete_error = "delete_error";
    /// <summary>
    /// Plugin re-enabled. Please restart Playnite to resume syncing.
    /// </summary>
    public const string opt_back_in_success = "opt_back_in_success";
    /// <summary>
    /// Too many attempts. Please wait and try again.
    /// </summary>
    public const string opt_back_in_rate_limited = "opt_back_in_rate_limited";
    /// <summary>
    /// Failed to re-enable. Please restart Playnite to try again.
    /// </summary>
    public const string opt_back_in_failed = "opt_back_in_failed";
    /// <summary>
    /// Re-enabling...
    /// </summary>
    public const string opt_back_in_requesting = "opt_back_in_requesting";
    /// <summary>
    /// An error occurred. Please restart Playnite to try again.
    /// </summary>
    public const string opt_back_in_error = "opt_back_in_error";
    /// <summary>
    /// Tracking is off
    /// </summary>
    public const string opted_out_title = "opted_out_title";
    /// <summary>
    /// You opted out of Game Scrobbler. Your Playnite library, sessions, and achievements were deleted from our servers, and this dashboard no longer loads any stats.
    /// </summary>
    public const string opted_out_body = "opted_out_body";
    /// <summary>
    /// Nothing is being synced. You can opt back in whenever you want.
    /// </summary>
    public const string opted_out_hint = "opted_out_hint";
    /// <summary>
    /// Restart Playnite to continue
    /// </summary>
    public const string opted_out_restart_title = "opted_out_restart_title";
    /// <summary>
    /// Game Scrobbler is on again. Close and reopen Playnite to restore the dashboard and start syncing.
    /// </summary>
    public const string opted_out_restart_body = "opted_out_restart_body";
    /// <summary>
    /// Invalid linking token received.
    /// </summary>
    public const string invalid_linking_token = "invalid_linking_token";
    /// <summary>
    /// Unexpected error processing URI request: {$error}
    /// </summary>
    public const string unexpected_uri_error_format = "unexpected_uri_error_format";
    /// <summary>
    /// Library sync completed.
    /// </summary>
    public const string sync_completed = "sync_completed";
    /// <summary>
    /// Library is already up to date.
    /// </summary>
    public const string sync_up_to_date = "sync_up_to_date";
    /// <summary>
    /// Library was already synced recently. Try again in {$time}.
    /// </summary>
    public const string sync_cooldown_format = "sync_cooldown_format";
    /// <summary>
    /// Library was already synced recently. Please try again later.
    /// </summary>
    public const string sync_cooldown_generic = "sync_cooldown_generic";
    /// <summary>
    /// Library sync failed. Check logs for details.
    /// </summary>
    public const string sync_failed = "sync_failed";
    /// <summary>
    /// Library sync encountered an error.
    /// </summary>
    public const string sync_error = "sync_error";
    /// <summary>
    /// Sync Library Now
    /// </summary>
    public const string menu_sync_library = "menu_sync_library";
    /// <summary>
    /// Open Dashboard
    /// </summary>
    public const string menu_open_dashboard = "menu_open_dashboard";
    /// <summary>
    /// Open Settings
    /// </summary>
    public const string menu_open_settings = "menu_open_settings";
    /// <summary>
    /// Game Scrobbler Stats
    /// </summary>
    public const string menu_game_stats = "menu_game_stats";
    /// <summary>
    /// Game Scrobbler Actions
    /// </summary>
    public const string sidebar_quick_actions = "sidebar_quick_actions";
    /// <summary>
    /// Playtime: {$hours} h
    /// </summary>
    public const string game_stats_playtime = "game_stats_playtime";
    /// <summary>
    /// Times played: {$count}
    /// </summary>
    public const string game_stats_play_count = "game_stats_play_count";
    /// <summary>
    /// Completion status: {$status}
    /// </summary>
    public const string game_stats_completion = "game_stats_completion";
    /// <summary>
    /// Achievements: {$unlocked} of {$total}
    /// </summary>
    public const string game_stats_achievements = "game_stats_achievements";
    /// <summary>
    /// Game Scrobbler has no data for this game yet. It appears after the next library sync.
    /// </summary>
    public const string game_stats_not_synced = "game_stats_not_synced";
    /// <summary>
    /// Game Scrobbler could not load the stats for this game. Please try again later.
    /// </summary>
    public const string game_stats_unavailable = "game_stats_unavailable";
    /// <summary>
    /// Total playtime
    /// </summary>
    public const string native_dashboard_total_playtime = "native_dashboard_total_playtime";
    /// <summary>
    /// Games
    /// </summary>
    public const string native_dashboard_games = "native_dashboard_games";
    /// <summary>
    /// Games played
    /// </summary>
    public const string native_dashboard_games_played = "native_dashboard_games_played";
    /// <summary>
    /// Play sessions
    /// </summary>
    public const string native_dashboard_sessions = "native_dashboard_sessions";
    /// <summary>
    /// Current streak (days)
    /// </summary>
    public const string native_dashboard_streak = "native_dashboard_streak";
    /// <summary>
    /// Achievements unlocked
    /// </summary>
    public const string native_dashboard_achievements = "native_dashboard_achievements";
    /// <summary>
    /// Playtime in the last 14 days
    /// </summary>
    public const string native_dashboard_activity = "native_dashboard_activity";
    /// <summary>
    /// No play sessions
    /// </summary>
    public const string native_dashboard_no_activity = "native_dashboard_no_activity";
    /// <summary>
    /// Most played
    /// </summary>
    public const string native_dashboard_most_played = "native_dashboard_most_played";
    /// <summary>
    /// Top genres
    /// </summary>
    public const string native_dashboard_genres = "native_dashboard_genres";
    /// <summary>
    /// Playtime by library
    /// </summary>
    public const string native_dashboard_by_source = "native_dashboard_by_source";
    /// <summary>
    /// Synced stats from Game Scrobbler, across every platform on your account. Days are in UTC.
    /// </summary>
    public const string native_dashboard_scope = "native_dashboard_scope";
    /// <summary>
    /// Could not load your stats from Game Scrobbler. Check your internet connection, then select Refresh.
    /// </summary>
    public const string native_dashboard_failed = "native_dashboard_failed";
    /// <summary>
    /// Loading your stats...
    /// </summary>
    public const string native_dashboard_loading = "native_dashboard_loading";
    /// <summary>
    /// Refresh
    /// </summary>
    public const string native_dashboard_refresh = "native_dashboard_refresh";
    /// <summary>
    /// < 1 min
    /// </summary>
    public const string native_dashboard_under_a_minute = "native_dashboard_under_a_minute";
    /// <summary>
    /// {$minutes} min
    /// </summary>
    public const string native_dashboard_minutes = "native_dashboard_minutes";
    /// <summary>
    /// {$hours} h
    /// </summary>
    public const string native_dashboard_hours = "native_dashboard_hours";
    /// <summary>
    /// {$hours} h {$minutes} min
    /// </summary>
    public const string native_dashboard_hours_minutes = "native_dashboard_hours_minutes";
    /// <summary>
    /// {$value}%
    /// </summary>
    public const string hub_percent = "hub_percent";
    /// <summary>
    /// Home
    /// </summary>
    public const string hub_tab_home = "hub_tab_home";
    /// <summary>
    /// Universe
    /// </summary>
    public const string hub_tab_universe = "hub_tab_universe";
    /// <summary>
    /// Timeline
    /// </summary>
    public const string hub_tab_timeline = "hub_tab_timeline";
    /// <summary>
    /// Wrapped
    /// </summary>
    public const string hub_tab_wrapped = "hub_tab_wrapped";
    /// <summary>
    /// Dossier
    /// </summary>
    public const string hub_tab_dossier = "hub_tab_dossier";
    /// <summary>
    /// Roast
    /// </summary>
    public const string hub_tab_roast = "hub_tab_roast";
    /// <summary>
    /// Chat
    /// </summary>
    public const string hub_tab_chat = "hub_tab_chat";
    /// <summary>
    /// Recommendations
    /// </summary>
    public const string hub_tab_recommendations = "hub_tab_recommendations";
    /// <summary>
    /// Library
    /// </summary>
    public const string hub_tab_library = "hub_tab_library";
    /// <summary>
    /// Lists
    /// </summary>
    public const string hub_tab_lists = "hub_tab_lists";
    /// <summary>
    /// Achievements
    /// </summary>
    public const string hub_tab_achievements = "hub_tab_achievements";
    /// <summary>
    /// Stats
    /// </summary>
    public const string hub_tab_stats = "hub_tab_stats";
    /// <summary>
    /// Social
    /// </summary>
    public const string hub_tab_social = "hub_tab_social";
    /// <summary>
    /// Account settings
    /// </summary>
    public const string hub_tab_settings = "hub_tab_settings";
    /// <summary>
    /// All
    /// </summary>
    public const string hub_filter_all = "hub_filter_all";
    /// <summary>
    /// Platform
    /// </summary>
    public const string hub_filter_platform = "hub_filter_platform";
    /// <summary>
    /// Show
    /// </summary>
    public const string hub_filter_show = "hub_filter_show";
    /// <summary>
    /// Status
    /// </summary>
    public const string hub_filter_status = "hub_filter_status";
    /// <summary>
    /// Sort by
    /// </summary>
    public const string hub_filter_sort = "hub_filter_sort";
    /// <summary>
    /// List
    /// </summary>
    public const string hub_filter_list = "hub_filter_list";
    /// <summary>
    /// Layout
    /// </summary>
    public const string hub_filter_layout = "hub_filter_layout";
    /// <summary>
    /// Covers
    /// </summary>
    public const string hub_layout_covers = "hub_layout_covers";
    /// <summary>
    /// View game
    /// </summary>
    public const string hub_open_game = "hub_open_game";
    /// <summary>
    /// Play
    /// </summary>
    public const string hub_local_play = "hub_local_play";
    /// <summary>
    /// Play ({$store})
    /// </summary>
    public const string hub_local_play_from = "hub_local_play_from";
    /// <summary>
    /// Install
    /// </summary>
    public const string hub_local_install = "hub_local_install";
    /// <summary>
    /// Install ({$store})
    /// </summary>
    public const string hub_local_install_from = "hub_local_install_from";
    /// <summary>
    /// Show in Playnite
    /// </summary>
    public const string hub_local_show = "hub_local_show";
    /// <summary>
    /// Selected in your Playnite library.
    /// </summary>
    public const string hub_local_shown = "hub_local_shown";
    /// <summary>
    /// A filter in Playnite hides this game.
    /// </summary>
    public const string hub_local_hidden = "hub_local_hidden";
    /// <summary>
    /// Asked Playnite to start {$game}.
    /// </summary>
    public const string hub_local_starting = "hub_local_starting";
    /// <summary>
    /// Asked Playnite to install {$game}.
    /// </summary>
    public const string hub_local_installing = "hub_local_installing";
    /// <summary>
    /// This game is already running, or being installed or removed.
    /// </summary>
    public const string hub_local_busy = "hub_local_busy";
    /// <summary>
    /// This game has changed in Playnite. Refresh the page and try again.
    /// </summary>
    public const string hub_local_changed = "hub_local_changed";
    /// <summary>
    /// Rarity
    /// </summary>
    public const string hub_filter_rarity = "hub_filter_rarity";
    /// <summary>
    /// Period
    /// </summary>
    public const string hub_filter_period = "hub_filter_period";
    /// <summary>
    /// Mood
    /// </summary>
    public const string hub_filter_mood = "hub_filter_mood";
    /// <summary>
    /// Time available
    /// </summary>
    public const string hub_filter_time = "hub_filter_time";
    /// <summary>
    /// Year
    /// </summary>
    public const string hub_filter_year = "hub_filter_year";
    /// <summary>
    /// All time
    /// </summary>
    public const string hub_period_all = "hub_period_all";
    /// <summary>
    /// Last 365 days
    /// </summary>
    public const string hub_period_year = "hub_period_year";
    /// <summary>
    /// Last 30 days
    /// </summary>
    public const string hub_period_month = "hub_period_month";
    /// <summary>
    /// Last 7 days
    /// </summary>
    public const string hub_period_week = "hub_period_week";
    /// <summary>
    /// Playtime
    /// </summary>
    public const string hub_sort_playtime = "hub_sort_playtime";
    /// <summary>
    /// Name
    /// </summary>
    public const string hub_sort_name = "hub_sort_name";
    /// <summary>
    /// Last played
    /// </summary>
    public const string hub_sort_last_played = "hub_sort_last_played";
    /// <summary>
    /// Recently added
    /// </summary>
    public const string hub_sort_recently_added = "hub_sort_recently_added";
    /// <summary>
    /// Critic score
    /// </summary>
    public const string hub_sort_score = "hub_sort_score";
    /// <summary>
    /// List order
    /// </summary>
    public const string hub_sort_list_order = "hub_sort_list_order";
    /// <summary>
    /// Not started
    /// </summary>
    public const string hub_status_not_started = "hub_status_not_started";
    /// <summary>
    /// In progress
    /// </summary>
    public const string hub_status_in_progress = "hub_status_in_progress";
    /// <summary>
    /// Beaten
    /// </summary>
    public const string hub_status_beaten = "hub_status_beaten";
    /// <summary>
    /// Completed
    /// </summary>
    public const string hub_status_completed = "hub_status_completed";
    /// <summary>
    /// Shelved
    /// </summary>
    public const string hub_status_shelved = "hub_status_shelved";
    /// <summary>
    /// Dropped
    /// </summary>
    public const string hub_status_dropped = "hub_status_dropped";
    /// <summary>
    /// Ultra rare
    /// </summary>
    public const string hub_rarity_ultra_rare = "hub_rarity_ultra_rare";
    /// <summary>
    /// Rare
    /// </summary>
    public const string hub_rarity_rare = "hub_rarity_rare";
    /// <summary>
    /// Uncommon
    /// </summary>
    public const string hub_rarity_uncommon = "hub_rarity_uncommon";
    /// <summary>
    /// Common
    /// </summary>
    public const string hub_rarity_common = "hub_rarity_common";
    /// <summary>
    /// Relaxing
    /// </summary>
    public const string hub_mood_relaxing = "hub_mood_relaxing";
    /// <summary>
    /// Challenging
    /// </summary>
    public const string hub_mood_challenging = "hub_mood_challenging";
    /// <summary>
    /// Short
    /// </summary>
    public const string hub_mood_short = "hub_mood_short";
    /// <summary>
    /// Long
    /// </summary>
    public const string hub_mood_long = "hub_mood_long";
    /// <summary>
    /// Add to favorites
    /// </summary>
    public const string hub_action_favorite = "hub_action_favorite";
    /// <summary>
    /// Remove from favorites
    /// </summary>
    public const string hub_action_unfavorite = "hub_action_unfavorite";
    /// <summary>
    /// Hide
    /// </summary>
    public const string hub_action_hide = "hub_action_hide";
    /// <summary>
    /// Unhide
    /// </summary>
    public const string hub_action_unhide = "hub_action_unhide";
    /// <summary>
    /// Remove
    /// </summary>
    public const string hub_action_remove = "hub_action_remove";
    /// <summary>
    /// Mark completed
    /// </summary>
    public const string hub_action_complete = "hub_action_complete";
    /// <summary>
    /// Add to wishlist
    /// </summary>
    public const string hub_action_wishlist = "hub_action_wishlist";
    /// <summary>
    /// Generate
    /// </summary>
    public const string hub_generate = "hub_generate";
    /// <summary>
    /// Generating. This can take a few minutes...
    /// </summary>
    public const string hub_generating = "hub_generating";
    /// <summary>
    /// Search
    /// </summary>
    public const string hub_search = "hub_search";
    /// <summary>
    /// Search by game name
    /// </summary>
    public const string hub_search_hint = "hub_search_hint";
    /// <summary>
    /// Previous
    /// </summary>
    public const string hub_previous = "hub_previous";
    /// <summary>
    /// Next
    /// </summary>
    public const string hub_next = "hub_next";
    /// <summary>
    /// {$first} to {$last} of {$total}
    /// </summary>
    public const string hub_page_position = "hub_page_position";
    /// <summary>
    /// Web version
    /// </summary>
    public const string hub_web_version = "hub_web_version";
    /// <summary>
    /// Native version
    /// </summary>
    public const string hub_native_version = "hub_native_version";
    /// <summary>
    /// Send
    /// </summary>
    public const string hub_chat_send = "hub_chat_send";
    /// <summary>
    /// Ask about your games
    /// </summary>
    public const string hub_chat_hint = "hub_chat_hint";
    /// <summary>
    /// New conversation
    /// </summary>
    public const string hub_chat_new = "hub_chat_new";
    /// <summary>
    /// Game Scrobbler could not answer. Please try again.
    /// </summary>
    public const string hub_chat_failed = "hub_chat_failed";
    /// <summary>
    /// Nothing to show yet.
    /// </summary>
    public const string hub_empty = "hub_empty";
    /// <summary>
    /// This feature uses AI and needs your consent. Select Generate to read the terms.
    /// </summary>
    public const string hub_error_ai_consent = "hub_error_ai_consent";
    /// <summary>
    /// There are no played games in your synced library yet.
    /// </summary>
    public const string hub_error_library_empty = "hub_error_library_empty";
    /// <summary>
    /// Too many requests. Wait a moment, then select Refresh.
    /// </summary>
    public const string hub_error_rate_limited = "hub_error_rate_limited";
    /// <summary>
    /// The change could not be saved. Please try again.
    /// </summary>
    public const string hub_error_change_failed = "hub_error_change_failed";
    /// <summary>
    /// The generation failed. Please try again.
    /// </summary>
    public const string hub_error_generation_failed = "hub_error_generation_failed";
    /// <summary>
    /// The generation is taking longer than usual. Select Refresh in a few minutes.
    /// </summary>
    public const string hub_error_generation_slow = "hub_error_generation_slow";
    /// <summary>
    /// Latest sessions
    /// </summary>
    public const string hub_home_recent_sessions = "hub_home_recent_sessions";
    /// <summary>
    /// Play a game, and your playtime, sessions and most played games show up here.
    /// </summary>
    public const string hub_home_no_playtime = "hub_home_no_playtime";
    /// <summary>
    /// Play next from your library
    /// </summary>
    public const string hub_play_next_title = "hub_play_next_title";
    /// <summary>
    /// Main story: {$time}
    /// </summary>
    public const string hub_main_story = "hub_main_story";
    /// <summary>
    /// Playing now
    /// </summary>
    public const string hub_session_active = "hub_session_active";
    /// <summary>
    /// Added to library
    /// </summary>
    public const string hub_event_game_added = "hub_event_game_added";
    /// <summary>
    /// First played
    /// </summary>
    public const string hub_event_first_played = "hub_event_first_played";
    /// <summary>
    /// Achievement
    /// </summary>
    public const string hub_event_achievement = "hub_event_achievement";
    /// <summary>
    /// Unplayed
    /// </summary>
    public const string hub_library_unplayed = "hub_library_unplayed";
    /// <summary>
    /// Recently added
    /// </summary>
    public const string hub_library_recently_added = "hub_library_recently_added";
    /// <summary>
    /// Favorites
    /// </summary>
    public const string hub_library_favorites = "hub_library_favorites";
    /// <summary>
    /// Hidden
    /// </summary>
    public const string hub_library_hidden = "hub_library_hidden";
    /// <summary>
    /// Not played
    /// </summary>
    public const string hub_library_not_played = "hub_library_not_played";
    /// <summary>
    /// Not matched to a known game
    /// </summary>
    public const string hub_library_unmatched = "hub_library_unmatched";
    /// <summary>
    /// Favorite
    /// </summary>
    public const string hub_library_favorite = "hub_library_favorite";
    /// <summary>
    /// More options
    /// </summary>
    public const string hub_library_options = "hub_library_options";
    /// <summary>
    /// {$count} editions owned
    /// </summary>
    public const string hub_library_editions = "hub_library_editions";
    /// <summary>
    /// Critics: {$score} of 100
    /// </summary>
    public const string hub_library_critics = "hub_library_critics";
    /// <summary>
    /// No games match these filters.
    /// </summary>
    public const string hub_library_empty = "hub_library_empty";
    /// <summary>
    /// {$unlocked} of {$total} achievements
    /// </summary>
    public const string hub_library_achievements = "hub_library_achievements";
    /// <summary>
    /// Last played {$date}
    /// </summary>
    public const string hub_library_last_played = "hub_library_last_played";
    /// <summary>
    /// You have no lists yet.
    /// </summary>
    public const string hub_lists_none = "hub_lists_none";
    /// <summary>
    /// No games in this list match these filters.
    /// </summary>
    public const string hub_lists_empty = "hub_lists_empty";
    /// <summary>
    /// Latest unlocks
    /// </summary>
    public const string hub_achievements_latest = "hub_achievements_latest";
    /// <summary>
    /// By game
    /// </summary>
    public const string hub_achievements_by_game = "hub_achievements_by_game";
    /// <summary>
    /// By rarity
    /// </summary>
    public const string hub_achievements_by_rarity = "hub_achievements_by_rarity";
    /// <summary>
    /// By month
    /// </summary>
    public const string hub_achievements_by_month = "hub_achievements_by_month";
    /// <summary>
    /// Rarest
    /// </summary>
    public const string hub_achievements_showcase = "hub_achievements_showcase";
    /// <summary>
    /// Achievement completion
    /// </summary>
    public const string hub_achievements_completion = "hub_achievements_completion";
    /// <summary>
    /// Ultra rare unlocked
    /// </summary>
    public const string hub_achievements_ultra_rare = "hub_achievements_ultra_rare";
    /// <summary>
    /// Rarest: {$name}
    /// </summary>
    public const string hub_achievements_rarest = "hub_achievements_rarest";
    /// <summary>
    /// Playtime by month
    /// </summary>
    public const string hub_stats_by_month = "hub_stats_by_month";
    /// <summary>
    /// Themes
    /// </summary>
    public const string hub_stats_themes = "hub_stats_themes";
    /// <summary>
    /// Developers and publishers
    /// </summary>
    public const string hub_stats_companies = "hub_stats_companies";
    /// <summary>
    /// Franchises
    /// </summary>
    public const string hub_stats_franchises = "hub_stats_franchises";
    /// <summary>
    /// Game modes
    /// </summary>
    public const string hub_stats_modes = "hub_stats_modes";
    /// <summary>
    /// Perspectives
    /// </summary>
    public const string hub_stats_perspectives = "hub_stats_perspectives";
    /// <summary>
    /// Engines
    /// </summary>
    public const string hub_stats_engines = "hub_stats_engines";
    /// <summary>
    /// Games by release year
    /// </summary>
    public const string hub_stats_release_years = "hub_stats_release_years";
    /// <summary>
    /// Achievements by year
    /// </summary>
    public const string hub_stats_achievement_years = "hub_stats_achievement_years";
    /// <summary>
    /// Story completion
    /// </summary>
    public const string hub_stats_completion = "hub_stats_completion";
    /// <summary>
    /// Past halfway
    /// </summary>
    public const string hub_stats_halfway = "hub_stats_halfway";
    /// <summary>
    /// Beyond the story
    /// </summary>
    public const string hub_stats_overplayed = "hub_stats_overplayed";
    /// <summary>
    /// Almost done
    /// </summary>
    public const string hub_stats_almost_done = "hub_stats_almost_done";
    /// <summary>
    /// Longest streak (days)
    /// </summary>
    public const string hub_stats_longest_streak = "hub_stats_longest_streak";
    /// <summary>
    /// Average session
    /// </summary>
    public const string hub_stats_average_session = "hub_stats_average_session";
    /// <summary>
    /// Longest session
    /// </summary>
    public const string hub_stats_longest_session = "hub_stats_longest_session";
    /// <summary>
    /// Most played weekday
    /// </summary>
    public const string hub_stats_favorite_day = "hub_stats_favorite_day";
    /// <summary>
    /// First game added
    /// </summary>
    public const string hub_stats_oldest_game = "hub_stats_oldest_game";
    /// <summary>
    /// AI picks
    /// </summary>
    public const string hub_ai_picks_title = "hub_ai_picks_title";
    /// <summary>
    /// New games
    /// </summary>
    public const string hub_wrapped_new_games = "hub_wrapped_new_games";
    /// <summary>
    /// Your gaming personality
    /// </summary>
    public const string hub_wrapped_personality = "hub_wrapped_personality";
    /// <summary>
    /// Your year
    /// </summary>
    public const string hub_wrapped_story = "hub_wrapped_story";
    /// <summary>
    /// Friends
    /// </summary>
    public const string hub_social_friends = "hub_social_friends";
    /// <summary>
    /// Games your friends play
    /// </summary>
    public const string hub_social_discovery = "hub_social_discovery";
    /// <summary>
    /// Discord servers
    /// </summary>
    public const string hub_social_servers = "hub_social_servers";
    /// <summary>
    /// Discord connections
    /// </summary>
    public const string hub_social_accounts = "hub_social_accounts";
    /// <summary>
    /// {$time} on average
    /// </summary>
    public const string hub_social_average = "hub_social_average";
    /// <summary>
    /// {$count} games in common
    /// </summary>
    public const string hub_social_shared = "hub_social_shared";
    /// <summary>
    /// Nothing to show. Connect Steam under Account settings first.
    /// </summary>
    public const string hub_social_empty = "hub_social_empty";
    /// <summary>
    /// This is not available for your account. If you have not linked a Game Scrobbler account yet, do that in the plugin settings first.
    /// </summary>
    public const string hub_error_not_available = "hub_error_not_available";
    /// <summary>
    /// Could not copy, because another program is using the clipboard. Please try again.
    /// </summary>
    public const string hub_error_copy = "hub_error_copy";
    /// <summary>
    /// The file could not be downloaded. Please try again.
    /// </summary>
    public const string hub_error_download = "hub_error_download";
    /// <summary>
    /// The file could not be saved there. Choose another folder.
    /// </summary>
    public const string hub_error_save = "hub_error_save";
    /// <summary>
    /// Nothing was saved.
    /// </summary>
    public const string hub_nothing_saved = "hub_nothing_saved";
    /// <summary>
    /// Back
    /// </summary>
    public const string hub_back = "hub_back";
    /// <summary>
    /// Cancel
    /// </summary>
    public const string hub_cancel = "hub_cancel";
    /// <summary>
    /// Save
    /// </summary>
    public const string hub_save = "hub_save";
    /// <summary>
    /// Saved.
    /// </summary>
    public const string hub_saved = "hub_saved";
    /// <summary>
    /// Add
    /// </summary>
    public const string hub_add = "hub_add";
    /// <summary>
    /// Edit
    /// </summary>
    public const string hub_edit = "hub_edit";
    /// <summary>
    /// Create
    /// </summary>
    public const string hub_create = "hub_create";
    /// <summary>
    /// Delete
    /// </summary>
    public const string hub_delete = "hub_delete";
    /// <summary>
    /// Copy text
    /// </summary>
    public const string hub_copy = "hub_copy";
    /// <summary>
    /// Copied.
    /// </summary>
    public const string hub_copied = "hub_copied";
    /// <summary>
    /// Connect
    /// </summary>
    public const string hub_connect = "hub_connect";
    /// <summary>
    /// Opened in your browser. Select Refresh when you are done there.
    /// </summary>
    public const string hub_opened_browser = "hub_opened_browser";
    /// <summary>
    /// Move up
    /// </summary>
    public const string hub_move_up = "hub_move_up";
    /// <summary>
    /// Move down
    /// </summary>
    public const string hub_move_down = "hub_move_down";
    /// <summary>
    /// Not set
    /// </summary>
    public const string hub_none = "hub_none";
    /// <summary>
    /// On
    /// </summary>
    public const string hub_on = "hub_on";
    /// <summary>
    /// Off
    /// </summary>
    public const string hub_off = "hub_off";
    /// <summary>
    /// Turn on
    /// </summary>
    public const string hub_turn_on = "hub_turn_on";
    /// <summary>
    /// Turn off
    /// </summary>
    public const string hub_turn_off = "hub_turn_off";
    /// <summary>
    /// Since {$time}
    /// </summary>
    public const string hub_playing_since = "hub_playing_since";
    /// <summary>
    /// Your status and rating
    /// </summary>
    public const string hub_game_yours = "hub_game_yours";
    /// <summary>
    /// Your rating (1 to 10)
    /// </summary>
    public const string hub_game_rating = "hub_game_rating";
    /// <summary>
    /// Times played
    /// </summary>
    public const string hub_game_play_count = "hub_game_play_count";
    /// <summary>
    /// Main story
    /// </summary>
    public const string hub_game_main_story = "hub_game_main_story";
    /// <summary>
    /// Completionist
    /// </summary>
    public const string hub_game_completionist = "hub_game_completionist";
    /// <summary>
    /// Average player
    /// </summary>
    public const string hub_game_community = "hub_game_community";
    /// <summary>
    /// In this list
    /// </summary>
    public const string hub_game_in_list = "hub_game_in_list";
    /// <summary>
    /// Open game page
    /// </summary>
    public const string hub_game_public_page = "hub_game_public_page";
    /// <summary>
    /// Deals
    /// </summary>
    public const string hub_deals = "hub_deals";
    /// <summary>
    /// There are no deals for games in your library right now.
    /// </summary>
    public const string hub_deals_none = "hub_deals_none";
    /// <summary>
    /// Regular price {$price}
    /// </summary>
    public const string hub_deals_regular = "hub_deals_regular";
    /// <summary>
    /// Lowest price so far
    /// </summary>
    public const string hub_deals_best = "hub_deals_best";
    /// <summary>
    /// Open store
    /// </summary>
    public const string hub_deals_open = "hub_deals_open";
    /// <summary>
    /// Group by
    /// </summary>
    public const string hub_universe_group = "hub_universe_group";
    /// <summary>
    /// Genres
    /// </summary>
    public const string hub_universe_genres = "hub_universe_genres";
    /// <summary>
    /// Libraries
    /// </summary>
    public const string hub_universe_libraries = "hub_universe_libraries";
    /// <summary>
    /// Released on
    /// </summary>
    public const string hub_universe_devices = "hub_universe_devices";
    /// <summary>
    /// These groups are made from the games you have played. Genres and Libraries also show the games you have not played yet.
    /// </summary>
    public const string hub_universe_unplayed = "hub_universe_unplayed";
    /// <summary>
    /// Games by playtime
    /// </summary>
    public const string hub_stats_playtime_spread = "hub_stats_playtime_spread";
    /// <summary>
    /// Backlog
    /// </summary>
    public const string hub_stats_backlog = "hub_stats_backlog";
    /// <summary>
    /// Playtime by release year
    /// </summary>
    public const string hub_stats_release_playtime = "hub_stats_release_playtime";
    /// <summary>
    /// Under {$time}
    /// </summary>
    public const string hub_bucket_under = "hub_bucket_under";
    /// <summary>
    /// Over {$time}
    /// </summary>
    public const string hub_bucket_over = "hub_bucket_over";
    /// <summary>
    /// {$from} to {$to}
    /// </summary>
    public const string hub_bucket_range = "hub_bucket_range";
    /// <summary>
    /// Saved conversations
    /// </summary>
    public const string hub_chat_history = "hub_chat_history";
    /// <summary>
    /// Current conversation
    /// </summary>
    public const string hub_chat_current = "hub_chat_current";
    /// <summary>
    /// More questions
    /// </summary>
    public const string hub_chat_more = "hub_chat_more";
    /// <summary>
    /// What kind of gamer am I?
    /// </summary>
    public const string hub_chat_prompt_kind = "hub_chat_prompt_kind";
    /// <summary>
    /// Describe my gaming personality in 3 words
    /// </summary>
    public const string hub_chat_prompt_three_words = "hub_chat_prompt_three_words";
    /// <summary>
    /// What does my library say about me?
    /// </summary>
    public const string hub_chat_prompt_about_me = "hub_chat_prompt_about_me";
    /// <summary>
    /// What is the most impressive thing in my library?
    /// </summary>
    public const string hub_chat_prompt_impressive = "hub_chat_prompt_impressive";
    /// <summary>
    /// Which of my achievements are rarest?
    /// </summary>
    public const string hub_chat_prompt_rarest = "hub_chat_prompt_rarest";
    /// <summary>
    /// Write a brag-worthy summary of my gaming stats
    /// </summary>
    public const string hub_chat_prompt_brag = "hub_chat_prompt_brag";
    /// <summary>
    /// What genre do I play most?
    /// </summary>
    public const string hub_chat_prompt_genre = "hub_chat_prompt_genre";
    /// <summary>
    /// What are my top 5 most-played games?
    /// </summary>
    public const string hub_chat_prompt_top_games = "hub_chat_prompt_top_games";
    /// <summary>
    /// How many hours have I sunk into my top genre?
    /// </summary>
    public const string hub_chat_prompt_genre_hours = "hub_chat_prompt_genre_hours";
    /// <summary>
    /// Recommend something I might have overlooked
    /// </summary>
    public const string hub_chat_prompt_overlooked = "hub_chat_prompt_overlooked";
    /// <summary>
    /// What games should I play next from my library?
    /// </summary>
    public const string hub_chat_prompt_next = "hub_chat_prompt_next";
    /// <summary>
    /// Suggest games I don't own that match my taste
    /// </summary>
    public const string hub_chat_prompt_not_owned = "hub_chat_prompt_not_owned";
    /// <summary>
    /// What patterns do you see in my gaming habits?
    /// </summary>
    public const string hub_chat_prompt_patterns = "hub_chat_prompt_patterns";
    /// <summary>
    /// Do I tend to finish games or abandon them?
    /// </summary>
    public const string hub_chat_prompt_finish_or_not = "hub_chat_prompt_finish_or_not";
    /// <summary>
    /// Am I a casual or hardcore gamer based on my data?
    /// </summary>
    public const string hub_chat_prompt_casual = "hub_chat_prompt_casual";
    /// <summary>
    /// Which games have I played the most recently?
    /// </summary>
    public const string hub_chat_prompt_recent = "hub_chat_prompt_recent";
    /// <summary>
    /// What era of games dominates my library?
    /// </summary>
    public const string hub_chat_prompt_era = "hub_chat_prompt_era";
    /// <summary>
    /// Which games should I finally finish?
    /// </summary>
    public const string hub_chat_prompt_should_finish = "hub_chat_prompt_should_finish";
    /// <summary>
    /// What hidden gems are buried in my library?
    /// </summary>
    public const string hub_chat_prompt_hidden_gems = "hub_chat_prompt_hidden_gems";
    /// <summary>
    /// Give me an honest review of my gaming habits
    /// </summary>
    public const string hub_chat_prompt_review = "hub_chat_prompt_review";
    /// <summary>
    /// There are no saved conversations.
    /// </summary>
    public const string hub_chat_none = "hub_chat_none";
    /// <summary>
    /// Delete the conversation "{$title}"? This cannot be undone.
    /// </summary>
    public const string hub_chat_delete_confirm = "hub_chat_delete_confirm";
    /// <summary>
    /// One-time consent for the AI features
    /// </summary>
    public const string hub_consent_title = "hub_consent_title";
    /// <summary>
    /// What we share with the AI:
    /// </summary>
    public const string hub_consent_shared = "hub_consent_shared";
    /// <summary>
    /// Game names, playtime, genres, and other library metadata
    /// </summary>
    public const string hub_consent_shared_library = "hub_consent_shared_library";
    /// <summary>
    /// Achievement data (if available)
    /// </summary>
    public const string hub_consent_shared_achievements = "hub_consent_shared_achievements";
    /// <summary>
    /// Your display name, but not your email address or account IDs
    /// </summary>
    public const string hub_consent_shared_name = "hub_consent_shared_name";
    /// <summary>
    /// Your gaming data is sent to OpenAI through Vercel's AI gateway to generate your result. We store results and chats on our servers until they are replaced or deleted. We never sell your data, and we do not use it to train AI models. You can revoke consent at any time in your settings. This does not delete existing AI data. In Chat you can permanently delete saved chats. To permanently delete all your AI data, use "Delete My Data" in your settings; this also deletes your account and gaming data.
    /// </summary>
    public const string hub_consent_privacy = "hub_consent_privacy";
    /// <summary>
    /// This is a one-time consent. All AI features will be unlocked.
    /// </summary>
    public const string hub_consent_scope = "hub_consent_scope";
    /// <summary>
    /// I agree, unlock AI features
    /// </summary>
    public const string hub_consent_agree = "hub_consent_agree";
    /// <summary>
    /// You have agreed to the AI terms below.
    /// </summary>
    public const string hub_consent_given = "hub_consent_given";
    /// <summary>
    /// You have not agreed to the AI terms below, so the AI features are locked.
    /// </summary>
    public const string hub_consent_not_given = "hub_consent_not_given";
    /// <summary>
    /// Withdraw consent
    /// </summary>
    public const string hub_consent_withdraw = "hub_consent_withdraw";
    /// <summary>
    /// Withdraw your consent? The AI features are locked until you agree again. Existing AI texts and chats are kept.
    /// </summary>
    public const string hub_consent_withdraw_confirm = "hub_consent_withdraw_confirm";
    /// <summary>
    /// Create public link
    /// </summary>
    public const string hub_share_create = "hub_share_create";
    /// <summary>
    /// Create a public link? Anyone who has it can see this Wrapped until you stop sharing it.
    /// </summary>
    public const string hub_share_create_confirm = "hub_share_create_confirm";
    /// <summary>
    /// Copy link
    /// </summary>
    public const string hub_share_copy = "hub_share_copy";
    /// <summary>
    /// Open in browser
    /// </summary>
    public const string hub_share_open = "hub_share_open";
    /// <summary>
    /// Show my name
    /// </summary>
    public const string hub_share_show_name = "hub_share_show_name";
    /// <summary>
    /// Hide my name
    /// </summary>
    public const string hub_share_hide_name = "hub_share_hide_name";
    /// <summary>
    /// Stop sharing
    /// </summary>
    public const string hub_share_stop = "hub_share_stop";
    /// <summary>
    /// Stop sharing? The public link stops working.
    /// </summary>
    public const string hub_share_stop_confirm = "hub_share_stop_confirm";
    /// <summary>
    /// Save image
    /// </summary>
    public const string hub_share_save_card = "hub_share_save_card";
    /// <summary>
    /// New list
    /// </summary>
    public const string hub_lists_new = "hub_lists_new";
    /// <summary>
    /// Edit list
    /// </summary>
    public const string hub_lists_edit = "hub_lists_edit";
    /// <summary>
    /// Description
    /// </summary>
    public const string hub_lists_description = "hub_lists_description";
    /// <summary>
    /// Enter a name first.
    /// </summary>
    public const string hub_lists_name_missing = "hub_lists_name_missing";
    /// <summary>
    /// Delete the list "{$name}"? This cannot be undone.
    /// </summary>
    public const string hub_lists_delete_confirm = "hub_lists_delete_confirm";
    /// <summary>
    /// Add a game
    /// </summary>
    public const string hub_lists_add_game = "hub_lists_add_game";
    /// <summary>
    /// Added {$title}.
    /// </summary>
    public const string hub_lists_added = "hub_lists_added";
    /// <summary>
    /// Search for a game to add it to this list.
    /// </summary>
    public const string hub_lists_search_hint = "hub_lists_search_hint";
    /// <summary>
    /// No games found.
    /// </summary>
    public const string hub_lists_not_found = "hub_lists_not_found";
    /// <summary>
    /// Note
    /// </summary>
    public const string hub_lists_note = "hub_lists_note";
    /// <summary>
    /// Choose how you finished this game. It then leaves the list.
    /// </summary>
    public const string hub_lists_finish_hint = "hub_lists_finish_hint";
    /// <summary>
    /// Import
    /// </summary>
    public const string hub_import = "hub_import";
    /// <summary>
    /// Wishlists of your connected accounts
    /// </summary>
    public const string hub_import_wishlists = "hub_import_wishlists";
    /// <summary>
    /// {$platform} wishlist
    /// </summary>
    public const string hub_import_wishlist = "hub_import_wishlist";
    /// <summary>
    /// No Steam or GOG account is connected.
    /// </summary>
    public const string hub_import_no_accounts = "hub_import_no_accounts";
    /// <summary>
    /// Import a file
    /// </summary>
    public const string hub_import_file = "hub_import_file";
    /// <summary>
    /// Exported from
    /// </summary>
    public const string hub_import_format = "hub_import_format";
    /// <summary>
    /// Other (CSV or JSON)
    /// </summary>
    public const string hub_import_generic = "hub_import_generic";
    /// <summary>
    /// Choose file
    /// </summary>
    public const string hub_import_choose = "hub_import_choose";
    /// <summary>
    /// No file was chosen.
    /// </summary>
    public const string hub_import_no_file = "hub_import_no_file";
    /// <summary>
    /// The file is empty or larger than 1 MB.
    /// </summary>
    public const string hub_import_too_large = "hub_import_too_large";
    /// <summary>
    /// The file could not be read.
    /// </summary>
    public const string hub_import_unreadable = "hub_import_unreadable";
    /// <summary>
    /// Preview import
    /// </summary>
    public const string hub_import_preview = "hub_import_preview";
    /// <summary>
    /// Import these games
    /// </summary>
    public const string hub_import_apply = "hub_import_apply";
    /// <summary>
    /// Nothing has been changed yet. Only games that were found are added.
    /// </summary>
    public const string hub_import_apply_hint = "hub_import_apply_hint";
    /// <summary>
    /// {$matched} of {$total} games found
    /// </summary>
    public const string hub_import_matched = "hub_import_matched";
    /// <summary>
    /// Found
    /// </summary>
    public const string hub_import_found = "hub_import_found";
    /// <summary>
    /// Not found
    /// </summary>
    public const string hub_import_not_found = "hub_import_not_found";
    /// <summary>
    /// New games
    /// </summary>
    public const string hub_import_new = "hub_import_new";
    /// <summary>
    /// Already in the list
    /// </summary>
    public const string hub_import_present = "hub_import_present";
    /// <summary>
    /// User name
    /// </summary>
    public const string hub_import_username = "hub_import_username";
    /// <summary>
    /// Web API key
    /// </summary>
    public const string hub_import_key = "hub_import_key";
    /// <summary>
    /// Disconnect
    /// </summary>
    public const string hub_disconnect = "hub_disconnect";
    /// <summary>
    /// Disconnect {$name}? Data that was already synced is kept.
    /// </summary>
    public const string hub_disconnect_confirm = "hub_disconnect_confirm";
    /// <summary>
    /// Disconnect and delete data
    /// </summary>
    public const string hub_disconnect_delete = "hub_disconnect_delete";
    /// <summary>
    /// Disconnect {$name} and delete everything synced from it? This cannot be undone.
    /// </summary>
    public const string hub_disconnect_delete_confirm = "hub_disconnect_delete_confirm";
    /// <summary>
    /// Refresh friends
    /// </summary>
    public const string hub_social_refresh = "hub_social_refresh";
    /// <summary>
    /// Co-op planner
    /// </summary>
    public const string hub_social_coop = "hub_social_coop";
    /// <summary>
    /// Games in common
    /// </summary>
    public const string hub_social_both = "hub_social_both";
    /// <summary>
    /// You: {$time}
    /// </summary>
    public const string hub_social_your_time = "hub_social_your_time";
    /// <summary>
    /// Add 2 to {$max} friends to see games that all of you own.
    /// </summary>
    public const string hub_coop_hint = "hub_coop_hint";
    /// <summary>
    /// You can select up to {$max} friends.
    /// </summary>
    public const string hub_coop_full = "hub_coop_full";
    /// <summary>
    /// Games for {$count} players
    /// </summary>
    public const string hub_coop_games = "hub_coop_games";
    /// <summary>
    /// No multiplayer games in common were found.
    /// </summary>
    public const string hub_coop_none = "hub_coop_none";
    /// <summary>
    /// Online co-op
    /// </summary>
    public const string hub_coop_online = "hub_coop_online";
    /// <summary>
    /// Up to {$count} players
    /// </summary>
    public const string hub_coop_players = "hub_coop_players";
    /// <summary>
    /// Fits your group
    /// </summary>
    public const string hub_coop_fits = "hub_coop_fits";
    /// <summary>
    /// Selected
    /// </summary>
    public const string hub_coop_selected = "hub_coop_selected";
    /// <summary>
    /// Connected accounts
    /// </summary>
    public const string hub_account_connected = "hub_account_connected";
    /// <summary>
    /// Public page
    /// </summary>
    public const string hub_account_public_page = "hub_account_public_page";
    /// <summary>
    /// Now playing
    /// </summary>
    public const string hub_account_now_playing = "hub_account_now_playing";
    /// <summary>
    /// AI features
    /// </summary>
    public const string hub_account_ai = "hub_account_ai";
    /// <summary>
    /// Your data
    /// </summary>
    public const string hub_account_data = "hub_account_data";
    /// <summary>
    /// No accounts are connected.
    /// </summary>
    public const string hub_account_none = "hub_account_none";
    /// <summary>
    /// Connect more
    /// </summary>
    public const string hub_account_more = "hub_account_more";
    /// <summary>
    /// There is nothing else to connect.
    /// </summary>
    public const string hub_account_all_connected = "hub_account_all_connected";
    /// <summary>
    /// You sign in to a platform on its own website, so Connect opens Game Scrobbler in your browser.
    /// </summary>
    public const string hub_account_connect_hint = "hub_account_connect_hint";
    /// <summary>
    /// Last sync failed
    /// </summary>
    public const string hub_account_error = "hub_account_error";
    /// <summary>
    /// Synced {$time}
    /// </summary>
    public const string hub_account_synced = "hub_account_synced";
    /// <summary>
    /// Sync now
    /// </summary>
    public const string hub_account_sync = "hub_account_sync";
    /// <summary>
    /// Name shown for this account
    /// </summary>
    public const string hub_account_label = "hub_account_label";
    /// <summary>
    /// Who can see it
    /// </summary>
    public const string hub_account_privacy = "hub_account_privacy";
    /// <summary>
    /// This is your main account, so it cannot be disconnected.
    /// </summary>
    public const string hub_account_primary = "hub_account_primary";
    /// <summary>
    /// Everyone
    /// </summary>
    public const string hub_privacy_public = "hub_privacy_public";
    /// <summary>
    /// Friends only
    /// </summary>
    public const string hub_privacy_friends = "hub_privacy_friends";
    /// <summary>
    /// Only me
    /// </summary>
    public const string hub_privacy_private = "hub_privacy_private";
    /// <summary>
    /// Your page address
    /// </summary>
    public const string hub_profile_handle_title = "hub_profile_handle_title";
    /// <summary>
    /// Handle (gamescrobbler.com/@handle)
    /// </summary>
    public const string hub_profile_handle = "hub_profile_handle";
    /// <summary>
    /// Change your handle? Links to @{$handle} stop working.
    /// </summary>
    public const string hub_profile_change_confirm = "hub_profile_change_confirm";
    /// <summary>
    /// Give up handle
    /// </summary>
    public const string hub_profile_release = "hub_profile_release";
    /// <summary>
    /// Give up @{$handle}? Links to it stop working, and someone else can take it later.
    /// </summary>
    public const string hub_profile_release_confirm = "hub_profile_release_confirm";
    /// <summary>
    /// This handle is taken.
    /// </summary>
    public const string hub_profile_taken = "hub_profile_taken";
    /// <summary>
    /// A handle needs {$min} to {$max} characters.
    /// </summary>
    public const string hub_profile_length = "hub_profile_length";
    /// <summary>
    /// This handle cannot be used. Try letters and numbers only.
    /// </summary>
    public const string hub_profile_invalid = "hub_profile_invalid";
    /// <summary>
    /// Your public page is off. It can only be turned on from the website.
    /// </summary>
    public const string hub_profile_off = "hub_profile_off";
    /// <summary>
    /// Open website settings
    /// </summary>
    public const string hub_profile_turn_on = "hub_profile_turn_on";
    /// <summary>
    /// What your public page shows
    /// </summary>
    public const string hub_profile_sections = "hub_profile_sections";
    /// <summary>
    /// Appear in search engines
    /// </summary>
    public const string hub_profile_indexing = "hub_profile_indexing";
    /// <summary>
    /// Share what I am playing
    /// </summary>
    public const string hub_playing_share = "hub_playing_share";
    /// <summary>
    /// Anyone with the link can see the game you are playing.
    /// </summary>
    public const string hub_playing_share_hint = "hub_playing_share_hint";
    /// <summary>
    /// Copy image link
    /// </summary>
    public const string hub_playing_copy_image = "hub_playing_copy_image";
    /// <summary>
    /// Copy Markdown
    /// </summary>
    public const string hub_playing_copy_markdown = "hub_playing_copy_markdown";
    /// <summary>
    /// Replace link
    /// </summary>
    public const string hub_playing_rotate = "hub_playing_rotate";
    /// <summary>
    /// Replace the link? Everywhere you used the old one, it stops working.
    /// </summary>
    public const string hub_playing_rotate_confirm = "hub_playing_rotate_confirm";
    /// <summary>
    /// Wishlist history
    /// </summary>
    public const string hub_data_wishlist = "hub_data_wishlist";
    /// <summary>
    /// Keeps a record of when games were added to and removed from your wishlist.
    /// </summary>
    public const string hub_data_wishlist_hint = "hub_data_wishlist_hint";
    /// <summary>
    /// Export
    /// </summary>
    public const string hub_data_export = "hub_data_export";
    /// <summary>
    /// Save a copy of your Game Scrobbler data as a JSON file.
    /// </summary>
    public const string hub_data_export_hint = "hub_data_export_hint";
    /// <summary>
    /// Save my data
    /// </summary>
    public const string hub_data_export_save = "hub_data_export_save";
    /// <summary>
    /// To delete your data, use Delete My Data in the plugin settings.
    /// </summary>
    public const string hub_data_delete_hint = "hub_data_delete_hint";
    /// <summary>
    /// Count by
    /// </summary>
    public const string hub_filter_measure = "hub_filter_measure";
    /// <summary>
    /// Month
    /// </summary>
    public const string hub_filter_month = "hub_filter_month";
    /// <summary>
    /// Calendar
    /// </summary>
    public const string hub_layout_calendar = "hub_layout_calendar";
    /// <summary>
    /// + {$count} more
    /// </summary>
    public const string hub_more = "hub_more";
    /// <summary>
    /// Show more
    /// </summary>
    public const string hub_show_more = "hub_show_more";
    /// <summary>
    /// Show all {$count}
    /// </summary>
    public const string hub_table_all = "hub_table_all";
    /// <summary>
    /// Other
    /// </summary>
    public const string hub_other = "hub_other";
    /// <summary>
    /// {$count} games
    /// </summary>
    public const string hub_games_count = "hub_games_count";
    /// <summary>
    /// Any
    /// </summary>
    public const string hub_any_time = "hub_any_time";
    /// <summary>
    /// Just now
    /// </summary>
    public const string hub_ago_now = "hub_ago_now";
    /// <summary>
    /// {$count} min ago
    /// </summary>
    public const string hub_ago_minutes = "hub_ago_minutes";
    /// <summary>
    /// {$count} h ago
    /// </summary>
    public const string hub_ago_hours = "hub_ago_hours";
    /// <summary>
    /// Today
    /// </summary>
    public const string hub_ago_today = "hub_ago_today";
    /// <summary>
    /// Yesterday
    /// </summary>
    public const string hub_ago_yesterday = "hub_ago_yesterday";
    /// <summary>
    /// {$count} days ago
    /// </summary>
    public const string hub_ago_days = "hub_ago_days";
    /// <summary>
    /// Today, {$date}
    /// </summary>
    public const string hub_day_today = "hub_day_today";
    /// <summary>
    /// Yesterday, {$date}
    /// </summary>
    public const string hub_day_yesterday = "hub_day_yesterday";
    /// <summary>
    /// This was changed on another device in the meantime. Select Refresh, then try again.
    /// </summary>
    public const string hub_error_changed_elsewhere = "hub_error_changed_elsewhere";
    /// <summary>
    /// Play queue
    /// </summary>
    public const string hub_queue = "hub_queue";
    /// <summary>
    /// Your queue is empty. Add games from their page or menu.
    /// </summary>
    public const string hub_queue_empty = "hub_queue_empty";
    /// <summary>
    /// Add to queue
    /// </summary>
    public const string hub_queue_add = "hub_queue_add";
    /// <summary>
    /// Remove from queue
    /// </summary>
    public const string hub_queue_remove = "hub_queue_remove";
    /// <summary>
    /// The queue holds up to {$max} games.
    /// </summary>
    public const string hub_queue_full = "hub_queue_full";
    /// <summary>
    /// Added {$title} to your queue.
    /// </summary>
    public const string hub_queue_added = "hub_queue_added";
    /// <summary>
    /// What to play tonight
    /// </summary>
    public const string hub_tonight = "hub_tonight";
    /// <summary>
    /// Suggestions from your own library that fit your time and mood.
    /// </summary>
    public const string hub_tonight_hint = "hub_tonight_hint";
    /// <summary>
    /// Customize
    /// </summary>
    public const string hub_home_customize = "hub_home_customize";
    /// <summary>
    /// Choose what this page shows. This also applies to the website.
    /// </summary>
    public const string hub_home_customize_hint = "hub_home_customize_hint";
    /// <summary>
    /// Continue playing
    /// </summary>
    public const string hub_home_continue = "hub_home_continue";
    /// <summary>
    /// Your year of play
    /// </summary>
    public const string hub_home_activity = "hub_home_activity";
    /// <summary>
    /// Genres and platforms
    /// </summary>
    public const string hub_home_breakdowns = "hub_home_breakdowns";
    /// <summary>
    /// Fun facts
    /// </summary>
    public const string hub_home_facts = "hub_home_facts";
    /// <summary>
    /// Your library is empty
    /// </summary>
    public const string hub_library_none_title = "hub_library_none_title";
    /// <summary>
    /// Select Sync library above, or connect a platform under Account settings.
    /// </summary>
    public const string hub_library_none = "hub_library_none";
    /// <summary>
    /// The Completionist
    /// </summary>
    public const string hub_persona_completionist = "hub_persona_completionist";
    /// <summary>
    /// You don't just play games, you conquer them.
    /// </summary>
    public const string hub_persona_completionist_text = "hub_persona_completionist_text";
    /// <summary>
    /// The Explorer
    /// </summary>
    public const string hub_persona_explorer = "hub_persona_explorer";
    /// <summary>
    /// Every genre is an invitation. Your library knows no boundaries.
    /// </summary>
    public const string hub_persona_explorer_text = "hub_persona_explorer_text";
    /// <summary>
    /// The Specialist
    /// </summary>
    public const string hub_persona_specialist = "hub_persona_specialist";
    /// <summary>
    /// Few games, deep mastery. Quality over quantity, always.
    /// </summary>
    public const string hub_persona_specialist_text = "hub_persona_specialist_text";
    /// <summary>
    /// The Dedicated
    /// </summary>
    public const string hub_persona_dedicated = "hub_persona_dedicated";
    /// <summary>
    /// Gaming isn't a hobby, it's a lifestyle. Always online.
    /// </summary>
    public const string hub_persona_dedicated_text = "hub_persona_dedicated_text";
    /// <summary>
    /// The Collector
    /// </summary>
    public const string hub_persona_collector = "hub_persona_collector";
    /// <summary>
    /// Your backlog is legendary. So many games, so little time.
    /// </summary>
    public const string hub_persona_collector_text = "hub_persona_collector_text";
    /// <summary>
    /// The Loyalist
    /// </summary>
    public const string hub_persona_loyalist = "hub_persona_loyalist";
    /// <summary>
    /// You know what you like and you stick to it.
    /// </summary>
    public const string hub_persona_loyalist_text = "hub_persona_loyalist_text";
    /// <summary>
    /// The Gamer
    /// </summary>
    public const string hub_persona_gamer = "hub_persona_gamer";
    /// <summary>
    /// A well-rounded player with diverse tastes.
    /// </summary>
    public const string hub_persona_gamer_text = "hub_persona_gamer_text";
    /// <summary>
    /// You have spent {$time} in {$genre} games.
    /// </summary>
    public const string hub_insight_genre = "hub_insight_genre";
    /// <summary>
    /// You have played {$time} across {$count} games.
    /// </summary>
    public const string hub_insight_total = "hub_insight_total";
    /// <summary>
    /// Your average session lasts {$time}.
    /// </summary>
    public const string hub_insight_session = "hub_insight_session";
    /// <summary>
    /// You are on a {$count}-day streak. Keep it going.
    /// </summary>
    public const string hub_insight_streak = "hub_insight_streak";
    /// <summary>
    /// {$count} played
    /// </summary>
    public const string hub_tile_played = "hub_tile_played";
    /// <summary>
    /// Best: {$count}
    /// </summary>
    public const string hub_tile_best = "hub_tile_best";
    /// <summary>
    /// Of {$total}
    /// </summary>
    public const string hub_tile_of = "hub_tile_of";
    /// <summary>
    /// {$count} ultra rare
    /// </summary>
    public const string hub_tile_ultra_rare = "hub_tile_ultra_rare";
    /// <summary>
    /// Backlog
    /// </summary>
    public const string hub_tile_backlog = "hub_tile_backlog";
    /// <summary>
    /// To finish the main stories
    /// </summary>
    public const string hub_tile_backlog_note = "hub_tile_backlog_note";
    /// <summary>
    /// Top genre
    /// </summary>
    public const string hub_tile_genre = "hub_tile_genre";
    /// <summary>
    /// Top franchise
    /// </summary>
    public const string hub_tile_franchise = "hub_tile_franchise";
    /// <summary>
    /// {$percent} of your playtime
    /// </summary>
    public const string hub_share_of_playtime = "hub_share_of_playtime";
    /// <summary>
    /// Library explored
    /// </summary>
    public const string hub_fact_depth = "hub_fact_depth";
    /// <summary>
    /// You have played {$played} of {$total} games
    /// </summary>
    public const string hub_fact_depth_text = "hub_fact_depth_text";
    /// <summary>
    /// What {$time} could have been
    /// </summary>
    public const string hub_convert_title = "hub_convert_title";
    /// <summary>
    /// Soccer matches
    /// </summary>
    public const string hub_convert_matches = "hub_convert_matches";
    /// <summary>
    /// Feature films
    /// </summary>
    public const string hub_convert_films = "hub_convert_films";
    /// <summary>
    /// Marathons
    /// </summary>
    public const string hub_convert_marathons = "hub_convert_marathons";
    /// <summary>
    /// Long-haul flights
    /// </summary>
    public const string hub_convert_flights = "hub_convert_flights";
    /// <summary>
    /// Trips to the Moon
    /// </summary>
    public const string hub_convert_moon = "hub_convert_moon";
    /// <summary>
    /// Non-stop years
    /// </summary>
    public const string hub_convert_years = "hub_convert_years";
    /// <summary>
    /// Playtime by day
    /// </summary>
    public const string hub_stats_by_day = "hub_stats_by_day";
    /// <summary>
    /// Overview
    /// </summary>
    public const string hub_stats_overview = "hub_stats_overview";
    /// <summary>
    /// Charts
    /// </summary>
    public const string hub_stats_charts = "hub_stats_charts";
    /// <summary>
    /// Tables
    /// </summary>
    public const string hub_stats_tables = "hub_stats_tables";
    /// <summary>
    /// This period
    /// </summary>
    public const string hub_stats_this_year = "hub_stats_this_year";
    /// <summary>
    /// A year earlier
    /// </summary>
    public const string hub_stats_year_before = "hub_stats_year_before";
    /// <summary>
    /// Playtime by genre
    /// </summary>
    public const string hub_stats_genre_share = "hub_stats_genre_share";
    /// <summary>
    /// Sessions by length
    /// </summary>
    public const string hub_stats_session_lengths = "hub_stats_session_lengths";
    /// <summary>
    /// Achievement completion by game
    /// </summary>
    public const string hub_stats_completion_rates = "hub_stats_completion_rates";
    /// <summary>
    /// Achievements over time
    /// </summary>
    public const string hub_stats_achievement_progress = "hub_stats_achievement_progress";
    /// <summary>
    /// Achievements by rarity and age
    /// </summary>
    public const string hub_stats_achievement_rarity = "hub_stats_achievement_rarity";
    /// <summary>
    /// {$count} achievements that about {$percent} of players have
    /// </summary>
    public const string hub_stats_rarity_point = "hub_stats_rarity_point";
    /// <summary>
    /// Players who have it
    /// </summary>
    public const string hub_stats_rarity_axis = "hub_stats_rarity_axis";
    /// <summary>
    /// More recent
    /// </summary>
    public const string hub_stats_recency_axis = "hub_stats_recency_axis";
    /// <summary>
    /// Charts appear once there are play sessions in this period.
    /// </summary>
    public const string hub_stats_charts_hint = "hub_stats_charts_hint";
    /// <summary>
    /// No play sessions in this period.
    /// </summary>
    public const string hub_stats_no_sessions = "hub_stats_no_sessions";
    /// <summary>
    /// Game
    /// </summary>
    public const string hub_column_game = "hub_column_game";
    /// <summary>
    /// Share
    /// </summary>
    public const string hub_column_share = "hub_column_share";
    /// <summary>
    /// Of library
    /// </summary>
    public const string hub_column_of_games = "hub_column_of_games";
    /// <summary>
    /// {$count} games added
    /// </summary>
    public const string hub_event_games_added = "hub_event_games_added";
    /// <summary>
    /// {$count} sessions
    /// </summary>
    public const string hub_event_sessions = "hub_event_sessions";
    /// <summary>
    /// Between {$from} and {$to}
    /// </summary>
    public const string hub_event_between = "hub_event_between";
    /// <summary>
    /// You
    /// </summary>
    public const string hub_universe_you = "hub_universe_you";
    /// <summary>
    /// Not played yet
    /// </summary>
    public const string hub_universe_not_played = "hub_universe_not_played";
    /// <summary>
    /// Drag to turn or move. Use the wheel to zoom. Select a circle for more.
    /// </summary>
    public const string hub_universe_help = "hub_universe_help";
    /// <summary>
    /// Find a group or game
    /// </summary>
    public const string hub_universe_search = "hub_universe_search";
    /// <summary>
    /// Nothing in the map matches. Show more games to find others.
    /// </summary>
    public const string hub_universe_not_found = "hub_universe_not_found";
    /// <summary>
    /// Zoom in
    /// </summary>
    public const string hub_universe_zoom_in = "hub_universe_zoom_in";
    /// <summary>
    /// Zoom out
    /// </summary>
    public const string hub_universe_zoom_out = "hub_universe_zoom_out";
    /// <summary>
    /// Reset the view
    /// </summary>
    public const string hub_universe_reset = "hub_universe_reset";
    /// <summary>
    /// 3D
    /// </summary>
    public const string hub_universe_space = "hub_universe_space";
    /// <summary>
    /// Flat
    /// </summary>
    public const string hub_universe_flat = "hub_universe_flat";
    /// <summary>
    /// Mind map
    /// </summary>
    public const string hub_universe_mind_map = "hub_universe_mind_map";
    /// <summary>
    /// Display
    /// </summary>
    public const string hub_universe_display = "hub_universe_display";
    /// <summary>
    /// Most played games
    /// </summary>
    public const string hub_universe_game_count = "hub_universe_game_count";
    /// <summary>
    /// Games per group, at least
    /// </summary>
    public const string hub_universe_min_group = "hub_universe_min_group";
    /// <summary>
    /// Size of games
    /// </summary>
    public const string hub_universe_game_size = "hub_universe_game_size";
    /// <summary>
    /// Game covers
    /// </summary>
    public const string hub_universe_covers = "hub_universe_covers";
    /// <summary>
    /// Names
    /// </summary>
    public const string hub_universe_names = "hub_universe_names";
    /// <summary>
    /// Groups
    /// </summary>
    public const string hub_universe_show_groups = "hub_universe_show_groups";
    /// <summary>
    /// Size by playtime
    /// </summary>
    public const string hub_universe_by_playtime = "hub_universe_by_playtime";
    /// <summary>
    /// Turn slowly
    /// </summary>
    public const string hub_universe_rotate = "hub_universe_rotate";
    /// <summary>
    /// {$shown} of {$total} games
    /// </summary>
    public const string hub_universe_shown = "hub_universe_shown";
    /// <summary>
    /// Less: {$name}
    /// </summary>
    public const string hub_universe_less = "hub_universe_less";
    /// <summary>
    /// More: {$name}
    /// </summary>
    public const string hub_universe_more = "hub_universe_more";
    /// <summary>
    /// View games
    /// </summary>
    public const string hub_universe_view_games = "hub_universe_view_games";
    /// <summary>
    /// Close
    /// </summary>
    public const string hub_universe_clear = "hub_universe_clear";
    /// <summary>
    /// All groups
    /// </summary>
    public const string hub_universe_all_groups = "hub_universe_all_groups";
    /// <summary>
    /// Fresh out of the box: you play what just came out.
    /// </summary>
    public const string hub_age_fresh = "hub_age_fresh";
    /// <summary>
    /// Guess your Game Age
    /// </summary>
    public const string hub_age_guess = "hub_age_guess";
    /// <summary>
    /// Old soul: you keep the classics running.
    /// </summary>
    public const string hub_age_old = "hub_age_old";
    /// <summary>
    /// Oldest: {$game} ({$year})
    /// </summary>
    public const string hub_age_oldest = "hub_age_oldest";
    /// <summary>
    /// Retro legend: your library belongs in a museum.
    /// </summary>
    public const string hub_age_retro = "hub_age_retro";
    /// <summary>
    /// Seasoned: your favorites have a few birthdays behind them.
    /// </summary>
    public const string hub_age_seasoned = "hub_age_seasoned";
    /// <summary>
    /// Your Game Age
    /// </summary>
    public const string hub_age_title = "hub_age_title";
    /// <summary>
    /// Young at heart: you live in the last few years of releases.
    /// </summary>
    public const string hub_age_young = "hub_age_young";
    /// <summary>
    /// The Brawler
    /// </summary>
    public const string hub_archetype_brawler = "hub_archetype_brawler";
    /// <summary>
    /// Fast hands, no pause button.
    /// </summary>
    public const string hub_archetype_brawler_text = "hub_archetype_brawler_text";
    /// <summary>
    /// The Devotee
    /// </summary>
    public const string hub_archetype_devotee = "hub_archetype_devotee";
    /// <summary>
    /// One world carried my {$year}.
    /// </summary>
    public const string hub_archetype_devotee_none = "hub_archetype_devotee_none";
    /// <summary>
    /// My {$year} was all about {$game}.
    /// </summary>
    public const string hub_archetype_devotee_one = "hub_archetype_devotee_one";
    /// <summary>
    /// {$game} and I had a {$percent} kind of year.
    /// </summary>
    public const string hub_archetype_devotee_text = "hub_archetype_devotee_text";
    /// <summary>
    /// The Explorer
    /// </summary>
    public const string hub_archetype_explorer = "hub_archetype_explorer";
    /// <summary>
    /// {$count} worlds this year. Why settle for one?
    /// </summary>
    public const string hub_archetype_explorer_text = "hub_archetype_explorer_text";
    /// <summary>
    /// The Lore Seeker
    /// </summary>
    public const string hub_archetype_lore = "hub_archetype_lore";
    /// <summary>
    /// Give me a long story and a big map.
    /// </summary>
    public const string hub_archetype_lore_text = "hub_archetype_lore_text";
    /// <summary>
    /// The Marathoner
    /// </summary>
    public const string hub_archetype_marathon = "hub_archetype_marathon";
    /// <summary>
    /// Long sessions, deep runs.
    /// </summary>
    public const string hub_archetype_marathon_text = "hub_archetype_marathon_text";
    /// <summary>
    /// Night Owl
    /// </summary>
    public const string hub_archetype_night = "hub_archetype_night";
    /// <summary>
    /// My best saves happen after midnight.
    /// </summary>
    public const string hub_archetype_night_text = "hub_archetype_night_text";
    /// <summary>
    /// The Launcher Nomad
    /// </summary>
    public const string hub_archetype_nomad = "hub_archetype_nomad";
    /// <summary>
    /// My library has no borders.
    /// </summary>
    public const string hub_archetype_nomad_none = "hub_archetype_nomad_none";
    /// <summary>
    /// {$stores}: my library has no borders.
    /// </summary>
    public const string hub_archetype_nomad_text = "hub_archetype_nomad_text";
    /// <summary>
    /// The Spark
    /// </summary>
    public const string hub_archetype_spark = "hub_archetype_spark";
    /// <summary>
    /// My {$year} was the tutorial. {$next} is the main quest.
    /// </summary>
    public const string hub_archetype_spark_text = "hub_archetype_spark_text";
    /// <summary>
    /// The Tactician
    /// </summary>
    public const string hub_archetype_tactician = "hub_archetype_tactician";
    /// <summary>
    /// I'd rather out-think than out-shoot.
    /// </summary>
    public const string hub_archetype_tactician_text = "hub_archetype_tactician_text";
    /// <summary>
    /// The Time Traveler
    /// </summary>
    public const string hub_archetype_time = "hub_archetype_time";
    /// <summary>
    /// New releases can wait. The classics can't.
    /// </summary>
    public const string hub_archetype_time_text = "hub_archetype_time_text";
    /// <summary>
    /// The Trailblazer
    /// </summary>
    public const string hub_archetype_trail = "hub_archetype_trail";
    /// <summary>
    /// I play it while it's still new.
    /// </summary>
    public const string hub_archetype_trail_text = "hub_archetype_trail_text";
    /// <summary>
    /// Weekend Warrior
    /// </summary>
    public const string hub_archetype_weekend = "hub_archetype_weekend";
    /// <summary>
    /// Monday to Friday is just the loading screen.
    /// </summary>
    public const string hub_archetype_weekend_text = "hub_archetype_weekend_text";
    /// <summary>
    /// The Wildcard
    /// </summary>
    public const string hub_archetype_wildcard = "hub_archetype_wildcard";
    /// <summary>
    /// Every session took a different turn.
    /// </summary>
    public const string hub_archetype_wildcard_none = "hub_archetype_wildcard_none";
    /// <summary>
    /// {$game} was my main quest this year.
    /// </summary>
    public const string hub_archetype_wildcard_text = "hub_archetype_wildcard_text";
    /// <summary>
    /// Case file
    /// </summary>
    public const string hub_board_case = "hub_board_case";
    /// <summary>
    /// Classified
    /// </summary>
    public const string hub_board_classified = "hub_board_classified";
    /// <summary>
    /// Drag notes to move them. Double-click a note to read it.
    /// </summary>
    public const string hub_board_help = "hub_board_help";
    /// <summary>
    /// Magnifier
    /// </summary>
    public const string hub_board_magnifier = "hub_board_magnifier";
    /// <summary>
    /// Missing
    /// </summary>
    public const string hub_board_missing = "hub_board_missing";
    /// <summary>
    /// Save as image
    /// </summary>
    public const string hub_board_save = "hub_board_save";
    /// <summary>
    /// Tidy up
    /// </summary>
    public const string hub_board_tidy = "hub_board_tidy";
    /// <summary>
    /// Format
    /// </summary>
    public const string hub_card_format = "hub_card_format";
    /// <summary>
    /// Choose what the image shows, then save it to share it anywhere.
    /// </summary>
    public const string hub_card_hint = "hub_card_hint";
    /// <summary>
    /// Shows
    /// </summary>
    public const string hub_card_kind = "hub_card_kind";
    /// <summary>
    /// Landscape
    /// </summary>
    public const string hub_card_landscape = "hub_card_landscape";
    /// <summary>
    /// Save
    /// </summary>
    public const string hub_card_save = "hub_card_save";
    /// <summary>
    /// Square
    /// </summary>
    public const string hub_card_square = "hub_card_square";
    /// <summary>
    /// {$count} days
    /// </summary>
    public const string hub_days_count = "hub_days_count";
    /// <summary>
    /// Get a detective's report on your gaming habits, pinned to an evidence board.
    /// </summary>
    public const string hub_dossier_about = "hub_dossier_about";
    /// <summary>
    /// Board
    /// </summary>
    public const string hub_dossier_board = "hub_dossier_board";
    /// <summary>
    /// Copy report
    /// </summary>
    public const string hub_dossier_copy = "hub_dossier_copy";
    /// <summary>
    /// Note {$number}
    /// </summary>
    public const string hub_dossier_note = "hub_dossier_note";
    /// <summary>
    /// Report
    /// </summary>
    public const string hub_dossier_report = "hub_dossier_report";
    /// <summary>
    /// Written by AI from your playtime, achievements and library.
    /// </summary>
    public const string hub_dossier_scope = "hub_dossier_scope";
    /// <summary>
    /// No dossier yet
    /// </summary>
    public const string hub_dossier_start = "hub_dossier_start";
    /// <summary>
    /// {$percent} new releases
    /// </summary>
    public const string hub_evidence_new = "hub_evidence_new";
    /// <summary>
    /// {$percent} after midnight
    /// </summary>
    public const string hub_evidence_night = "hub_evidence_night";
    /// <summary>
    /// {$percent} older games
    /// </summary>
    public const string hub_evidence_old = "hub_evidence_old";
    /// <summary>
    /// {$time} per session
    /// </summary>
    public const string hub_evidence_session = "hub_evidence_session";
    /// <summary>
    /// {$percent} in this style
    /// </summary>
    public const string hub_evidence_style = "hub_evidence_style";
    /// <summary>
    /// {$percent} in {$game}
    /// </summary>
    public const string hub_evidence_top = "hub_evidence_top";
    /// <summary>
    /// {$percent} on weekends
    /// </summary>
    public const string hub_evidence_weekend = "hub_evidence_weekend";
    /// <summary>
    /// Acclaimed
    /// </summary>
    public const string hub_factor_acclaimed = "hub_factor_acclaimed";
    /// <summary>
    /// Art style
    /// </summary>
    public const string hub_factor_art = "hub_factor_art";
    /// <summary>
    /// Award winner
    /// </summary>
    public const string hub_factor_award = "hub_factor_award";
    /// <summary>
    /// Good to complete
    /// </summary>
    public const string hub_factor_completion = "hub_factor_completion";
    /// <summary>
    /// Same creator
    /// </summary>
    public const string hub_factor_creator = "hub_factor_creator";
    /// <summary>
    /// Same developer
    /// </summary>
    public const string hub_factor_developer = "hub_factor_developer";
    /// <summary>
    /// Your difficulty
    /// </summary>
    public const string hub_factor_difficulty = "hub_factor_difficulty";
    /// <summary>
    /// Same franchise
    /// </summary>
    public const string hub_factor_franchise = "hub_factor_franchise";
    /// <summary>
    /// Similar gameplay
    /// </summary>
    public const string hub_factor_gameplay = "hub_factor_gameplay";
    /// <summary>
    /// Hidden gem
    /// </summary>
    public const string hub_factor_gem = "hub_factor_gem";
    /// <summary>
    /// Your genre
    /// </summary>
    public const string hub_factor_genre = "hub_factor_genre";
    /// <summary>
    /// Multiplayer
    /// </summary>
    public const string hub_factor_multiplayer = "hub_factor_multiplayer";
    /// <summary>
    /// Something different
    /// </summary>
    public const string hub_factor_new_experience = "hub_factor_new_experience";
    /// <summary>
    /// New genre
    /// </summary>
    public const string hub_factor_new_genre = "hub_factor_new_genre";
    /// <summary>
    /// Your pace
    /// </summary>
    public const string hub_factor_pace = "hub_factor_pace";
    /// <summary>
    /// Same publisher
    /// </summary>
    public const string hub_factor_publisher = "hub_factor_publisher";
    /// <summary>
    /// Replay value
    /// </summary>
    public const string hub_factor_replay = "hub_factor_replay";
    /// <summary>
    /// Fits your sessions
    /// </summary>
    public const string hub_factor_session = "hub_factor_session";
    /// <summary>
    /// Rich story
    /// </summary>
    public const string hub_factor_story = "hub_factor_story";
    /// <summary>
    /// Spiritual successor
    /// </summary>
    public const string hub_factor_successor = "hub_factor_successor";
    /// <summary>
    /// Your themes
    /// </summary>
    public const string hub_factor_theme = "hub_factor_theme";
    /// <summary>
    /// One of only {$players} players of {$game} in {$year}
    /// </summary>
    public const string hub_gem_few = "hub_gem_few";
    /// <summary>
    /// The only one playing {$game}
    /// </summary>
    public const string hub_gem_only = "hub_gem_only";
    /// <summary>
    /// Almost nobody else played {$game} in {$year}
    /// </summary>
    public const string hub_gem_rare = "hub_gem_rare";
    /// <summary>
    /// Hidden gem
    /// </summary>
    public const string hub_gem_title = "hub_gem_title";
    /// <summary>
    /// Generate again
    /// </summary>
    public const string hub_generate_again = "hub_generate_again";
    /// <summary>
    /// You can generate a new one from {$time}.
    /// </summary>
    public const string hub_generate_next = "hub_generate_next";
    /// <summary>
    /// Generated {$time}
    /// </summary>
    public const string hub_generated = "hub_generated";
    /// <summary>
    /// Goals
    /// </summary>
    public const string hub_goals = "hub_goals";
    /// <summary>
    /// Add goal
    /// </summary>
    public const string hub_goals_add = "hub_goals_add";
    /// <summary>
    /// Active days
    /// </summary>
    public const string hub_goals_days = "hub_goals_days";
    /// <summary>
    /// You can have up to {$count} goals.
    /// </summary>
    public const string hub_goals_full = "hub_goals_full";
    /// <summary>
    /// Enter a name, and a target from 1 to 10,000. Only hours can have decimals.
    /// </summary>
    public const string hub_goals_invalid = "hub_goals_invalid";
    /// <summary>
    /// Measure
    /// </summary>
    public const string hub_goals_metric = "hub_goals_metric";
    /// <summary>
    /// New goal for this month
    /// </summary>
    public const string hub_goals_new = "hub_goals_new";
    /// <summary>
    /// No goals for this month yet.
    /// </summary>
    public const string hub_goals_none = "hub_goals_none";
    /// <summary>
    /// Reached
    /// </summary>
    public const string hub_goals_reached = "hub_goals_reached";
    /// <summary>
    /// Remove
    /// </summary>
    public const string hub_goals_remove = "hub_goals_remove";
    /// <summary>
    /// Target
    /// </summary>
    public const string hub_goals_target = "hub_goals_target";
    /// <summary>
    /// {$change}, was {$before}
    /// </summary>
    public const string hub_month_change = "hub_month_change";
    /// <summary>
    /// Nothing played this month yet.
    /// </summary>
    public const string hub_month_none = "hub_month_none";
    /// <summary>
    /// Open website
    /// </summary>
    public const string hub_open_website = "hub_open_website";
    /// <summary>
    /// Get suggestions based on what you play and how you play it.
    /// </summary>
    public const string hub_picks_about = "hub_picks_about";
    /// <summary>
    /// How well it matches you
    /// </summary>
    public const string hub_picks_match = "hub_picks_match";
    /// <summary>
    /// Because you play {$games}
    /// </summary>
    public const string hub_picks_related = "hub_picks_related";
    /// <summary>
    /// Achievements this year
    /// </summary>
    public const string hub_quick_achievements = "hub_quick_achievements";
    /// <summary>
    /// Your all-time favorites
    /// </summary>
    public const string hub_quick_games = "hub_quick_games";
    /// <summary>
    /// Your year at a glance
    /// </summary>
    public const string hub_quick_intro = "hub_quick_intro";
    /// <summary>
    /// Not enough play sessions were recorded this year for the full story, so this one looks at your whole library.
    /// </summary>
    public const string hub_quick_intro_text = "hub_quick_intro_text";
    /// <summary>
    /// Your profile on this platform is private, so some playtime may be missing.
    /// </summary>
    public const string hub_quick_private = "hub_quick_private";
    /// <summary>
    /// Games this year
    /// </summary>
    public const string hub_quick_this_year = "hub_quick_this_year";
    /// <summary>
    /// Your all-time favorite
    /// </summary>
    public const string hub_quick_top = "hub_quick_top";
    /// <summary>
    /// Last two weeks
    /// </summary>
    public const string hub_quick_two_weeks = "hub_quick_two_weeks";
    /// <summary>
    /// What you have been up to lately.
    /// </summary>
    public const string hub_quick_two_weeks_text = "hub_quick_two_weeks_text";
    /// <summary>
    /// Choose
    /// </summary>
    public const string hub_rate_choose = "hub_rate_choose";
    /// <summary>
    /// Not for me
    /// </summary>
    public const string hub_rate_down = "hub_rate_down";
    /// <summary>
    /// Why not this one?
    /// </summary>
    public const string hub_rate_down_title = "hub_rate_down_title";
    /// <summary>
    /// Interested
    /// </summary>
    public const string hub_rate_interested = "hub_rate_interested";
    /// <summary>
    /// It is too long
    /// </summary>
    public const string hub_rate_long = "hub_rate_long";
    /// <summary>
    /// Another reason
    /// </summary>
    public const string hub_rate_other = "hub_rate_other";
    /// <summary>
    /// I already played it
    /// </summary>
    public const string hub_rate_played = "hub_rate_played";
    /// <summary>
    /// Hide it until tomorrow
    /// </summary>
    public const string hub_rate_skip = "hub_rate_skip";
    /// <summary>
    /// Not now, ask again in 30 days
    /// </summary>
    public const string hub_rate_snooze = "hub_rate_snooze";
    /// <summary>
    /// Not my style
    /// </summary>
    public const string hub_rate_style = "hub_rate_style";
    /// <summary>
    /// Undo
    /// </summary>
    public const string hub_rate_undo = "hub_rate_undo";
    /// <summary>
    /// Hidden until {$date}
    /// </summary>
    public const string hub_rate_until = "hub_rate_until";
    /// <summary>
    /// Your ratings
    /// </summary>
    public const string hub_ratings = "hub_ratings";
    /// <summary>
    /// You have rated or hidden all of these. Undo that under "Your ratings", or generate new ones.
    /// </summary>
    public const string hub_ratings_hide_all = "hub_ratings_hide_all";
    /// <summary>
    /// Let AI make fun of your gaming habits.
    /// </summary>
    public const string hub_roast_about = "hub_roast_about";
    /// <summary>
    /// Copy all
    /// </summary>
    public const string hub_roast_copy_all = "hub_roast_copy_all";
    /// <summary>
    /// Roast #{$number}
    /// </summary>
    public const string hub_roast_number = "hub_roast_number";
    /// <summary>
    /// Slideshow
    /// </summary>
    public const string hub_roast_slides = "hub_roast_slides";
    /// <summary>
    /// Ready to be roasted?
    /// </summary>
    public const string hub_roast_start = "hub_roast_start";
    /// <summary>
    /// More than {$percent} of players
    /// </summary>
    public const string hub_standing_beat = "hub_standing_beat";
    /// <summary>
    /// Days played in {$year}
    /// </summary>
    public const string hub_standing_days = "hub_standing_days";
    /// <summary>
    /// Hours played in {$year}
    /// </summary>
    public const string hub_standing_hours = "hub_standing_hours";
    /// <summary>
    /// Your time in {$game}
    /// </summary>
    public const string hub_standing_peer = "hub_standing_peer";
    /// <summary>
    /// Compared with {$count} players
    /// </summary>
    public const string hub_standing_players = "hub_standing_players";
    /// <summary>
    /// Longest session, in {$game}
    /// </summary>
    public const string hub_standing_session_game = "hub_standing_session_game";
    /// <summary>
    /// How you compare
    /// </summary>
    public const string hub_standing_title = "hub_standing_title";
    /// <summary>
    /// Top {$percent}
    /// </summary>
    public const string hub_standing_top = "hub_standing_top";
    /// <summary>
    /// Across {$games} games and {$sessions} sessions
    /// </summary>
    public const string hub_story_across = "hub_story_across";
    /// <summary>
    /// Back
    /// </summary>
    public const string hub_story_back = "hub_story_back";
    /// <summary>
    /// That was {$year}
    /// </summary>
    public const string hub_story_end = "hub_story_end";
    /// <summary>
    /// Thanks for playing. Share your report, or see the whole year in figures.
    /// </summary>
    public const string hub_story_end_text = "hub_story_end_text";
    /// <summary>
    /// That is {$count} full days.
    /// </summary>
    public const string hub_story_full_days = "hub_story_full_days";
    /// <summary>
    /// Guess your most played game
    /// </summary>
    public const string hub_story_guess_game = "hub_story_guess_game";
    /// <summary>
    /// Guess how long you played
    /// </summary>
    public const string hub_story_guess_hours = "hub_story_guess_hours";
    /// <summary>
    /// Your Play Report
    /// </summary>
    public const string hub_story_intro = "hub_story_intro";
    /// <summary>
    /// You played on {$count} platforms
    /// </summary>
    public const string hub_story_launchers = "hub_story_launchers";
    /// <summary>
    /// Moments
    /// </summary>
    public const string hub_story_moments = "hub_story_moments";
    /// <summary>
    /// Next
    /// </summary>
    public const string hub_story_next = "hub_story_next";
    /// <summary>
    /// {$percent} of your playtime was outside Steam
    /// </summary>
    public const string hub_story_outside_steam = "hub_story_outside_steam";
    /// <summary>
    /// Pause
    /// </summary>
    public const string hub_story_pause = "hub_story_pause";
    /// <summary>
    /// {$month} was your biggest month
    /// </summary>
    public const string hub_story_peak = "hub_story_peak";
    /// <summary>
    /// Play
    /// </summary>
    public const string hub_story_play = "hub_story_play";
    /// <summary>
    /// You played for
    /// </summary>
    public const string hub_story_played = "hub_story_played";
    /// <summary>
    /// {$number} of {$total}
    /// </summary>
    public const string hub_story_position = "hub_story_position";
    /// <summary>
    /// Let's look back at your year in games.
    /// </summary>
    public const string hub_story_rewind = "hub_story_rewind";
    /// <summary>
    /// Correct!
    /// </summary>
    public const string hub_story_right = "hub_story_right";
    /// <summary>
    /// Skip
    /// </summary>
    public const string hub_story_skip = "hub_story_skip";
    /// <summary>
    /// Your game of the year
    /// </summary>
    public const string hub_story_top_game = "hub_story_top_game";
    /// <summary>
    /// Your most played games
    /// </summary>
    public const string hub_story_top_games = "hub_story_top_games";
    /// <summary>
    /// Not quite: you guessed {$guess}.
    /// </summary>
    public const string hub_story_wrong = "hub_story_wrong";
    /// <summary>
    /// Busiest month
    /// </summary>
    public const string hub_wrapped_busiest_month = "hub_wrapped_busiest_month";
    /// <summary>
    /// Play a bit more, and your story grows with every session.
    /// </summary>
    public const string hub_wrapped_grows = "hub_wrapped_grows";
    /// <summary>
    /// Month
    /// </summary>
    public const string hub_wrapped_month = "hub_wrapped_month";
    /// <summary>
    /// Month by month
    /// </summary>
    public const string hub_wrapped_months = "hub_wrapped_months";
    /// <summary>
    /// Story
    /// </summary>
    public const string hub_wrapped_play = "hub_wrapped_play";
    /// <summary>
    /// There are few recorded play sessions for this year, so this uses the all-time playtime of your platforms.
    /// </summary>
    public const string hub_wrapped_quick = "hub_wrapped_quick";
    /// <summary>
    /// Based on the play sessions recorded in this year.
    /// </summary>
    public const string hub_wrapped_scope = "hub_wrapped_scope";
    /// <summary>
    /// Your {$year} so far
    /// </summary>
    public const string hub_wrapped_so_far = "hub_wrapped_so_far";
    /// <summary>
    /// Standouts
    /// </summary>
    public const string hub_wrapped_standouts = "hub_wrapped_standouts";
    /// <summary>
    /// Your {$year}
    /// </summary>
    public const string hub_wrapped_title = "hub_wrapped_title";
    /// <summary>
    /// Rarest achievement
    /// </summary>
    public const string hub_wrapped_trophy = "hub_wrapped_trophy";
    /// <summary>
    /// {$percent} of players have it
    /// </summary>
    public const string hub_wrapped_unlocked_by = "hub_wrapped_unlocked_by";
    /// <summary>
    /// Updated {$time}
    /// </summary>
    public const string hub_wrapped_updated = "hub_wrapped_updated";
    /// <summary>
    /// Year
    /// </summary>
    public const string hub_wrapped_year = "hub_wrapped_year";
    /// <summary>
    /// {$count} selected
    /// </summary>
    public const string hub_select_count = "hub_select_count";
    /// <summary>
    /// Select games
    /// </summary>
    public const string hub_select_start = "hub_select_start";
    /// <summary>
    /// Stop selecting
    /// </summary>
    public const string hub_select_stop = "hub_select_stop";
    /// <summary>
    /// Select all on this page
    /// </summary>
    public const string hub_select_all = "hub_select_all";
    /// <summary>
    /// Clear selection
    /// </summary>
    public const string hub_select_none = "hub_select_none";
    /// <summary>
    /// Change
    /// </summary>
    public const string hub_select_action = "hub_select_action";
    /// <summary>
    /// List
    /// </summary>
    public const string hub_select_list = "hub_select_list";
    /// <summary>
    /// Apply to selected games
    /// </summary>
    public const string hub_select_apply = "hub_select_apply";
    /// <summary>
    /// Select some games first.
    /// </summary>
    public const string hub_select_missing = "hub_select_missing";
    /// <summary>
    /// {$done} changed, {$failed} failed. The ones that failed are still selected.
    /// </summary>
    public const string hub_select_failed = "hub_select_failed";
    /// <summary>
    /// Multiple editions
    /// </summary>
    public const string hub_library_variants = "hub_library_variants";
    /// <summary>
    /// {$count} played
    /// </summary>
    public const string hub_library_played = "hub_library_played";
    /// <summary>
    /// {$count} platforms
    /// </summary>
    public const string hub_library_platforms = "hub_library_platforms";
    /// <summary>
    /// Your library is empty. Use the arrow button above to sync it from Playnite.
    /// </summary>
    public const string hub_library_nothing = "hub_library_nothing";
    /// <summary>
    /// Table
    /// </summary>
    public const string hub_layout_table = "hub_layout_table";
    /// <summary>
    /// Add to list
    /// </summary>
    public const string hub_action_lists = "hub_action_lists";
    /// <summary>
    /// Set status
    /// </summary>
    public const string hub_action_status = "hub_action_status";
    /// <summary>
    /// Current
    /// </summary>
    public const string hub_status_current = "hub_status_current";
    /// <summary>
    /// Use synced status
    /// </summary>
    public const string hub_status_synced = "hub_status_synced";
    /// <summary>
    /// Filters
    /// </summary>
    public const string hub_filters = "hub_filters";
    /// <summary>
    /// Filters ({$count})
    /// </summary>
    public const string hub_filters_active = "hub_filters_active";
    /// <summary>
    /// Genre
    /// </summary>
    public const string hub_filters_genre = "hub_filters_genre";
    /// <summary>
    /// Story hours, at most
    /// </summary>
    public const string hub_filters_hours = "hub_filters_hours";
    /// <summary>
    /// Not played for at least (days)
    /// </summary>
    public const string hub_filters_idle = "hub_filters_idle";
    /// <summary>
    /// Cloud gaming
    /// </summary>
    public const string hub_filters_cloud = "hub_filters_cloud";
    /// <summary>
    /// Apply
    /// </summary>
    public const string hub_filters_apply = "hub_filters_apply";
    /// <summary>
    /// Clear all filters
    /// </summary>
    public const string hub_filters_clear = "hub_filters_clear";
    /// <summary>
    /// Enter up to 1,000 hours and 3,650 days.
    /// </summary>
    public const string hub_filters_invalid = "hub_filters_invalid";
    /// <summary>
    /// Games with an unknown length are left out when you limit the hours.
    /// </summary>
    public const string hub_filters_hint = "hub_filters_hint";
    /// <summary>
    /// Saved views
    /// </summary>
    public const string hub_views = "hub_views";
    /// <summary>
    /// Show
    /// </summary>
    public const string hub_views_apply = "hub_views_apply";
    /// <summary>
    /// No saved views yet.
    /// </summary>
    public const string hub_views_none = "hub_views_none";
    /// <summary>
    /// Save the current filters
    /// </summary>
    public const string hub_views_new = "hub_views_new";
    /// <summary>
    /// You can have up to {$count} saved views.
    /// </summary>
    public const string hub_views_full = "hub_views_full";
    /// <summary>
    /// Delete the view "{$name}"?
    /// </summary>
    public const string hub_views_delete_confirm = "hub_views_delete_confirm";
    /// <summary>
    /// Saved views also appear on the website.
    /// </summary>
    public const string hub_views_hint = "hub_views_hint";
    /// <summary>
    /// Not in your library
    /// </summary>
    public const string hub_game_not_owned = "hub_game_not_owned";
    /// <summary>
    /// Ratings
    /// </summary>
    public const string hub_game_ratings = "hub_game_ratings";
    /// <summary>
    /// Your copies
    /// </summary>
    public const string hub_game_platforms = "hub_game_platforms";
    /// <summary>
    /// Your editions
    /// </summary>
    public const string hub_game_editions = "hub_game_editions";
    /// <summary>
    /// About this game
    /// </summary>
    public const string hub_game_about = "hub_game_about";
    /// <summary>
    /// Add-ons
    /// </summary>
    public const string hub_game_add_ons = "hub_game_add_ons";
    /// <summary>
    /// Your journey
    /// </summary>
    public const string hub_game_journey = "hub_game_journey";
    /// <summary>
    /// Backlog priority
    /// </summary>
    public const string hub_game_priority = "hub_game_priority";
    /// <summary>
    /// Developers
    /// </summary>
    public const string hub_game_developers = "hub_game_developers";
    /// <summary>
    /// Publishers
    /// </summary>
    public const string hub_game_publishers = "hub_game_publishers";
    /// <summary>
    /// Available on
    /// </summary>
    public const string hub_game_released_on = "hub_game_released_on";
    /// <summary>
    /// Speedrun
    /// </summary>
    public const string hub_game_speedrun = "hub_game_speedrun";
    /// <summary>
    /// {$count} ratings
    /// </summary>
    public const string hub_game_votes = "hub_game_votes";
    /// <summary>
    /// Similar games
    /// </summary>
    public const string hub_game_similar = "hub_game_similar";
    /// <summary>
    /// Same series
    /// </summary>
    public const string hub_game_series = "hub_game_series";
    /// <summary>
    /// Same developer
    /// </summary>
    public const string hub_game_same_developer = "hub_game_same_developer";
    /// <summary>
    /// Owned
    /// </summary>
    public const string hub_game_owned = "hub_game_owned";
    /// <summary>
    /// Ready to play
    /// </summary>
    public const string hub_cloud_ready = "hub_cloud_ready";
    /// <summary>
    /// Install to play
    /// </summary>
    public const string hub_cloud_install = "hub_cloud_install";
    /// <summary>
    /// Play
    /// </summary>
    public const string hub_cloud_play = "hub_cloud_play";
    /// <summary>
    /// All
    /// </summary>
    public const string hub_achievements_all = "hub_achievements_all";
    /// <summary>
    /// Unlocked
    /// </summary>
    public const string hub_achievements_unlocked = "hub_achievements_unlocked";
    /// <summary>
    /// of {$total}
    /// </summary>
    public const string hub_achievements_of = "hub_achievements_of";
    /// <summary>
    /// Games with achievements
    /// </summary>
    public const string hub_achievements_games = "hub_achievements_games";
    /// <summary>
    /// {$percent} average completion
    /// </summary>
    public const string hub_achievements_average = "hub_achievements_average";
    /// <summary>
    /// under {$percent} of players
    /// </summary>
    public const string hub_achievements_below = "hub_achievements_below";
    /// <summary>
    /// Latest unlock
    /// </summary>
    public const string hub_achievements_last = "hub_achievements_last";
    /// <summary>
    /// Share of players who unlocked it: ultra rare is under {$ultra}, rare under {$rare}, uncommon under {$uncommon}.
    /// </summary>
    public const string hub_achievements_legend = "hub_achievements_legend";
    /// <summary>
    /// No achievements found.
    /// </summary>
    public const string hub_achievements_none = "hub_achievements_none";
    /// <summary>
    /// {$count} unlocked
    /// </summary>
    public const string hub_achievements_count = "hub_achievements_count";
    /// <summary>
    /// Show all
    /// </summary>
    public const string hub_achievements_show_all = "hub_achievements_show_all";
    /// <summary>
    /// {$count} more
    /// </summary>
    public const string hub_achievements_more = "hub_achievements_more";
    /// <summary>
    /// You have not made a list yet
    /// </summary>
    public const string hub_lists_first = "hub_lists_first";
    /// <summary>
    /// Make one to sort games you want to play. Wishlist and Backlog are always there.
    /// </summary>
    public const string hub_lists_first_hint = "hub_lists_first_hint";
    /// <summary>
    /// Imported
    /// </summary>
    public const string hub_lists_imported = "hub_lists_imported";
    /// <summary>
    /// Fills itself with games you own and have not finished.
    /// </summary>
    public const string hub_lists_smart = "hub_lists_smart";
    /// <summary>
    /// This list fills itself from your library with games you have not started or are still playing. A game leaves when you mark it beaten, completed, shelved or dropped.
    /// </summary>
    public const string hub_lists_smart_hint = "hub_lists_smart_hint";
    /// <summary>
    /// Your backlog is empty.
    /// </summary>
    public const string hub_lists_finished = "hub_lists_finished";
    /// <summary>
    /// This list is empty. Add games here, from your library or from a game's page.
    /// </summary>
    public const string hub_lists_nothing = "hub_lists_nothing";
    /// <summary>
    /// View on Backloggd
    /// </summary>
    public const string hub_lists_backloggd = "hub_lists_backloggd";
    /// <summary>
    /// Import games into your lists. An import changes neither what you own nor your playtime.
    /// </summary>
    public const string hub_import_hint = "hub_import_hint";
    /// <summary>
    /// Linked list (the wishlist, if none)
    /// </summary>
    public const string hub_import_linked_list = "hub_import_linked_list";
    /// <summary>
    /// Adds missing games to your list and to your IsThereAnyDeal waitlist.
    /// </summary>
    public const string hub_import_itad = "hub_import_itad";
    /// <summary>
    /// Adds the games of your itch.io collections. Nothing is changed on itch.io.
    /// </summary>
    public const string hub_import_itchio = "hub_import_itchio";
    /// <summary>
    /// Adds games you played on RetroAchievements.
    /// </summary>
    public const string hub_import_retro = "hub_import_retro";
    /// <summary>
    /// Adds games in which you hold a personal best.
    /// </summary>
    public const string hub_import_speedrun = "hub_import_speedrun";
    /// <summary>
    /// Remove here what was removed there
    /// </summary>
    public const string hub_import_pull_removals = "hub_import_pull_removals";
    /// <summary>
    /// Remove there what was removed here
    /// </summary>
    public const string hub_import_push_removals = "hub_import_push_removals";
    /// <summary>
    /// Games to import
    /// </summary>
    public const string hub_import_games = "hub_import_games";
    /// <summary>
    /// All played
    /// </summary>
    public const string hub_import_all_played = "hub_import_all_played";
    /// <summary>
    /// Beaten or better
    /// </summary>
    public const string hub_import_beaten = "hub_import_beaten";
    /// <summary>
    /// Mastered
    /// </summary>
    public const string hub_import_mastered = "hub_import_mastered";
    /// <summary>
    /// Daily updates
    /// </summary>
    public const string hub_import_daily = "hub_import_daily";
    /// <summary>
    /// Adds missing games once a day.
    /// </summary>
    public const string hub_import_daily_hint = "hub_import_daily_hint";
    /// <summary>
    /// Missing games are added to this list once a day. Nothing is ever removed.
    /// </summary>
    public const string hub_import_daily_about = "hub_import_daily_about";
    /// <summary>
    /// The last update failed
    /// </summary>
    public const string hub_import_daily_failed = "hub_import_daily_failed";
    /// <summary>
    /// Connect one of the services above first.
    /// </summary>
    public const string hub_import_daily_none = "hub_import_daily_none";
    /// <summary>
    /// Account
    /// </summary>
    public const string hub_import_account = "hub_import_account";
    /// <summary>
    /// Add "{$name}" to
    /// </summary>
    public const string hub_import_target = "hub_import_target";
    /// <summary>
    /// Wishlist
    /// </summary>
    public const string hub_import_default = "hub_import_default";
    /// <summary>
    /// A new list
    /// </summary>
    public const string hub_import_new_list = "hub_import_new_list";
    /// <summary>
    /// Several matches
    /// </summary>
    public const string hub_import_ambiguous = "hub_import_ambiguous";
    /// <summary>
    /// This preview is no longer valid. Go back and create a new one.
    /// </summary>
    public const string hub_import_expired = "hub_import_expired";
    /// <summary>
    /// Import finished
    /// </summary>
    public const string hub_import_done = "hub_import_done";
    /// <summary>
    /// Added
    /// </summary>
    public const string hub_import_added = "hub_import_added";
    /// <summary>
    /// Added there
    /// </summary>
    public const string hub_import_pushed = "hub_import_pushed";
    /// <summary>
    /// Removed here
    /// </summary>
    public const string hub_import_removed = "hub_import_removed";
    /// <summary>
    /// Removed there
    /// </summary>
    public const string hub_import_removed_there = "hub_import_removed_there";
    /// <summary>
    /// To add there
    /// </summary>
    public const string hub_import_to_push = "hub_import_to_push";
    /// <summary>
    /// To remove here
    /// </summary>
    public const string hub_import_to_remove = "hub_import_to_remove";
    /// <summary>
    /// To remove there
    /// </summary>
    public const string hub_import_to_remove_there = "hub_import_to_remove_there";
    /// <summary>
    /// Disconnect {$name}? Games that were already imported stay in your lists.
    /// </summary>
    public const string hub_import_disconnect = "hub_import_disconnect";
    /// <summary>
    /// Connected
    /// </summary>
    public const string hub_connected = "hub_connected";
    /// <summary>
    /// Not connected
    /// </summary>
    public const string hub_not_connected = "hub_not_connected";
    /// <summary>
    /// Connect in the browser
    /// </summary>
    public const string hub_connect_browser = "hub_connect_browser";
    /// <summary>
    /// Longest friends
    /// </summary>
    public const string hub_social_longest = "hub_social_longest";
    /// <summary>
    /// Most in common
    /// </summary>
    public const string hub_social_closest = "hub_social_closest";
    /// <summary>
    /// Friends since {$date}
    /// </summary>
    public const string hub_social_since = "hub_social_since";
    /// <summary>
    /// Suggest a co-op game
    /// </summary>
    public const string hub_social_suggest = "hub_social_suggest";
    /// <summary>
    /// Finds a co-op game that all of you own: you, {$names}.
    /// </summary>
    public const string hub_social_suggest_hint = "hub_social_suggest_hint";
    /// <summary>
    /// Copy invite link
    /// </summary>
    public const string hub_social_invite = "hub_social_invite";
    /// <summary>
    /// Copy my page link
    /// </summary>
    public const string hub_social_invite_page = "hub_social_invite_page";
    /// <summary>
    /// Anyone with your page link sees only the sections you chose to make public.
    /// </summary>
    public const string hub_social_invite_hint = "hub_social_invite_hint";
    /// <summary>
    /// Your Steam friends list is private. Set it to public in Steam's privacy settings to see your friends here.
    /// </summary>
    public const string hub_social_private = "hub_social_private";
    /// <summary>
    /// Your Steam friends have not been synced yet. Select Refresh friends to fetch them.
    /// </summary>
    public const string hub_social_not_synced = "hub_social_not_synced";
    /// <summary>
    /// Your Steam friends could not be loaded.
    /// </summary>
    public const string hub_social_failed = "hub_social_failed";
    /// <summary>
    /// The library of {$name} is private or has not been synced yet.
    /// </summary>
    public const string hub_social_library_private = "hub_social_library_private";
    /// <summary>
    /// Their playtime
    /// </summary>
    public const string hub_social_their_playtime = "hub_social_their_playtime";
    /// <summary>
    /// My playtime
    /// </summary>
    public const string hub_social_my_playtime = "hub_social_my_playtime";
    /// <summary>
    /// Games that at least two of your friends play and you do not own.
    /// </summary>
    public const string hub_social_discovery_hint = "hub_social_discovery_hint";
    /// <summary>
    /// Nothing yet. Games that at least two of your friends play and you do not own appear here.
    /// </summary>
    public const string hub_social_discovery_none = "hub_social_discovery_none";
    /// <summary>
    /// {$count} friends play it
    /// </summary>
    public const string hub_social_friend_count = "hub_social_friend_count";
    /// <summary>
    /// Joined {$date}
    /// </summary>
    public const string hub_social_joined = "hub_social_joined";
    /// <summary>
    /// Owner
    /// </summary>
    public const string hub_social_owner = "hub_social_owner";
    /// <summary>
    /// Verified
    /// </summary>
    public const string hub_social_verified = "hub_social_verified";
    /// <summary>
    /// Partnered
    /// </summary>
    public const string hub_social_partnered = "hub_social_partnered";
    /// <summary>
    /// Community
    /// </summary>
    public const string hub_social_community = "hub_social_community";
    /// <summary>
    /// Nothing to show. Connect Discord under Account settings first.
    /// </summary>
    public const string hub_social_no_discord = "hub_social_no_discord";
    /// <summary>
    /// The gaming accounts on your Discord profile, and which of them Game Scrobbler can sync.
    /// </summary>
    public const string hub_social_accounts_hint = "hub_social_accounts_hint";
    /// <summary>
    /// Not supported
    /// </summary>
    public const string hub_social_unsupported = "hub_social_unsupported";
    /// <summary>
    /// Saved groups
    /// </summary>
    public const string hub_coop_saved = "hub_coop_saved";
    /// <summary>
    /// Save this group
    /// </summary>
    public const string hub_coop_save = "hub_coop_save";
    /// <summary>
    /// Select up to {$max} games to save with your group. Only you can see it.
    /// </summary>
    public const string hub_coop_save_hint = "hub_coop_save_hint";
    /// <summary>
    /// You can save up to {$max} groups.
    /// </summary>
    public const string hub_coop_saved_full = "hub_coop_saved_full";
    /// <summary>
    /// Remove the saved group "{$name}"?
    /// </summary>
    public const string hub_coop_remove_confirm = "hub_coop_remove_confirm";
    /// <summary>
    /// Start over
    /// </summary>
    public const string hub_coop_clear = "hub_coop_clear";
    /// <summary>
    /// Co-op
    /// </summary>
    public const string hub_coop_mode = "hub_coop_mode";
    /// <summary>
    /// Group size
    /// </summary>
    public const string hub_coop_size = "hub_coop_size";
    /// <summary>
    /// Owned by
    /// </summary>
    public const string hub_coop_owned = "hub_coop_owned";
    /// <summary>
    /// Everyone on Steam
    /// </summary>
    public const string hub_coop_everyone_steam = "hub_coop_everyone_steam";
    /// <summary>
    /// {$choice}, or unknown
    /// </summary>
    public const string hub_coop_or_unknown = "hub_coop_or_unknown";
    /// <summary>
    /// No online co-op
    /// </summary>
    public const string hub_coop_offline = "hub_coop_offline";
    /// <summary>
    /// Online co-op unknown
    /// </summary>
    public const string hub_coop_unknown = "hub_coop_unknown";
    /// <summary>
    /// Enter a name first.
    /// </summary>
    public const string hub_error_name = "hub_error_name";
    /// <summary>
    /// Open
    /// </summary>
    public const string hub_open_page = "hub_open_page";
    /// <summary>
    /// The platforms Game Scrobbler syncs from, and how each one is doing.
    /// </summary>
    public const string hub_account_about = "hub_account_about";
    /// <summary>
    /// Your name, picture, handle and public page.
    /// </summary>
    public const string hub_account_about_profile = "hub_account_about_profile";
    /// <summary>
    /// Which tabs are at the top and what Home shows, on all your devices.
    /// </summary>
    public const string hub_account_about_layout = "hub_account_about_layout";
    /// <summary>
    /// A live picture of the game you are playing, for your own website or profile.
    /// </summary>
    public const string hub_account_about_playing = "hub_account_about_playing";
    /// <summary>
    /// What the AI features may use, and which apps can reach your account.
    /// </summary>
    public const string hub_account_about_ai = "hub_account_about_ai";
    /// <summary>
    /// Export, disconnect or delete your data.
    /// </summary>
    public const string hub_account_about_data = "hub_account_about_data";
    /// <summary>
    /// Layout
    /// </summary>
    public const string hub_account_layout = "hub_account_layout";
    /// <summary>
    /// Accounts that need your attention: {$count}
    /// </summary>
    public const string hub_account_attention = "hub_account_attention";
    /// <summary>
    /// Sync all
    /// </summary>
    public const string hub_account_sync_all = "hub_account_sync_all";
    /// <summary>
    /// The sync has started. New data appears in a few minutes.
    /// </summary>
    public const string hub_account_sync_started = "hub_account_sync_started";
    /// <summary>
    /// {$failed} of {$count} accounts could not be synced. Please try again later.
    /// </summary>
    public const string hub_account_sync_some = "hub_account_sync_some";
    /// <summary>
    /// Never synced
    /// </summary>
    public const string hub_account_never = "hub_account_never";
    /// <summary>
    /// No successful sync in over a week.
    /// </summary>
    public const string hub_account_stale = "hub_account_stale";
    /// <summary>
    /// No sync in over a week. Open Playnite on that PC to sync its library.
    /// </summary>
    public const string hub_account_stale_playnite = "hub_account_stale_playnite";
    /// <summary>
    /// Reconnect
    /// </summary>
    public const string hub_account_reconnect = "hub_account_reconnect";
    /// <summary>
    /// Sign in to this platform again on the website.
    /// </summary>
    public const string hub_account_reconnect_hint = "hub_account_reconnect_hint";
    /// <summary>
    /// Reconnect needed
    /// </summary>
    public const string hub_account_health_reconnect = "hub_account_health_reconnect";
    /// <summary>
    /// Pending
    /// </summary>
    public const string hub_account_health_paused = "hub_account_health_paused";
    /// <summary>
    /// Retired
    /// </summary>
    public const string hub_account_health_retired = "hub_account_health_retired";
    /// <summary>
    /// Out of date
    /// </summary>
    public const string hub_account_health_stale = "hub_account_health_stale";
    /// <summary>
    /// Synced
    /// </summary>
    public const string hub_account_health_synced = "hub_account_health_synced";
    /// <summary>
    /// Main
    /// </summary>
    public const string hub_account_main = "hub_account_main";
    /// <summary>
    /// Connected services
    /// </summary>
    public const string hub_account_services = "hub_account_services";
    /// <summary>
    /// IsThereAnyDeal, itch.io, RetroAchievements and Speedrun.com
    /// </summary>
    public const string hub_account_services_hint = "hub_account_services_hint";
    /// <summary>
    /// Shows your channel and live status. Connect it on the website.
    /// </summary>
    public const string hub_account_twitch = "hub_account_twitch";
    /// <summary>
    /// Name of this PC
    /// </summary>
    public const string hub_account_pc_name = "hub_account_pc_name";
    /// <summary>
    /// Include DLC
    /// </summary>
    public const string hub_account_steam_dlc = "hub_account_steam_dlc";
    /// <summary>
    /// Track achievements
    /// </summary>
    public const string hub_account_steam_achievements = "hub_account_steam_achievements";
    /// <summary>
    /// Gamer ID
    /// </summary>
    public const string hub_account_gamer_id = "hub_account_gamer_id";
    /// <summary>
    /// I no longer use this PC
    /// </summary>
    public const string hub_account_retire = "hub_account_retire";
    /// <summary>
    /// Retiring a PC stops its sync and keeps the games and hours recorded on it. Disconnecting removes what was recorded only there.
    /// </summary>
    public const string hub_account_retire_hint = "hub_account_retire_hint";
    /// <summary>
    /// Retire {$name}? Its sync stops. Its games and hours are kept, and you can resume at any time.
    /// </summary>
    public const string hub_account_retire_confirm = "hub_account_retire_confirm";
    /// <summary>
    /// Resume syncing
    /// </summary>
    public const string hub_account_resume = "hub_account_resume";
    /// <summary>
    /// Email
    /// </summary>
    public const string hub_account_email = "hub_account_email";
    /// <summary>
    /// The address for sign-in codes and account notices is changed on the website.
    /// </summary>
    public const string hub_account_email_hint = "hub_account_email_hint";
    /// <summary>
    /// Authorized apps
    /// </summary>
    public const string hub_account_apps = "hub_account_apps";
    /// <summary>
    /// Apps you have let into your account are listed on the website, where you can remove them.
    /// </summary>
    public const string hub_account_apps_hint = "hub_account_apps_hint";
    /// <summary>
    /// Name and picture
    /// </summary>
    public const string hub_profile_identity = "hub_profile_identity";
    /// <summary>
    /// Name from
    /// </summary>
    public const string hub_profile_name_source = "hub_profile_name_source";
    /// <summary>
    /// Picture from
    /// </summary>
    public const string hub_profile_picture_source = "hub_profile_picture_source";
    /// <summary>
    /// Turn off or replace the page on the website
    /// </summary>
    public const string hub_profile_turn_off = "hub_profile_turn_off";
    /// <summary>
    /// Pinned tabs
    /// </summary>
    public const string hub_pinned = "hub_pinned";
    /// <summary>
    /// Pinned
    /// </summary>
    public const string hub_pinned_yes = "hub_pinned_yes";
    /// <summary>
    /// You can pin up to {$max} tabs.
    /// </summary>
    public const string hub_pinned_full = "hub_pinned_full";
    /// <summary>
    /// Pin
    /// </summary>
    public const string hub_pin = "hub_pin";
    /// <summary>
    /// Unpin
    /// </summary>
    public const string hub_unpin = "hub_unpin";
    /// <summary>
    /// Data of disconnected accounts
    /// </summary>
    public const string hub_data_kept = "hub_data_kept";
    /// <summary>
    /// No longer synced, data kept
    /// </summary>
    public const string hub_data_kept_hint = "hub_data_kept_hint";
    /// <summary>
    /// Delete everything that was synced from {$name}? This cannot be undone.
    /// </summary>
    public const string hub_data_kept_confirm = "hub_data_kept_confirm";
    /// <summary>
    /// Disconnect all platforms
    /// </summary>
    public const string hub_data_disconnect_all = "hub_data_disconnect_all";
    /// <summary>
    /// Stops the sync of every platform. Your stored data and your main account stay.
    /// </summary>
    public const string hub_data_disconnect_all_hint = "hub_data_disconnect_all_hint";
    /// <summary>
    /// Disconnect every platform except your main account?
    /// </summary>
    public const string hub_data_disconnect_all_confirm = "hub_data_disconnect_all_confirm";
    /// <summary>
    /// Delete your data
    /// </summary>
    public const string hub_data_delete = "hub_data_delete";
    /// <summary>
    /// Choose what Home shows
    /// </summary>
    public const string hub_account_layout_home = "hub_account_layout_home";
    /// <summary>
    /// Go to a page, list or game
    /// </summary>
    public const string hub_find_text = "hub_find_text";
    /// <summary>
    /// Search pages, lists and games (Ctrl+K)
    /// </summary>
    public const string hub_find_hint = "hub_find_hint";
    /// <summary>
    /// Page
    /// </summary>
    public const string hub_find_page = "hub_find_page";
    /// <summary>
    /// List
    /// </summary>
    public const string hub_find_list = "hub_find_list";
    /// <summary>
    /// Website
    /// </summary>
    public const string hub_find_website = "hub_find_website";
    /// <summary>
    /// Browse all games
    /// </summary>
    public const string hub_find_catalog = "hub_find_catalog";
    /// <summary>
    /// Gaming events
    /// </summary>
    public const string hub_find_events = "hub_find_events";
    /// <summary>
    /// New results
    /// </summary>
    public const string hub_tab_news = "hub_tab_news";
    /// <summary>
    /// Your library is syncing. This page updates once it is done.
    /// </summary>
    public const string hub_sync_running = "hub_sync_running";
    /// <summary>
    /// Syncing {$names}. This page updates once it is done.
    /// </summary>
    public const string hub_sync_running_names = "hub_sync_running_names";
    /// <summary>
    /// This PC is not linked to a Game Scrobbler account yet
    /// </summary>
    public const string hub_link_title = "hub_link_title";
    /// <summary>
    /// Link this PC to keep your games in your own account, connect platforms like Steam and Xbox, and see everything on the website.
    /// </summary>
    public const string hub_link_text = "hub_link_text";
    /// <summary>
    /// Link this PC
    /// </summary>
    public const string hub_link_open = "hub_link_open";
    /// <summary>
    /// Not now
    /// </summary>
    public const string hub_link_later = "hub_link_later";
    /// <summary>
    /// Sign in, or create an account, in your browser and link this PC there. Then confirm it in Playnite. The dashboard updates by itself.
    /// </summary>
    public const string hub_link_waiting = "hub_link_waiting";
    /// <summary>
    /// Link this PC to your account first. After that you can connect platforms like Steam, Xbox and Discord.
    /// </summary>
    public const string hub_link_first = "hub_link_first";
    /// <summary>
    /// No playtime yet
    /// </summary>
    public const string hub_no_playtime_title = "hub_no_playtime_title";
    /// <summary>
    /// This needs games you have played. Play something, sync your library, then come back.
    /// </summary>
    public const string hub_no_playtime_text = "hub_no_playtime_text";
    /// <summary>
    /// Notifications
    /// </summary>
    public const string hub_notifications = "hub_notifications";
    /// <summary>
    /// Inbox
    /// </summary>
    public const string hub_notifications_active = "hub_notifications_active";
    /// <summary>
    /// Needs an answer
    /// </summary>
    public const string hub_notifications_attention = "hub_notifications_attention";
    /// <summary>
    /// History
    /// </summary>
    public const string hub_notifications_history = "hub_notifications_history";
    /// <summary>
    /// Type
    /// </summary>
    public const string hub_notifications_type = "hub_notifications_type";
    /// <summary>
    /// Information
    /// </summary>
    public const string hub_notifications_info = "hub_notifications_info";
    /// <summary>
    /// Success
    /// </summary>
    public const string hub_notifications_success = "hub_notifications_success";
    /// <summary>
    /// Warnings
    /// </summary>
    public const string hub_notifications_warning = "hub_notifications_warning";
    /// <summary>
    /// Errors
    /// </summary>
    public const string hub_notifications_error = "hub_notifications_error";
    /// <summary>
    /// Announcements
    /// </summary>
    public const string hub_notifications_announcement = "hub_notifications_announcement";
    /// <summary>
    /// Priority
    /// </summary>
    public const string hub_notifications_priority = "hub_notifications_priority";
    /// <summary>
    /// Low
    /// </summary>
    public const string hub_notifications_low = "hub_notifications_low";
    /// <summary>
    /// Normal
    /// </summary>
    public const string hub_notifications_normal = "hub_notifications_normal";
    /// <summary>
    /// High
    /// </summary>
    public const string hub_notifications_high = "hub_notifications_high";
    /// <summary>
    /// Urgent
    /// </summary>
    public const string hub_notifications_urgent = "hub_notifications_urgent";
    /// <summary>
    /// New
    /// </summary>
    public const string hub_notifications_new = "hub_notifications_new";
    /// <summary>
    /// There are no notifications.
    /// </summary>
    public const string hub_notifications_none = "hub_notifications_none";
    /// <summary>
    /// Mark as read
    /// </summary>
    public const string hub_notifications_read = "hub_notifications_read";
    /// <summary>
    /// Mark all as read
    /// </summary>
    public const string hub_notifications_read_all = "hub_notifications_read_all";
    /// <summary>
    /// OK, understood
    /// </summary>
    public const string hub_notifications_acknowledge = "hub_notifications_acknowledge";
    /// <summary>
    /// Dismiss
    /// </summary>
    public const string hub_notifications_dismiss = "hub_notifications_dismiss";
    /// <summary>
    /// Answered in {$seconds} s
    /// </summary>
    public const string hub_chat_responded = "hub_chat_responded";
    /// <summary>
    /// {$count} messages
    /// </summary>
    public const string hub_chat_messages = "hub_chat_messages";
    /// <summary>
    /// Continue a recent conversation
    /// </summary>
    public const string hub_chat_recent = "hub_chat_recent";
    /// <summary>
    /// All platforms
    /// </summary>
    public const string hub_chat_all_platforms = "hub_chat_all_platforms";
    /// <summary>
    /// Which platform to ask about
    /// </summary>
    public const string hub_chat_scope = "hub_chat_scope";
    /// <summary>
    /// Enter sends, Shift+Enter starts a new line
    /// </summary>
    public const string hub_chat_keys = "hub_chat_keys";
    /// <summary>
    /// This answer did not finish. What arrived is kept.
    /// </summary>
    public const string hub_chat_incomplete = "hub_chat_incomplete";
    /// <summary>
    /// Ask again
    /// </summary>
    public const string hub_chat_reuse = "hub_chat_reuse";
    /// <summary>
    /// 1 game
    /// </summary>
    public const string hub_games_one = "hub_games_one";
    /// <summary>
    /// 1 day
    /// </summary>
    public const string hub_days_one = "hub_days_one";
    /// <summary>
    /// 1 session
    /// </summary>
    public const string hub_event_session_one = "hub_event_session_one";
    /// <summary>
    /// 1 game added
    /// </summary>
    public const string hub_event_game_added_one = "hub_event_game_added_one";
    /// <summary>
    /// 1 game in common
    /// </summary>
    public const string hub_social_shared_one = "hub_social_shared_one";
    /// <summary>
    /// 1 friend plays it
    /// </summary>
    public const string hub_social_friend_one = "hub_social_friend_one";
    /// <summary>
    /// Last synced: 1 game · {$time}
    /// </summary>
    public const string last_synced_one = "last_synced_one";
    /// <summary>
    /// Search by name
    /// </summary>
    public const string hub_search_name = "hub_search_name";
    /// <summary>
    /// No achievements yet
    /// </summary>
    public const string hub_achievements_start = "hub_achievements_start";
    /// <summary>
    /// Playnite imports achievements itself. Sign in to the Steam or GOG add-on in Playnite, then update your library. A connected account such as Steam also works.
    /// </summary>
    public const string hub_achievements_start_hint = "hub_achievements_start_hint";
    /// <summary>
    /// Currently playing
    /// </summary>
    public const string hub_reason_playing = "hub_reason_playing";
    /// <summary>
    /// Started but unfinished
    /// </summary>
    public const string hub_reason_unfinished = "hub_reason_unfinished";
    /// <summary>
    /// Priority {$priority}
    /// </summary>
    public const string hub_reason_priority = "hub_reason_priority";
    /// <summary>
    /// Worth another visit
    /// </summary>
    public const string hub_reason_revisit = "hub_reason_revisit";
    /// <summary>
    /// {$time} left
    /// </summary>
    public const string hub_reason_remaining = "hub_reason_remaining";
    /// <summary>
    /// Short game
    /// </summary>
    public const string hub_reason_short = "hub_reason_short";
    /// <summary>
    /// Epic adventure
    /// </summary>
    public const string hub_reason_epic = "hub_reason_epic";
    /// <summary>
    /// Matches your taste
    /// </summary>
    public const string hub_reason_taste = "hub_reason_taste";
    /// <summary>
    /// Relaxing
    /// </summary>
    public const string hub_reason_relaxing = "hub_reason_relaxing";
    /// <summary>
    /// Challenging
    /// </summary>
    public const string hub_reason_challenging = "hub_reason_challenging";
    /// <summary>
    /// Game Scrobbler library sync
    /// </summary>
    public const string sync_operation_name = "sync_operation_name";
    /// <summary>
    /// Syncing library...
    /// </summary>
    public const string sync_in_progress = "sync_in_progress";
    /// <summary>
    /// One of your games could not be identified, so it is not shown here.
    /// </summary>
    public const string hub_universe_unmatched_one = "hub_universe_unmatched_one";
    /// <summary>
    /// {$count} of your games could not be identified, so they are not shown here.
    /// </summary>
    public const string hub_universe_unmatched_count = "hub_universe_unmatched_count";
    /// <summary>
    /// This could not be saved, because it was not found. It may have been removed in the meantime. Select Refresh to see the current state.
    /// </summary>
    public const string hub_error_change_gone = "hub_error_change_gone";
    /// <summary>
    /// The game could not be added to this list. If the list still exists, link this PC to your account first.
    /// </summary>
    public const string hub_lists_link_first = "hub_lists_link_first";
    /// <summary>
    /// At least {$count} of your games could not be identified, so most charts and tables leave them out.
    /// </summary>
    public const string hub_games_unidentified = "hub_games_unidentified";
    /// <summary>
    /// Achievements from Playnite are not sent, because "{$setting}" is turned off in the plugin settings. Turn it on to see them here. A connected account such as Steam also works.
    /// </summary>
    public const string hub_achievements_start_off = "hub_achievements_start_off";
    /// <summary>
    /// Confirm Account Linking
    /// </summary>
    public const string confirm_linking_title = "confirm_linking_title";
    /// <summary>
    /// A website is requesting to link this Playnite installation to a GameScrobbler account.
    /// 
    /// Only continue if you just clicked "Link Playnite" on gamescrobbler.com yourself.
    /// </summary>
    public const string confirm_linking_body = "confirm_linking_body";
    /// <summary>
    /// Invalid user ID format received from server
    /// </summary>
    public const string invalid_user_id_format = "invalid_user_id_format";
    /// <summary>
    /// The installation changed or was disabled during this request. Please try again.
    /// </summary>
    public const string identity_changed_during_request = "identity_changed_during_request";
    /// <summary>
    /// Couldn't reach GameScrobbler to authorize the deletion. Check your internet connection and try again.
    /// </summary>
    public const string delete_no_token = "delete_no_token";
    /// <summary>
    /// Your data has already been deleted. The plugin is now disabled.
    /// </summary>
    public const string delete_already_done = "delete_already_done";
    /// <summary>
    /// This installation couldn't be verified. Reconnect your account, then try deleting again.
    /// </summary>
    public const string delete_auth_failed = "delete_auth_failed";
    /// <summary>
    /// Game Scrobbler could not read its saved data and is disabled for this session. The file was left untouched at {$path} so it can be repaired or removed.
    /// </summary>
    public const string data_unreadable = "data_unreadable";
    /// <summary>
    /// Game Scrobbler could not open a private browser profile for the dashboard, so it was not loaded. Restart Playnite to try again.
    /// </summary>
    public const string dashboard_profile_failed = "dashboard_profile_failed";
    /// <summary>
    /// en
    /// </summary>
    public const string language_code = "language_code";
    /// <summary>
    /// Plugin is disabled. Opt back in to link your account.
    /// </summary>
    public const string link_opted_out = "link_opted_out";
    /// <summary>
    /// Failed to load the Game Scrobbler dashboard. Please try again later.
    /// </summary>
    public const string dashboard_load_failed = "dashboard_load_failed";
    /// <summary>
    /// Failed to load the Game Scrobbler dashboard. The WebView2 runtime may not be installed.
    /// </summary>
    public const string dashboard_webview_missing = "dashboard_webview_missing";
    /// <summary>
    /// Dark
    /// </summary>
    public const string theme_dark = "theme_dark";
    /// <summary>
    /// Light
    /// </summary>
    public const string theme_light = "theme_light";
    /// <summary>
    /// System
    /// </summary>
    public const string theme_system = "theme_system";
    /// <summary>
    /// Playnite play history
    /// </summary>
    public const string history_import_title = "history_import_title";
    /// <summary>
    /// Adds the sessions from Playnite's own play history, including those from before you installed Game Scrobbler. Sessions you already have are not added twice.
    /// </summary>
    public const string history_import_hint = "history_import_hint";
    /// <summary>
    /// Import sessions
    /// </summary>
    public const string history_import_button = "history_import_button";
    /// <summary>
    /// Remove imported sessions
    /// </summary>
    public const string history_import_remove_button = "history_import_remove_button";
    /// <summary>
    /// Reading your play history...
    /// </summary>
    public const string history_import_reading = "history_import_reading";
    /// <summary>
    /// Import your play history into Game Scrobbler?
    /// 
    /// Play sessions: {$sessions}
    /// Games: {$games}
    /// 
    /// This sends the game, the start time and the length of each session. You can remove the imported sessions again at any time.
    /// </summary>
    public const string history_import_confirm_body = "history_import_confirm_body";
    /// <summary>
    /// Sessions sent: {$sent} of {$total}...
    /// </summary>
    public const string history_import_progress = "history_import_progress";
    /// <summary>
    /// Sessions sent: {$count}. The ones you did not have yet will appear on your dashboard soon.
    /// </summary>
    public const string history_import_done = "history_import_done";
    /// <summary>
    /// There were no sessions to import.
    /// </summary>
    public const string history_import_nothing = "history_import_nothing";
    /// <summary>
    /// The import stopped. Sessions sent: {$sent} of {$total}. Import again to send the rest. Nothing is added twice.
    /// </summary>
    public const string history_import_stopped = "history_import_stopped";
    /// <summary>
    /// Sessions sent: {$sent} of {$total}. That is the limit for now. Import again in an hour to send the rest.
    /// </summary>
    public const string history_import_rate_limited = "history_import_rate_limited";
    /// <summary>
    /// Already imported before: {$count}.
    /// </summary>
    public const string history_import_already = "history_import_already";
    /// <summary>
    /// Left out, because the time or length cannot be right: {$count}.
    /// </summary>
    public const string history_import_rejected = "history_import_rejected";
    /// <summary>
    /// Skipped, because the game is no longer in Playnite or its library is not supported: {$count}.
    /// </summary>
    public const string history_import_skipped = "history_import_skipped";
    /// <summary>
    /// Sessions typed in by hand are not shown: {$count}.
    /// </summary>
    public const string history_import_hand_entered = "history_import_hand_entered";
    /// <summary>
    /// Couldn't reach GameScrobbler. Check your internet connection and try again.
    /// </summary>
    public const string history_import_no_token = "history_import_no_token";
    /// <summary>
    /// Remove every session you imported from Playnite's play history? Sessions Game Scrobbler recorded stay. You can import again later.
    /// </summary>
    public const string history_import_remove_confirm_body = "history_import_remove_confirm_body";
    /// <summary>
    /// Removing...
    /// </summary>
    public const string history_import_removing = "history_import_removing";
    /// <summary>
    /// Imported sessions removed: {$count}.
    /// </summary>
    public const string history_import_removed = "history_import_removed";
    /// <summary>
    /// The imported sessions could not be removed. Please try again later.
    /// </summary>
    public const string history_import_remove_failed = "history_import_remove_failed";
    /// <summary>
    /// PC / Device Name (optional)
    /// </summary>
    public const string device_label_title = "device_label_title";
    /// <summary>
    /// Give this Playnite installation a friendly name to identify it on gamescrobbler.com (e.g., Gaming PC, Living Room, Steam Deck). Leave blank to omit.
    /// </summary>
    public const string device_label_description = "device_label_description";
    /// <summary>
    /// Optional label for this PC or device (max 50 characters)
    /// </summary>
    public const string device_label_tooltip = "device_label_tooltip";
    /// <summary>
    /// Device label must be {$count} characters or fewer.
    /// </summary>
    public const string device_label_too_long = "device_label_too_long";
    /// <summary>
    /// Already use GameScrobbler? Link this PC in your browser to sync with your existing account.
    /// </summary>
    public const string first_run_link_prompt = "first_run_link_prompt";
    /// <summary>
    /// Leaderboard
    /// </summary>
    public const string hub_social_leaderboard = "hub_social_leaderboard";
    /// <summary>
    /// You and your friends ranked by total playtime. Friends with a public Steam profile are listed whether or not they use GameScrobbler. Your total counts only Steam, plus Xbox when Xbox friends are listed.
    /// </summary>
    public const string hub_social_leaderboard_intro = "hub_social_leaderboard_intro";
    /// <summary>
    /// No friends to rank yet
    /// </summary>
    public const string hub_social_leaderboard_none = "hub_social_leaderboard_none";
    /// <summary>
    /// Friends with a public Steam profile appear here once their libraries are synced.
    /// </summary>
    public const string hub_social_leaderboard_none_hint = "hub_social_leaderboard_none_hint";
    /// <summary>
    /// You
    /// </summary>
    public const string hub_social_leaderboard_you = "hub_social_leaderboard_you";
    /// <summary>
    /// Attach a game list file
    /// </summary>
    public const string hub_chat_file_attach = "hub_chat_file_attach";
    /// <summary>
    /// Remove file
    /// </summary>
    public const string hub_chat_file_remove = "hub_chat_file_remove";
    /// <summary>
    /// Reading the file...
    /// </summary>
    public const string hub_chat_file_reading = "hub_chat_file_reading";
    /// <summary>
    /// {$count} games recognized, {$left} left out
    /// </summary>
    public const string hub_chat_file_ready = "hub_chat_file_ready";
    /// <summary>
    /// 1 game recognized, {$left} left out
    /// </summary>
    public const string hub_chat_file_ready_one = "hub_chat_file_ready_one";
    /// <summary>
    /// This file could not be read. Attach a CSV or Grouvee JSON export of up to 1 MB.
    /// </summary>
    public const string hub_chat_file_failed = "hub_chat_file_failed";
    /// <summary>
    /// No game in this file was recognized.
    /// </summary>
    public const string hub_chat_file_empty = "hub_chat_file_empty";
    /// <summary>
    /// Import this file.
    /// </summary>
    public const string hub_chat_file_import = "hub_chat_file_import";
    /// <summary>
    /// File attached
    /// </summary>
    public const string hub_chat_file_attached = "hub_chat_file_attached";
    /// <summary>
    /// The chat reads only the numbers, not the contents of the file.
    /// </summary>
    public const string hub_chat_file_privacy = "hub_chat_file_privacy";
    /// <summary>
    /// Shorten the question a little so that it can be sent with the file.
    /// </summary>
    public const string hub_chat_file_too_long = "hub_chat_file_too_long";
    /// <summary>
    /// Ask about this
    /// </summary>
    public const string hub_scope_ask = "hub_scope_ask";
    /// <summary>
    /// Find unplayed
    /// </summary>
    public const string hub_scope_unplayed = "hub_scope_unplayed";
    /// <summary>
    /// Save to list
    /// </summary>
    public const string hub_scope_save = "hub_scope_save";
    /// <summary>
    /// Name of the new list
    /// </summary>
    public const string hub_scope_list_name = "hub_scope_list_name";
    /// <summary>
    /// The list was created, but its games were not saved. Try again to add them to the same list.
    /// </summary>
    public const string hub_scope_save_retry = "hub_scope_save_retry";
    /// <summary>
    /// Choose a smaller group to ask about it or save it (up to {$count} games).
    /// </summary>
    public const string hub_scope_limit = "hub_scope_limit";
    /// <summary>
    /// Top played games in this period
    /// </summary>
    public const string hub_scope_top_played = "hub_scope_top_played";
    /// <summary>
    /// Games played in {$month}
    /// </summary>
    public const string hub_scope_month = "hub_scope_month";
    /// <summary>
    /// Help me understand this selection: {$title}. Use my actual recorded activity and explain any missing coverage.
    /// </summary>
    public const string hub_scope_prompt = "hub_scope_prompt";
    /// <summary>
    /// Brought into this chat
    /// </summary>
    public const string hub_scope_title = "hub_scope_title";
    /// <summary>
    /// Use this question
    /// </summary>
    public const string hub_scope_use_prompt = "hub_scope_use_prompt";
    /// <summary>
    /// Clear context
    /// </summary>
    public const string hub_scope_clear = "hub_scope_clear";
    /// <summary>
    /// Copy image
    /// </summary>
    public const string hub_copy_image = "hub_copy_image";
    /// <summary>
    /// Could not make the image. Please try again.
    /// </summary>
    public const string hub_error_image = "hub_error_image";
    /// <summary>
    /// Image
    /// </summary>
    public const string hub_picture_slide = "hub_picture_slide";
    /// <summary>
    /// Size
    /// </summary>
    public const string hub_picture_size = "hub_picture_size";
    /// <summary>
    /// Wide (16:9)
    /// </summary>
    public const string hub_picture_wide = "hub_picture_wide";
    /// <summary>
    /// Story (9:16)
    /// </summary>
    public const string hub_picture_story = "hub_picture_story";
    /// <summary>
    /// Post (4:5)
    /// </summary>
    public const string hub_picture_post = "hub_picture_post";
    /// <summary>
    /// Headline game
    /// </summary>
    public const string hub_picture_game = "hub_picture_game";
    /// <summary>
    /// Card with all figures
    /// </summary>
    public const string hub_picture_card = "hub_picture_card";
    /// <summary>
    /// My year
    /// </summary>
    public const string hub_picture_year = "hub_picture_year";
    /// <summary>
    /// My gaming so far
    /// </summary>
    public const string hub_picture_so_far = "hub_picture_so_far";
    /// <summary>
    /// Top games
    /// </summary>
    public const string hub_picture_top_games = "hub_picture_top_games";
    /// <summary>
    /// My months
    /// </summary>
    public const string hub_picture_months = "hub_picture_months";
    /// <summary>
    /// My Game Age
    /// </summary>
    public const string hub_picture_age = "hub_picture_age";
    /// <summary>
    /// Where I stand
    /// </summary>
    public const string hub_picture_standing = "hub_picture_standing";
    /// <summary>
    /// Gaming personality
    /// </summary>
    public const string hub_picture_personality = "hub_picture_personality";
    /// <summary>
    /// Share on {$site}
    /// </summary>
    public const string hub_share_on = "hub_share_on";
    /// <summary>
    /// Copy text for Discord
    /// </summary>
    public const string hub_share_discord = "hub_share_discord";
    /// <summary>
    /// My {$year} GS Play Report: {$hours}, {$games}, #1 {$title}. Get yours: {$link}
    /// </summary>
    public const string hub_share_discord_text = "hub_share_discord_text";
    /// <summary>
    /// My GS Play Report so far: {$hours} played all-time, #1 {$title}. Get yours: {$link}
    /// </summary>
    public const string hub_share_discord_quick = "hub_share_discord_quick";
    /// <summary>
    /// Challenge a friend
    /// </summary>
    public const string hub_share_challenge = "hub_share_challenge";
    /// <summary>
    /// Can you guess my number 1 game of {$year}? {$link}
    /// </summary>
    public const string hub_share_challenge_text = "hub_share_challenge_text";
    /// <summary>
    /// Fullscreen
    /// </summary>
    public const string hub_fullscreen = "hub_fullscreen";
    /// <summary>
    /// Exit fullscreen
    /// </summary>
    public const string hub_fullscreen_exit = "hub_fullscreen_exit";
    /// <summary>
    /// Handwriting font
    /// </summary>
    public const string hub_board_font = "hub_board_font";
    /// <summary>
    /// Copy caption
    /// </summary>
    public const string hub_dossier_caption = "hub_dossier_caption";
    /// <summary>
    /// My gaming case file is open, and the evidence is all over the board. {$link}
    /// </summary>
    public const string hub_dossier_caption_text = "hub_dossier_caption_text";
    /// <summary>
    /// Share profile
    /// </summary>
    public const string hub_profile_share = "hub_profile_share";
    /// <summary>
    /// Share your gaming profile
    /// </summary>
    public const string hub_profile_share_title = "hub_profile_share_title";
    /// <summary>
    /// Live link sharing is off
    /// </summary>
    public const string hub_profile_link_off = "hub_profile_link_off";
    /// <summary>
    /// The live page shows your archetype, game and playtime totals, achievements, streak, genres and top games. The link also grants read access to your library, recommendations and mind map. Live now-playing sharing is separate.
    /// </summary>
    public const string hub_profile_link_shows = "hub_profile_link_shows";
    /// <summary>
    /// Platform display
    /// </summary>
    public const string hub_stores = "hub_stores";
    /// <summary>
    /// Merged
    /// </summary>
    public const string hub_stores_merged = "hub_stores_merged";
    /// <summary>
    /// Combine direct and aggregated copies, such as those from Playnite, into one entry
    /// </summary>
    public const string hub_stores_merged_hint = "hub_stores_merged_hint";
    /// <summary>
    /// Separate
    /// </summary>
    public const string hub_stores_separate = "hub_stores_separate";
    /// <summary>
    /// Show direct and aggregated copies separately
    /// </summary>
    public const string hub_stores_separate_hint = "hub_stores_separate_hint";
    /// <summary>
    /// Direct only
    /// </summary>
    public const string hub_stores_direct = "hub_stores_direct";
    /// <summary>
    /// Prefer direct integrations when a game appears more than once
    /// </summary>
    public const string hub_stores_direct_hint = "hub_stores_direct_hint";
    /// <summary>
    /// Per platform
    /// </summary>
    public const string hub_stores_each = "hub_stores_each";
    /// <summary>
    /// Show a separate card for each platform with its own playtime
    /// </summary>
    public const string hub_stores_each_hint = "hub_stores_each_hint";
    /// <summary>
    /// {$store} via {$source}
    /// </summary>
    public const string hub_stores_via = "hub_stores_via";
    /// <summary>
    /// Kills
    /// </summary>
    public const string hub_match_kills = "hub_match_kills";
    /// <summary>
    /// Deaths
    /// </summary>
    public const string hub_match_deaths = "hub_match_deaths";
    /// <summary>
    /// Assists
    /// </summary>
    public const string hub_match_assists = "hub_match_assists";
    /// <summary>
    /// K/D ratio
    /// </summary>
    public const string hub_match_ratio = "hub_match_ratio";
    /// <summary>
    /// Outcome
    /// </summary>
    public const string hub_match_outcome = "hub_match_outcome";
    /// <summary>
    /// Victory
    /// </summary>
    public const string hub_match_victory = "hub_match_victory";
    /// <summary>
    /// Defeat
    /// </summary>
    public const string hub_match_defeat = "hub_match_defeat";
    /// <summary>
    /// Draw
    /// </summary>
    public const string hub_match_draw = "hub_match_draw";
    /// <summary>
    /// Mode
    /// </summary>
    public const string hub_match_mode = "hub_match_mode";
    /// <summary>
    /// Ranked
    /// </summary>
    public const string hub_match_ranked = "hub_match_ranked";
    /// <summary>
    /// Map
    /// </summary>
    public const string hub_match_map = "hub_match_map";
    /// <summary>
    /// Character
    /// </summary>
    public const string hub_match_character = "hub_match_character";
    /// <summary>
    /// Rounds
    /// </summary>
    public const string hub_match_rounds = "hub_match_rounds";
    /// <summary>
    /// Match ID
    /// </summary>
    public const string hub_match_id = "hub_match_id";
    /// <summary>
    /// Match data coverage
    /// </summary>
    public const string hub_stats_matches = "hub_stats_matches";
    /// <summary>
    /// Sessions with match data
    /// </summary>
    public const string hub_stats_matches_share = "hub_stats_matches_share";
    /// <summary>
    /// {$count} of {$total} sessions
    /// </summary>
    public const string hub_stats_matches_count = "hub_stats_matches_count";
    /// <summary>
    /// {$metric}: how it is calculated
    /// </summary>
    public const string hub_metric_open = "hub_metric_open";
    /// <summary>
    /// Total playtime can include history imported before tracking started. Timeline and recaps use recorded sessions, so their totals can differ.
    /// </summary>
    public const string hub_metric_lifetime = "hub_metric_lifetime";
    /// <summary>
    /// Editions are grouped into one game for library totals.
    /// </summary>
    public const string hub_metric_merge = "hub_metric_merge";
    /// <summary>
    /// With a platform selected, only the games you own there count, and only what was recorded there.
    /// </summary>
    public const string hub_metric_source = "hub_metric_source";
    /// <summary>
    /// The playtime of the sessions recorded in the last 7 days. A day starts at midnight UTC.
    /// </summary>
    public const string hub_metric_week = "hub_metric_week";
    /// <summary>
    /// The games in your library, including those that could not be identified.
    /// </summary>
    public const string hub_metric_games = "hub_metric_games";
    /// <summary>
    /// Every game with playtime, even if no session was recorded for it.
    /// </summary>
    public const string hub_metric_played = "hub_metric_played";
    /// <summary>
    /// The sessions that were recorded. Playtime from before tracking started has no sessions.
    /// </summary>
    public const string hub_metric_sessions = "hub_metric_sessions";
    /// <summary>
    /// Days in a row with at least one recorded session. A day starts at midnight UTC, and the current streak still counts if the last session was yesterday.
    /// </summary>
    public const string hub_metric_streak = "hub_metric_streak";
    /// <summary>
    /// Unlocked achievements and available achievements arrive separately. An unknown total means the data is incomplete, not that all achievements are unlocked.
    /// </summary>
    public const string hub_metric_achievements = "hub_metric_achievements";
    /// <summary>
    /// The share of achievements you unlocked, in games where the total is known.
    /// </summary>
    public const string hub_metric_completion = "hub_metric_completion";
    /// <summary>
    /// Unlocked achievements of the rarest tier. Those whose rarity is unknown are not counted.
    /// </summary>
    public const string hub_metric_ultra_rare = "hub_metric_ultra_rare";
    /// <summary>
    /// Only sessions with a measured length of up to 24 hours count. Playtime that was only noticed at a sync is left out here.
    /// </summary>
    public const string hub_metric_session_length = "hub_metric_session_length";
    /// <summary>
    /// The day of the week with the most playtime in recorded sessions. A day starts at midnight UTC.
    /// </summary>
    public const string hub_metric_favorite_day = "hub_metric_favorite_day";
    /// <summary>
    /// The game with the earliest known date since which you have owned it.
    /// </summary>
    public const string hub_metric_oldest_game = "hub_metric_oldest_game";
    /// <summary>
    /// How long the main stories take of the games you have not played on any platform. Games of unknown length are not counted.
    /// </summary>
    public const string hub_metric_backlog = "hub_metric_backlog";
    /// <summary>
    /// The one with the most playtime. Games that could not be identified are not counted.
    /// </summary>
    public const string hub_metric_top = "hub_metric_top";
    /// <summary>
    /// Account freshness
    /// </summary>
    public const string hub_metric_freshness = "hub_metric_freshness";
    /// <summary>
    /// Something looks wrong?
    /// </summary>
    public const string hub_metric_report = "hub_metric_report";
    /// <summary>
    /// Describe what is wrong, copy the details and send them to {$address}. Nothing is sent automatically.
    /// </summary>
    public const string hub_metric_report_hint = "hub_metric_report_hint";
    /// <summary>
    /// What is wrong?
    /// </summary>
    public const string hub_metric_question = "hub_metric_question";
    /// <summary>
    /// Copy details
    /// </summary>
    public const string hub_metric_report_copy = "hub_metric_report_copy";
    /// <summary>
    /// Describe what is wrong first.
    /// </summary>
    public const string hub_metric_report_empty = "hub_metric_report_empty";
    /// <summary>
    /// Content
    /// </summary>
    public const string hub_account_content = "hub_account_content";
    /// <summary>
    /// Show adult images (I am 18 or older)
    /// </summary>
    public const string hub_adult_images = "hub_adult_images";
    /// <summary>
    /// Art of games with explicit adult content is hidden by default. Turn this on only if you are at least 18. Covers from your Playnite library are always shown.
    /// </summary>
    public const string hub_adult_images_hint = "hub_adult_images_hint";
    /// <summary>
    /// While it is on, anyone with the link can see your public page and share links. Turning it off hides all of them at once.
    /// </summary>
    public const string hub_profile_effect = "hub_profile_effect";
    /// <summary>
    /// Connect a web account before you turn on your public profile.
    /// </summary>
    public const string hub_profile_web_account = "hub_profile_web_account";
    /// <summary>
    /// No email address yet
    /// </summary>
    public const string hub_account_email_none = "hub_account_email_none";
    /// <summary>
    /// Verified
    /// </summary>
    public const string hub_account_email_verified = "hub_account_email_verified";
    /// <summary>
    /// Not verified yet
    /// </summary>
    public const string hub_account_email_unverified = "hub_account_email_unverified";
    /// <summary>
    /// Theme
    /// </summary>
    public const string hub_playing_theme = "hub_playing_theme";
    /// <summary>
    /// Transparent
    /// </summary>
    public const string hub_playing_transparent = "hub_playing_transparent";
    /// <summary>
    /// Card
    /// </summary>
    public const string hub_playing_card = "hub_playing_card";
    /// <summary>
    /// Compact
    /// </summary>
    public const string hub_playing_compact = "hub_playing_compact";
    /// <summary>
    /// Copy HTML
    /// </summary>
    public const string hub_playing_copy_html = "hub_playing_copy_html";
    /// <summary>
    /// Copy BBCode for forums
    /// </summary>
    public const string hub_playing_copy_bbcode = "hub_playing_copy_bbcode";
    /// <summary>
    /// Copy JSON link
    /// </summary>
    public const string hub_playing_copy_json = "hub_playing_copy_json";
    /// <summary>
    /// Last used: {$time}
    /// </summary>
    public const string hub_account_apps_used = "hub_account_apps_used";
    /// <summary>
    /// Not used yet
    /// </summary>
    public const string hub_account_apps_unused = "hub_account_apps_unused";
    /// <summary>
    /// Stay connected: yes
    /// </summary>
    public const string hub_account_apps_stay = "hub_account_apps_stay";
    /// <summary>
    /// Stay connected: no
    /// </summary>
    public const string hub_account_apps_leave = "hub_account_apps_leave";
    /// <summary>
    /// Verified
    /// </summary>
    public const string hub_account_apps_verified = "hub_account_apps_verified";
    /// <summary>
    /// No apps have access to your account.
    /// </summary>
    public const string hub_account_apps_none = "hub_account_apps_none";
    /// <summary>
    /// Apps could not be loaded.
    /// </summary>
    public const string hub_account_apps_failed = "hub_account_apps_failed";
    /// <summary>
    /// You can end an app's access on the website, which stops it right away. Anything it already wrote to your account stays.
    /// </summary>
    public const string hub_account_apps_end = "hub_account_apps_end";
    /// <summary>
    /// Games you have hidden are not counted.
    /// </summary>
    public const string hub_metric_hidden = "hub_metric_hidden";
    /// <summary>
    /// This figure is always for all time, whatever period is selected.
    /// </summary>
    public const string hub_metric_all_time = "hub_metric_all_time";
    /// <summary>
    /// Only what happened in the selected period counts.
    /// </summary>
    public const string hub_metric_in_period = "hub_metric_in_period";
    /// <summary>
    /// This is not the playtime within the selected period, but the playtime of all time of the games with a session recorded in it. Games that could not be identified always count. If there is no session in the period, all games count.
    /// </summary>
    public const string hub_metric_playtime_period = "hub_metric_playtime_period";
    /// <summary>
    /// The games with playtime and a session recorded in the selected period. Games that could not be identified always count. If there is no session in the period, all games with playtime count.
    /// </summary>
    public const string hub_metric_played_period = "hub_metric_played_period";
    /// <summary>
    /// Only achievements unlocked in the selected period count. The number of available achievements is for all time.
    /// </summary>
    public const string hub_metric_achievements_period = "hub_metric_achievements_period";
    /// <summary>
    /// The achievements unlocked in the selected period are divided by all available achievements of your games, so the figure is small for a short period.
    /// </summary>
    public const string hub_metric_completion_period = "hub_metric_completion_period";
    /// <summary>
    /// The share of the sessions recorded by Overwolf that have match details.
    /// </summary>
    public const string hub_metric_matches = "hub_metric_matches";
}
