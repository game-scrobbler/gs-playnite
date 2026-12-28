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
native_dashboard_no_activity = No play sessions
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
hub_tab_social = Social
hub_tab_settings = Account settings
hub_filter_all = All
hub_filter_platform = Platform
hub_filter_show = Show
hub_filter_status = Status
hub_filter_sort = Sort by
hub_filter_list = List
hub_filter_layout = Layout
hub_layout_covers = Covers
hub_open_game = View game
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
hub_chat_failed = Game Scrobbler could not answer. Please try again.
hub_empty = Nothing to show yet.
hub_error_ai_consent = This feature uses AI and needs your consent. Select Generate new to read the terms.
hub_error_library_empty = There are no played games in your synced library yet.
hub_error_rate_limited = Too many requests. Wait a moment, then select Refresh.
hub_error_change_failed = The change could not be saved. Please try again.
hub_error_generation_failed = The generation failed. Please try again.
hub_error_generation_slow = The generation is taking longer than usual. Select Refresh in a few minutes.
hub_home_recent_sessions = Latest sessions
hub_home_no_playtime = Play a game, and your playtime, sessions and most played games show up here.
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
hub_library_not_played = Not played
hub_library_unmatched = Not matched to a known game
hub_library_favorite = Favorite
hub_library_options = More options
hub_library_editions = { $count } editions owned
hub_library_critics = Critics: { $score } of 100
hub_library_empty = No games match these filters.
hub_library_achievements = { $unlocked } of { $total } achievements
hub_library_last_played = Last played { $date }
hub_lists_none = You have no lists yet.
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
hub_social_friends = Friends
hub_social_leaderboard = Leaderboard
hub_social_discovery = Games your friends play
hub_social_servers = Discord servers
hub_social_accounts = Linked accounts
hub_social_you = { $name } (you)
hub_social_average = { $time } on average
hub_social_shared = { $count } games in common
hub_social_empty = Nothing to show. Connect Steam or Discord under Account settings first.
hub_error_not_available = This is not available for your account. If you have not linked a Game Scrobbler account yet, do that in the plugin settings first.
hub_error_copy = Could not copy, because another program is using the clipboard. Please try again.
hub_error_download = The file could not be downloaded. Please try again.
hub_error_save = The file could not be saved there. Choose another folder.
hub_nothing_saved = Nothing was saved.
hub_back = Back
hub_cancel = Cancel
hub_save = Save
hub_saved = Saved.
hub_add = Add
hub_edit = Edit
hub_create = Create
hub_delete = Delete
hub_copy = Copy text
hub_copied = Copied.
hub_connect = Connect
hub_opened_browser = Opened in your browser. Select Refresh when you are done there.
hub_move_up = Move up
hub_move_down = Move down
hub_none = Not set
hub_on = On
hub_off = Off
hub_turn_on = Turn on
hub_turn_off = Turn off
hub_playing_since = Since { $time }
hub_game_yours = Your status and rating
hub_game_rating = Your rating (1 to 10)
hub_game_play_count = Times played
hub_game_main_story = Main story
hub_game_completionist = Completionist
hub_game_community = Average player
hub_game_in_list = In this list
hub_game_public_page = Open game page
hub_deals = Deals
hub_deals_none = There are no deals for games in your library right now.
hub_deals_regular = Regular price { $price }
hub_deals_best = Lowest price so far
hub_deals_open = Open store
hub_universe_group = Group by
hub_universe_genres = Genres
hub_universe_libraries = Libraries
hub_universe_devices = Game platforms
hub_universe_unplayed = These groups are made from the games you have played. Genres and Libraries also show the games you have not played yet.
hub_universe_hint = Larger circles mean more playtime. Point at a circle for its name, or select it to open it.
hub_stats_playtime_spread = Games by playtime
hub_stats_backlog = Backlog
hub_stats_release_playtime = Playtime by release year
hub_bucket_under = Under { $time }
hub_bucket_over = Over { $time }
hub_bucket_range = { $from } to { $to }
hub_chat_history = Saved conversations
hub_chat_current = Current conversation
hub_chat_more = More questions
hub_chat_prompt_kind = What kind of gamer am I?
hub_chat_prompt_three_words = Describe my gaming personality in 3 words
hub_chat_prompt_about_me = What does my library say about me?
hub_chat_prompt_impressive = What is the most impressive thing in my library?
hub_chat_prompt_rarest = Which of my achievements are rarest?
hub_chat_prompt_brag = Write a brag-worthy summary of my gaming stats
hub_chat_prompt_genre = What genre do I play most?
hub_chat_prompt_top_games = What are my top 5 most-played games?
hub_chat_prompt_genre_hours = How many hours have I sunk into my top genre?
hub_chat_prompt_overlooked = Recommend something I might have overlooked
hub_chat_prompt_next = What games should I play next from my library?
hub_chat_prompt_not_owned = Suggest games I don't own that match my taste
hub_chat_prompt_patterns = What patterns do you see in my gaming habits?
hub_chat_prompt_finish_or_not = Do I tend to finish games or abandon them?
hub_chat_prompt_casual = Am I a casual or hardcore gamer based on my data?
hub_chat_prompt_recent = Which games have I played the most recently?
hub_chat_prompt_era = What era of games dominates my library?
hub_chat_prompt_should_finish = Which games should I finally finish?
hub_chat_prompt_hidden_gems = What hidden gems are buried in my library?
hub_chat_prompt_review = Give me an honest review of my gaming habits
hub_chat_none = There are no saved conversations.
hub_chat_delete_confirm = Delete the conversation "{ $title }"? This cannot be undone.
hub_consent_title = One-time consent for the AI features
hub_consent_shared = What we share with the AI:
hub_consent_shared_library = Game names, playtime, genres, and other library metadata
hub_consent_shared_achievements = Achievement data (if available)
hub_consent_shared_name = Your display name, but not your email address or account IDs
hub_consent_privacy = Your gaming data is sent to OpenAI through Vercel's AI gateway to generate your result. We store results and chats on our servers until they are replaced or deleted. We never sell your data, and we do not use it to train AI models. You can revoke consent at any time in your settings. This does not delete existing AI data. In Chat you can permanently delete saved chats. To permanently delete all your AI data, use "Delete My Data" in your settings; this also deletes your account and gaming data.
hub_consent_scope = This is a one-time consent. All AI features will be unlocked.
hub_consent_agree = I agree, unlock AI features
hub_consent_given = You have agreed to the AI terms below.
hub_consent_not_given = You have not agreed to the AI terms below, so the AI features are locked.
hub_consent_withdraw = Withdraw consent
hub_consent_withdraw_confirm = Withdraw your consent? The AI features are locked until you agree again. Existing AI texts and chats are kept.
hub_share_create = Create public link
hub_share_create_confirm = Create a public link? Anyone who has it can see this Wrapped until you stop sharing it.
hub_share_copy = Copy link
hub_share_open = Open in browser
hub_share_show_name = Show my name
hub_share_hide_name = Hide my name
hub_share_stop = Stop sharing
hub_share_stop_confirm = Stop sharing? The public link stops working.
hub_share_save_card = Save image
hub_lists_new = New list
hub_lists_edit = Edit list
hub_lists_description = Description
hub_lists_name_missing = Enter a name first.
hub_lists_delete_confirm = Delete the list "{ $name }"? This cannot be undone.
hub_lists_add_game = Add a game
hub_lists_added = Added { $title }.
hub_lists_search_hint = Search for a game to add it to this list.
hub_lists_not_found = No games found.
hub_lists_note = Note
hub_lists_finish_hint = Choose how you finished this game. It then leaves the list.
hub_import = Import
hub_import_wishlists = Wishlists of your connected accounts
hub_import_wishlist = { $platform } wishlist
hub_import_no_accounts = No Steam or GOG account is connected.
hub_import_file = Import a file
hub_import_format = Exported from
hub_import_generic = Other (CSV or JSON)
hub_import_choose = Choose file
hub_import_no_file = No file was chosen.
hub_import_too_large = The file is empty or larger than 1 MB.
hub_import_unreadable = The file could not be read.
hub_import_preview = Preview import
hub_import_apply = Import these games
hub_import_apply_hint = Nothing has been changed yet. Only games that were found are added.
hub_import_matched = { $matched } of { $total } games found
hub_import_found = Found
hub_import_not_found = Not found
hub_import_new = New games
hub_import_present = Already in the list
hub_import_username = User name
hub_import_key = Web API key
hub_disconnect = Disconnect
hub_disconnect_confirm = Disconnect { $name }? Data that was already synced is kept.
hub_disconnect_delete = Disconnect and delete data
hub_disconnect_delete_confirm = Disconnect { $name } and delete everything synced from it? This cannot be undone.
hub_social_refresh = Refresh friends
hub_social_coop = Co-op planner
hub_social_both = Games in common
hub_social_your_time = You: { $time }
hub_coop_hint = Add 2 to { $max } friends to see games that all of you own.
hub_coop_full = You can select up to { $max } friends.
hub_coop_games = Games for { $count } players
hub_coop_none = No multiplayer games in common were found.
hub_coop_online = Online co-op
hub_coop_players = Up to { $count } players
hub_coop_fits = Fits your group
hub_coop_selected = Selected
hub_account_connected = Connected accounts
hub_account_public_page = Public page
hub_account_now_playing = Now playing
hub_account_ai = AI features
hub_account_data = Your data
hub_account_none = No accounts are connected.
hub_account_more = Connect more
hub_account_all_connected = There is nothing else to connect.
hub_account_connect_hint = You sign in to a platform on its own website, so Connect opens Game Scrobbler in your browser.
hub_account_error = Last sync failed
hub_account_synced = Synced { $time }
hub_account_sync = Sync now
hub_account_label = Name shown for this account
hub_account_privacy = Who can see it
hub_account_primary = This is your main account, so it cannot be disconnected.
hub_privacy_public = Everyone
hub_privacy_friends = Friends only
hub_privacy_private = Only me
hub_profile_handle_title = Your page address
hub_profile_handle = Handle (gamescrobbler.com/@handle)
hub_profile_change_confirm = Change your handle? Links to @{ $handle } stop working.
hub_profile_release = Give up handle
hub_profile_release_confirm = Give up @{ $handle }? Links to it stop working, and someone else can take it later.
hub_profile_taken = This handle is taken.
hub_profile_length = A handle needs { $min } to { $max } characters.
hub_profile_invalid = This handle cannot be used. Try letters and numbers only.
hub_profile_off = Your public page is off. It can only be turned on from the website.
hub_profile_turn_on = Open website settings
hub_profile_sections = What your public page shows
hub_profile_indexing = Appear in search engines
hub_playing_share = Share what I am playing
hub_playing_share_hint = Anyone with the link can see the game you are playing.
hub_playing_copy_image = Copy image link
hub_playing_copy_markdown = Copy Markdown
hub_playing_rotate = Replace link
hub_playing_rotate_confirm = Replace the link? Everywhere you used the old one, it stops working.
hub_data_wishlist = Wishlist history
hub_data_wishlist_hint = Keeps a record of when games were added to and removed from your wishlist.
hub_data_export = Export
hub_data_export_hint = Save a copy of your Game Scrobbler data as a JSON file.
hub_data_export_save = Save my data
hub_data_delete_hint = To delete your data, use Delete My Data in the plugin settings.
hub_filter_measure = Count by
hub_filter_month = Month
hub_layout_calendar = Calendar
hub_more = + { $count } more
hub_show_more = Show more
hub_table_all = Show all { $count }
hub_other = Other
hub_games_count = { $count } games
hub_any_time = Any
hub_ago_now = Just now
hub_ago_minutes = { $count } min ago
hub_ago_hours = { $count } h ago
hub_ago_today = Today
hub_ago_yesterday = Yesterday
hub_ago_days = { $count } days ago
hub_day_today = Today, { $date }
hub_day_yesterday = Yesterday, { $date }
hub_error_changed_elsewhere = This was changed on another device in the meantime. Select Refresh, then try again.
hub_queue = Play queue
hub_queue_empty = Your queue is empty. Add games from their page or menu.
hub_queue_add = Add to queue
hub_queue_remove = Remove from queue
hub_queue_full = The queue holds up to { $max } games.
hub_queue_added = Added { $title } to your queue.
hub_tonight = What to play tonight
hub_tonight_hint = Suggestions from your own library that fit your time and mood.
hub_home_customize = Customize
hub_home_customize_hint = Choose what this page shows. This also applies to the website.
hub_home_continue = Continue playing
hub_home_activity = Your year of play
hub_home_breakdowns = Genres and platforms
hub_home_facts = Fun facts
hub_library_none_title = Your library is empty
hub_library_none = Select Sync library above, or connect a platform under Account settings.
hub_persona_completionist = The Completionist
hub_persona_completionist_text = You don't just play games, you conquer them.
hub_persona_explorer = The Explorer
hub_persona_explorer_text = Every genre is an invitation. Your library knows no boundaries.
hub_persona_specialist = The Specialist
hub_persona_specialist_text = Few games, deep mastery. Quality over quantity, always.
hub_persona_dedicated = The Dedicated
hub_persona_dedicated_text = Gaming isn't a hobby, it's a lifestyle. Always online.
hub_persona_collector = The Collector
hub_persona_collector_text = Your backlog is legendary. So many games, so little time.
hub_persona_loyalist = The Loyalist
hub_persona_loyalist_text = You know what you like and you stick to it.
hub_persona_gamer = The Gamer
hub_persona_gamer_text = A well-rounded player with diverse tastes.
hub_insight_genre = You have spent { $time } in { $genre } games.
hub_insight_total = You have played { $time } across { $count } games.
hub_insight_session = Your average session lasts { $time }.
hub_insight_streak = You are on a { $count }-day streak. Keep it going.
hub_tile_played = { $count } played
hub_tile_best = Best: { $count }
hub_tile_of = Of { $total }
hub_tile_ultra_rare = { $count } ultra rare
hub_tile_backlog = Backlog
hub_tile_backlog_note = To finish the main stories
hub_tile_genre = Top genre
hub_tile_franchise = Top franchise
hub_share_of_playtime = { $percent } of your playtime
hub_fact_depth = Library explored
hub_fact_depth_text = You have played { $played } of { $total } games
hub_convert_title = What { $time } could have been
hub_convert_matches = Soccer matches
hub_convert_films = Feature films
hub_convert_marathons = Marathons
hub_convert_flights = Long-haul flights
hub_convert_moon = Trips to the Moon
hub_convert_years = Non-stop years
hub_stats_by_day = Playtime by day
hub_stats_overview = Overview
hub_stats_charts = Charts
hub_stats_tables = Tables
hub_stats_this_year = This period
hub_stats_year_before = A year earlier
hub_stats_genre_share = Playtime by genre
hub_stats_session_lengths = Sessions by length
hub_stats_completion_rates = Achievement completion by game
hub_stats_achievement_progress = Achievements over time
hub_stats_achievement_rarity = Achievements by rarity and age
hub_stats_rarity_point = { $count } achievements that about { $percent } of players have
hub_stats_rarity_axis = Players who have it
hub_stats_recency_axis = More recent
hub_stats_charts_hint = Charts appear once there are play sessions in this period.
hub_stats_no_sessions = No play sessions in this period.
hub_column_game = Game
hub_column_share = Share
hub_column_of_games = Of library
hub_event_games_added = { $count } games added
hub_event_sessions = { $count } sessions
hub_event_between = Between { $from } and { $to }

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
