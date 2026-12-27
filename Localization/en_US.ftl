# ── Section 1: Installation ID ──
install_id_section_title = Installation ID
install_id_description = Your unique plugin installation identifier, used to link your account.
install_id_copy_hint = Click the ID above to copy it to your clipboard.
install_id_copy_tooltip = Click to copy ID to clipboard

# ── Section 2: Theme & Dashboard ──
theme_section_title = Theme & Dashboard
theme_description = Theme of the web dashboard. The native dashboard follows your Playnite theme.
dashboard_interface_description = Choose which dashboard Game Scrobbler opens in Playnite.
dashboard_interface_web = Web dashboard: the full Game Scrobbler hub, with charts and insights. Needs an internet connection.
dashboard_interface_native = Native dashboard: the hub in your Playnite theme, with your synced stats, library, lists and achievements. Needs an internet connection.
new_dashboard_experience_label = New Dashboard Experience
new_dashboard_experience_tooltip = Enable the new dashboard experience with enhanced features

# ── Section 3: Account Linking ──
account_linking_section_title = Account Linking
link_on_website_button = Link Account on Website
manual_token_separator = or enter your token manually
link_account_button = Link Account
disconnect_account_button = Disconnect Account
disconnect_account_tooltip = Disconnects your account from GameScrobbler. Your game data is kept on the server.
disconnect_dialog_title = Disconnect Account
disconnect_dialog_body =
    Disconnect your account? Your game data will be kept on the server.
    You can re-link anytime.
disconnect_no_account = No account is currently linked.
status_disconnected = Account disconnected.
status_token_expired = Token expired — click "Open website to link" to get a new one.
token_countdown_format = Token expires in ~{ $minutes }:{ $seconds }
token_expired_dialog_title = Token Expired
token_expired_dialog_body =
    Your link token has expired.

    Would you like to open the linking page to get a new one?
link_success_dialog_title = Account Linking Success
link_success_dialog_body =
    Account successfully linked!
    User ID: { $userId }
link_failed_dialog_title = Account Linking Failed
link_failed_retry_dialog_title = Account Linking Failed — Retry?
link_failed_retries_body =
    Account linking failed after multiple attempts:
    { $error }

    Please try again later.
link_failed_network_body =
    Account linking failed due to a network error:
    { $error }

    Would you like to retry?
link_failed_body = Account linking failed: { $error }

# ── Section 4: Sync Settings ──
sync_settings_section_title = Sync Settings
library_sync_label = Library Sync:

# ── Section 5: Notifications ──
notifications_section_title = Notifications
show_update_notifications_label = Show version update notifications
show_important_notifications_label = Show important notifications from GameScrobbler

# ── Section 6: Privacy Controls ──
privacy_section_title = Privacy Controls
disable_sentry_label = Disable error reporting (Sentry)
disable_posthog_label = Disable analytics (PostHog)
disable_scrobbling_label = Disable game activity tracking (Scrobbling)
scrobbling_disabled_warning = You will not be able to benefit from features that rely on session data

# ── Section 7: Danger Zone ──
danger_zone_section_title = Danger Zone
danger_zone_warning = Please only use this option if you want to delete your Playnite data in the GameScrobbler servers. After your delete request you cannot continue using the GameScrobbler addon without opting in again.
delete_my_data_button = Delete My Data
opt_back_in_button = Opt Back In

# ── Account Linking: Additional UI strings ──
account_linking_hint_prefix = Link your plugin to your GS account to own and persist your data. Visit
account_linking_hint_suffix =  to get started.
status_label = Status:
connection_status_connected = Connected to GameScrobbler
connection_status_disconnected = Disconnected
connection_status_opted_out = Opted Out
linking_in_progress = Linking...
open_website_to_link_tooltip = Opens gamescrobbler.com in your browser to link your account automatically
token_input_tooltip = Enter your account linking token here

# ── Install Token & Diagnostics ──
token_status_active = ✓ Token: Active
token_status_pending = ⚠ Token: Pending registration
pending_scrobbles_format = { $count } scrobbles queued — will retry automatically
dropped_scrobbles_format = { $count } scrobbles lost due to server errors

# ── Sync Status ──
never_synced = Never synced
last_synced_format = Last synced: { $count } games · { $time }

# ── Elapsed Time ──
elapsed_just_now = just now
elapsed_minutes_format = { $count } minutes ago
elapsed_hours_format = { $count } hours ago
elapsed_days_format = { $count } days ago
remaining_less_than_minute = less than a minute
remaining_minutes_format = { $count } minutes
remaining_hours_minutes_format = { $hours } hours { $minutes } minutes
remaining_hours_format = { $count } hours

# ── Notification Tooltips ──
show_update_notifications_tooltip = Show a notification in Playnite when a new plugin version is available
show_important_notifications_tooltip = Show notifications about important updates and announcements

# ── Privacy Tooltips ──
disable_sentry_tooltip = Prevents sending crash reports and diagnostic data to improve the plugin
disable_posthog_tooltip = Prevents sending anonymous usage analytics to help improve the plugin
disable_scrobbling_tooltip = Prevents scrobbling of your game playing activity
opt_back_in_tooltip = Re-enable the plugin and resume syncing

# ── Clipboard ──
copied_to_clipboard = Text copied to clipboard!
copied_dialog_title = Success
copy_failed_format = Failed to copy text: { $error }
open_url_failed_format = Failed to open URL: { $error }
error_dialog_title = Error

# ── Delete My Data Dialogs ──
delete_confirm_body =
    Are you sure you want to delete all your data from GameScrobbler servers?

    This will:
    • Remove your library, sessions, and achievements from our servers
    • Disable all plugin features
    • Require you to opt in again to resume using the plugin

    This action cannot be undone.
delete_confirm_title = Delete My Data
delete_final_body = Are you absolutely sure? Your data will be permanently deleted from the GameScrobbler servers.
delete_final_title = Final Confirmation
deleting_in_progress = Deleting...

# ── Opt Back In Dialog ──
opt_back_in_confirm_body =
    Re-enable the GameScrobbler plugin?

    You will need to restart Playnite for all features to resume.
opt_back_in_confirm_title = Opt Back In

# ── Account Linking: Status Messages ──
please_enter_token = Please enter a token
verifying_token = Verifying token...
link_success = Successfully linked account!
network_error_retry_format = { $error } Click "Link Account" to retry.
error_retry_format = Error: { $error } Click "Link Account" to retry.
error_format = Error: { $error }
unknown_linking_error = Unknown error occurred during linking
linking_error_format = Error during linking: { $error }
network_error = Network error — could not reach the server. Please try again.
unlink_failed = Failed to disconnect account.
already_linked_body =
    Account is already linked to User ID: { $userId }

    Do you want to link to a different account?
already_linked_title = Account Already Linked

# ── Data Deletion: Status Messages ──
deleting_requesting = Requesting data deletion...
delete_success = Your data has been deleted. The plugin is now disabled.
delete_rate_limited = Too many deletion requests. Please wait 15 minutes and try again.
delete_failed = Failed to request data deletion. Please try again later.
delete_error = An error occurred. Please try again later.
opt_back_in_success = Plugin re-enabled. Please restart Playnite to resume syncing.
opt_back_in_rate_limited = Too many attempts. Please wait and try again.
opt_back_in_failed = Failed to re-enable. Please restart Playnite to try again.
opt_back_in_requesting = Re-enabling...
opt_back_in_error = An error occurred. Please restart Playnite to try again.

# ── Opted-out dashboard ──
opted_out_title = Tracking is off
opted_out_body = You opted out of Game Scrobbler. Your Playnite library, sessions, and achievements were deleted from our servers, and this dashboard no longer loads any stats.
opted_out_hint = Nothing is being synced. You can opt back in whenever you want.
opted_out_restart_title = Restart Playnite to continue
opted_out_restart_body = Game Scrobbler is on again. Close and reopen Playnite to restore the dashboard and start syncing.

# ── URI Handler ──
invalid_linking_token = Invalid linking token received.
unexpected_uri_error_format = Unexpected error processing URI request: { $error }

# ── Library Sync Messages ──
sync_completed = Library sync completed.
sync_up_to_date = Library is already up to date.
sync_cooldown_format = Library was already synced recently. Try again in { $time }.
sync_cooldown_generic = Library was already synced recently. Please try again later.
sync_failed = Library sync failed. Check logs for details.
sync_error = Library sync encountered an error.

# ── Menu Items ──
menu_sync_library = Sync Library Now
menu_open_dashboard = Open Dashboard
menu_open_settings = Open Settings
menu_game_stats = Game Scrobbler Stats
sidebar_quick_actions = Game Scrobbler Actions

# ── Game Stats Dialog ──
game_stats_playtime = Playtime: { $hours } h
game_stats_play_count = Times played: { $count }
game_stats_completion = Completion status: { $status }
game_stats_achievements = Achievements: { $unlocked } of { $total }
game_stats_not_synced = Game Scrobbler has no data for this game yet. It appears after the next library sync.
game_stats_unavailable = Game Scrobbler could not load the stats for this game. Please try again later.

# ── Native Dashboard ──
native_dashboard_total_playtime = Total playtime
native_dashboard_games = Games
native_dashboard_games_played = Games played
native_dashboard_sessions = Play sessions
native_dashboard_streak = Current streak (days)
native_dashboard_achievements = Achievements unlocked
native_dashboard_activity = Playtime in the last 14 days
native_dashboard_no_activity = No play sessions in the last 14 days.
native_dashboard_most_played = Most played
native_dashboard_genres = Top genres
native_dashboard_by_source = Playtime by library
native_dashboard_scope = Synced stats from Game Scrobbler, across every platform on your account. Days are in UTC.
native_dashboard_failed = Could not load your stats from Game Scrobbler. Check your internet connection, then select Refresh.
native_dashboard_loading = Loading your stats...
native_dashboard_refresh = Refresh
native_dashboard_under_a_minute = < 1 min
native_dashboard_minutes = { $minutes } min
native_dashboard_hours = { $hours } h
native_dashboard_hours_minutes = { $hours } h { $minutes } min

# ── Native Hub Pages ──
hub_percent = { $value }%
hub_tab_home = Home
hub_tab_universe = Universe
hub_tab_timeline = Timeline
hub_tab_wrapped = Wrapped
hub_tab_dossier = Dossier
hub_tab_roast = Roast
hub_tab_chat = Chat
hub_tab_recommendations = Recommendations
hub_tab_library = Library
hub_tab_lists = Lists
hub_tab_achievements = Achievements
hub_tab_stats = Stats
hub_tab_atlas = Atlas
hub_tab_social = Social
hub_tab_settings = Account settings
hub_filter_all = All
hub_filter_platform = Platform
hub_filter_show = Show
hub_filter_status = Status
hub_filter_sort = Sort by
hub_filter_list = List
hub_filter_rarity = Rarity
hub_filter_period = Period
hub_filter_mood = Mood
hub_filter_time = Time available
hub_filter_year = Year
hub_period_all = All time
hub_period_year = Last 365 days
hub_period_month = Last 30 days
hub_period_week = Last 7 days
hub_sort_playtime = Playtime
hub_sort_name = Name
hub_sort_last_played = Last played
hub_sort_recently_added = Recently added
hub_sort_score = Critic score
hub_sort_list_order = List order
hub_status_not_started = Not started
hub_status_in_progress = In progress
hub_status_beaten = Beaten
hub_status_completed = Completed
hub_status_shelved = Shelved
hub_status_dropped = Dropped
hub_rarity_ultra_rare = Ultra rare
hub_rarity_rare = Rare
hub_rarity_uncommon = Uncommon
hub_rarity_common = Common
hub_mood_relaxing = Relaxing
hub_mood_challenging = Challenging
hub_mood_short = Short
hub_mood_long = Long
hub_action_favorite = Add to favorites
hub_action_unfavorite = Remove from favorites
hub_action_hide = Hide
hub_action_unhide = Unhide
hub_action_remove = Remove
hub_action_complete = Mark completed
hub_action_wishlist = Add to wishlist
hub_generate = Generate new
hub_generating = Generating. This can take a few minutes...
hub_search = Search
hub_search_hint = Search by game name
hub_previous = Previous
hub_next = Next
hub_page_position = { $first } to { $last } of { $total }
hub_web_version = Web version
hub_native_version = Native version
hub_chat_send = Send
hub_chat_hint = Ask about your games
hub_chat_new = New conversation
hub_chat_failed = Game Scrobbler could not answer. If you have not used the AI features before, open the web version to accept the AI terms first.
hub_empty = Nothing to show yet.
hub_error_ai_consent = This feature uses AI and needs your consent. Select Web version to read and accept the terms, then come back.
hub_error_library_empty = There are no played games in your synced library yet.
hub_error_rate_limited = Too many requests. Wait a moment, then select Refresh.
hub_error_change_failed = The change could not be saved. Please try again.
hub_error_generation_failed = The generation failed. Please try again.
hub_error_generation_slow = The generation is taking longer than usual. Select Refresh in a few minutes.
hub_home_recent_sessions = Latest sessions
hub_play_next_title = Play next from your library
hub_main_story = Main story: { $time }
hub_session_active = Playing now
hub_event_game_added = Added to library
hub_event_first_played = First played
hub_event_achievement = Achievement
hub_library_unplayed = Unplayed
hub_library_recently_added = Recently added
hub_library_favorites = Favorites
hub_library_hidden = Hidden
hub_library_empty = No games match these filters.
hub_library_achievements = { $unlocked } of { $total } achievements
hub_library_last_played = Last played { $date }
hub_lists_none = You have no lists yet. Select Web version to create one.
hub_lists_empty = No games in this list match these filters.
hub_achievements_latest = Latest unlocks
hub_achievements_by_game = By game
hub_achievements_by_rarity = By rarity
hub_achievements_by_month = By month
hub_achievements_showcase = Rarest
hub_achievements_completion = Achievement completion
hub_achievements_ultra_rare = Ultra rare unlocked
hub_achievements_rarest = Rarest: { $name }
hub_stats_by_month = Playtime by month
hub_stats_themes = Themes
hub_stats_companies = Developers and publishers
hub_stats_franchises = Franchises
hub_stats_modes = Game modes
hub_stats_perspectives = Perspectives
hub_stats_engines = Engines
hub_stats_release_years = Games by release year
hub_stats_achievement_years = Achievements by year
hub_stats_completion = Story completion
hub_stats_halfway = Past halfway
hub_stats_overplayed = Beyond the story
hub_stats_almost_done = Almost done
hub_stats_longest_streak = Longest streak (days)
hub_stats_average_session = Average session
hub_stats_longest_session = Longest session
hub_stats_favorite_day = Most played weekday
hub_stats_oldest_game = First game added
hub_ai_picks_title = AI picks
hub_ai_none = Nothing has been generated yet.
hub_dossier_notes = Notes
hub_wrapped_new_games = New games
hub_wrapped_personality = Your gaming personality
hub_wrapped_story = Your year
hub_atlas_countries = Countries
hub_atlas_worlds = Fictional worlds
hub_atlas_eras = Eras
hub_atlas_pending = { $count } games are still being placed. Refresh later to see them.
hub_social_friends = Friends
hub_social_leaderboard = Leaderboard
hub_social_discovery = Games your friends play
hub_social_servers = Discord servers
hub_social_accounts = Linked accounts
hub_social_you = { $name } (you)
hub_social_average = { $time } on average
hub_social_shared = { $count } games in common
hub_social_empty = Nothing to show. Select Web version to connect Steam, Xbox or Discord.

# ── Library Sync Operation ──
sync_operation_name = Game Scrobbler library sync
sync_in_progress = Syncing library...

# -- Section: ported from main (Playnite 10) --
confirm_linking_title = Confirm Account Linking
confirm_linking_body =
    A website is requesting to link this Playnite installation to a GameScrobbler account.

    Only continue if you just clicked "Link Playnite" on gamescrobbler.com yourself.
invalid_user_id_format = Invalid user ID format received from server
identity_changed_during_request = The installation changed or was disabled during this request. Please try again.
delete_no_token = Couldn't reach GameScrobbler to authorize the deletion. Check your internet connection and try again.
delete_already_done = Your data has already been deleted. The plugin is now disabled.
delete_auth_failed = This installation couldn't be verified. Reconnect your account, then try deleting again.
data_unreadable = Game Scrobbler could not read its saved data and is disabled for this session. The file was left untouched at { $path } so it can be repaired or removed.
dashboard_profile_failed = Game Scrobbler could not open a private browser profile for the dashboard, so it was not loaded. Restart Playnite to try again.
