# Changelog

## [3.1.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v3.0.2...GsPlugin-v3.1.0) (2027-01-01)


### Highlights

* Your dashboard gains chat links, file sharing, game grouping, shareable images, a leaderboard, and fullscreen views.
* Answer the new privacy question in one click: allow or decline error reports and usage data, even with a controller.
* Shared images like your profile card and Wrapped slides never reveal adult game covers.
* Settings now lists every game skipped during an import, along with its session count, so you know what wasn't tracked.
* Dashboard pages no longer restart loading partway through when you change your adult-content setting.


### Features

* **achievements:** name the addon behind a game's achievements ([4e38f53](https://github.com/game-scrobbler/gs-playnite/commit/4e38f53fc4b55ffa38526c66802da3961f8a6319)), closes [#215](https://github.com/game-scrobbler/gs-playnite/issues/215)
* ask the privacy questions in a window with checkboxes ([107d65c](https://github.com/game-scrobbler/gs-playnite/commit/107d65c778b03d4785be72fe218e0c33b3538d43))
* **dashboard:** close the gaps to the web dashboard ([59a207a](https://github.com/game-scrobbler/gs-playnite/commit/59a207a62a8568aec56486c693ea4fb5159fe5b2))
* **privacy:** answer the question with one click ([fe9b12a](https://github.com/game-scrobbler/gs-playnite/commit/fe9b12a77accd99f89bc1ef25bf9322f876fd301))


### Bug Fixes

* **dashboard:** address the review of the shared images and chat ([5a8d197](https://github.com/game-scrobbler/gs-playnite/commit/5a8d197056acc2864a8ff12e52b7447d22991989))
* **dashboard:** keep unchecked covers out of shared images ([6bff22b](https://github.com/game-scrobbler/gs-playnite/commit/6bff22b5fc9e396a576895ed03c98b2fa88fe3c1))
* **dashboard:** let a slow page finish loading ([32b844b](https://github.com/game-scrobbler/gs-playnite/commit/32b844beac8292af3857f6473ab96fca13288063)), closes [#230](https://github.com/game-scrobbler/gs-playnite/issues/230)
* **dashboard:** say which waits can be cancelled ([5c1e247](https://github.com/game-scrobbler/gs-playnite/commit/5c1e24711ac413dbfb8e486696870d36c6a69c0f))
* do not take an unrelated settings save as a privacy answer ([e094536](https://github.com/game-scrobbler/gs-playnite/commit/e094536b996bd33435e8dee79e66c4a69c7612ce))
* **import:** clear the skipped games at every start ([feef742](https://github.com/game-scrobbler/gs-playnite/commit/feef74281e62daa275303634e8342ad7633e0b41))
* **privacy:** let a controller answer the question ([ca73cc0](https://github.com/game-scrobbler/gs-playnite/commit/ca73cc050b1da20e51beba23a87516a958b0a4fe))
* say in the privacy question that usage data shows how often ([be8ac7a](https://github.com/game-scrobbler/gs-playnite/commit/be8ac7a03187fff978ed50ae24300c187b606048))
* **settings:** list skipped games and make the page readable ([928ce25](https://github.com/game-scrobbler/gs-playnite/commit/928ce2527c0627fa6497c945147e86c8ffa158a0)), closes [#218](https://github.com/game-scrobbler/gs-playnite/issues/218)

## [3.0.2](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v3.0.1...GsPlugin-v3.0.2) (2026-12-31)


### Highlights

* Import your past play history from the GameActivity add-on with one click in settings, and remove it again if you change your mind.
* Your pending play sessions are no longer lost when your PC is offline or your connection drops, they'll send once you're back online.
* A game that temporarily fails to sync no longer holds up your other games, they keep updating normally.
* Import results now show the right word for "1 session" vs "5 sessions" in every supported language.
* The GameActivity import screen is now available in Spanish, Italian, Dutch, Polish and Turkish.


### Bug Fixes

* **scrobble:** keep queued sessions until the server answers ([ba66c13](https://github.com/game-scrobbler/gs-playnite/commit/ba66c137290d20b64ff5450def8248d5be1c92ba))
* **scrobble:** skip sessions that left the queue during a pass ([d86166a](https://github.com/game-scrobbler/gs-playnite/commit/d86166a37927a1e3e302fd834382b3cab21f058f))

## [3.0.1](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v3.0.0...GsPlugin-v3.0.1) (2026-12-30)


### Highlights

* Your gaming universe map now groups and labels small libraries more clearly, with notes when a game couldn't be identified.
* Adding games to your own lists is more reliable and won't incorrectly flag them as "new" anymore.
* Chat suggestions now better match the stats actually available for your library, and won't get overwritten by a slow response.
* Error messages are clearer when a change (like a favorite or list addition) can't be saved because the game or list is gone.
* Fixed a display glitch in the games-to-show slider on the universe map.


### Bug Fixes

* **dashboard:** compare stepper values with a tolerance ([674a6c2](https://github.com/game-scrobbler/gs-playnite/commit/674a6c2aaa8523a43142d68203fa4ae35c953b33))
* **dashboard:** keep own list additions and late chat data in order ([509aa3f](https://github.com/game-scrobbler/gs-playnite/commit/509aa3fed4e53ff38685a278d4051184c2f62fe2))

## [3.0.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.10.0...GsPlugin-v3.0.0) (2026-12-30)


### Highlights

* New native dashboard for Playnite 10 that matches your theme. It replaces the web view by default.
* Prefer the old one? Switch to the web version anytime in settings.
* Play, install or find your games straight from the dashboard.
* Redesigned Wrapped story and year report.
* New achievements from SuccessStory and Playnite Achievements now sync shortly after they are saved.
* Open your game stats from a game's menu or Playnite's search.
* Added Spanish, Italian, Dutch, Polish and Turkish, plus clearer guidance when your PC isn't linked to your account yet.
* Fixed notification links that did not open.


### Features

* **achievements:** sync when an addon updates achievements ([4e62c90](https://github.com/game-scrobbler/gs-playnite/commit/4e62c9033bdef1bce3dc967168d5ca00558927e8)), closes [#178](https://github.com/game-scrobbler/gs-playnite/issues/178)
* **dashboard:** add a native dashboard for Playnite 10 ([0ae7c4d](https://github.com/game-scrobbler/gs-playnite/commit/0ae7c4d9ddfb73b502055962b9c57e470b2447c7)), closes [#160](https://github.com/game-scrobbler/gs-playnite/issues/160)
* **dashboard:** find covers by Playnite ID ([56a78d0](https://github.com/game-scrobbler/gs-playnite/commit/56a78d096e1c593820c0a21a4ec92f92a649840f)), closes [#174](https://github.com/game-scrobbler/gs-playnite/issues/174)
* **dashboard:** guide people whose PC is not linked yet ([7457b37](https://github.com/game-scrobbler/gs-playnite/commit/7457b37aed2c4ba21742efbb7c9ab672b7335d89))
* **dashboard:** let the server ask for a click before AI runs ([181653c](https://github.com/game-scrobbler/gs-playnite/commit/181653c5a70450d0a8846b009234d200d4ba96c6))
* **dashboard:** play, install and show games in Playnite ([4b090be](https://github.com/game-scrobbler/gs-playnite/commit/4b090be1917bdceba88cea10191919ede12b0aa3)), closes [#175](https://github.com/game-scrobbler/gs-playnite/issues/175)
* **dashboard:** redesign Wrapped story and year report ([ea42796](https://github.com/game-scrobbler/gs-playnite/commit/ea42796cc297878ec45ca89b2c2472870cd14d22)), closes [#180](https://github.com/game-scrobbler/gs-playnite/issues/180)


### Bug Fixes

* **achievements:** repeat a change sync that failed ([4e1ad9f](https://github.com/game-scrobbler/gs-playnite/commit/4e1ad9fdbdc7670ccad3ec0ac5e4101216d79c8c)), closes [#178](https://github.com/game-scrobbler/gs-playnite/issues/178)
* **api:** dispose the game data response and narrow its catch ([fdf08ee](https://github.com/game-scrobbler/gs-playnite/commit/fdf08ee0ec5190e375d52dea6a1022f450ae3dce))
* **dashboard:** correct covers in three missed cases ([788d5ee](https://github.com/game-scrobbler/gs-playnite/commit/788d5ee74cf66e0e0a923ab6021998b23f9c7fc1))
* **dashboard:** do not send a change without a known account ([5279392](https://github.com/game-scrobbler/gs-playnite/commit/5279392d4a179d0fdfc204ce8cdc923be6a14c3e))
* **dashboard:** find covers in more cases and ask less often ([905013e](https://github.com/game-scrobbler/gs-playnite/commit/905013efcbbae96752fba8777b9f54e65d4d93c0))
* **dashboard:** handle late, failed and unusual answers ([7e49733](https://github.com/game-scrobbler/gs-playnite/commit/7e49733e1f20ef1822499603e2591d6245ecd3a5))
* **dashboard:** hide the link button in the web version ([3154416](https://github.com/game-scrobbler/gs-playnite/commit/315441659f85bd2af1658d6fd8bc73499ec872e1))
* **dashboard:** keep covers right in rare cases ([4483922](https://github.com/game-scrobbler/gs-playnite/commit/44839225990e9cd74ab66857bdea60ce5b1f7f60))
* **dashboard:** load web images without the UI thread ([ba8a79d](https://github.com/game-scrobbler/gs-playnite/commit/ba8a79d1372e215a8690db697da6413396f0cdd4)), closes [#185](https://github.com/game-scrobbler/gs-playnite/issues/185)
* **dashboard:** release finished requests and bound text patterns ([496946c](https://github.com/game-scrobbler/gs-playnite/commit/496946c523fd03127bbd2ac4ffc23c3d18a98d23))
* **dashboard:** release what stops the image downloads ([cea1fff](https://github.com/game-scrobbler/gs-playnite/commit/cea1fffbc52ec9beb28107af5281f618e1bb3530)), closes [#185](https://github.com/game-scrobbler/gs-playnite/issues/185)
* **dashboard:** show covers of games that are not in Playnite ([dbd4f12](https://github.com/game-scrobbler/gs-playnite/commit/dbd4f127dde31a0a5eb55088f14c64844eb6972e)), closes [#170](https://github.com/game-scrobbler/gs-playnite/issues/170)
* **dashboard:** show one menu and the right title in web version ([1bbaf4d](https://github.com/game-scrobbler/gs-playnite/commit/1bbaf4d00dbd9af39be0de1003db077539727382))
* **dashboard:** show the link message once in web version ([690d6d0](https://github.com/game-scrobbler/gs-playnite/commit/690d6d0d5367639352c020a0ffd7828e4f6bd62b))
* **dashboard:** show the months of a year with one played month ([dfc5879](https://github.com/game-scrobbler/gs-playnite/commit/dfc5879486ddd701c7bd52683784d00a795661ef))
* **dashboard:** stop a stale button from installing a game twice ([f81ebcd](https://github.com/game-scrobbler/gs-playnite/commit/f81ebcdbadcff4f9324b41e55d29314a1e0dd7f3))
* **dashboard:** stop image downloads nobody needs ([3b7ceed](https://github.com/game-scrobbler/gs-playnite/commit/3b7ceeddfd2cc33b3f31c8d1582b97c1f9e2976f)), closes [#185](https://github.com/game-scrobbler/gs-playnite/issues/185)
* **hooks:** fail the pre-push check when dotnet is missing ([5a77fe8](https://github.com/game-scrobbler/gs-playnite/commit/5a77fe8b7f5e9512adee3c8b6d0b50bd2c5ecf38))
* **hooks:** find moved sources and new commits before a push ([55003d0](https://github.com/game-scrobbler/gs-playnite/commit/55003d0a58691f3b9a975448573f74c44bf237bd))
* name the identifier really used in the finish log ([d82914b](https://github.com/game-scrobbler/gs-playnite/commit/d82914bd2be51e7c89b49a0339529bd5cc0d3086))
* **notifications:** address PR review findings ([233ea44](https://github.com/game-scrobbler/gs-playnite/commit/233ea44dcc3e72a3e803a1c5f806661dbb2284d5))
* **notifications:** resolve relative action URLs and warn on unsupported URLs ([b5c71d2](https://github.com/game-scrobbler/gs-playnite/commit/b5c71d281f59033a20bd0d90089f64db49a69086))
* **release:** run the Sentry release after the manifest update ([3ad7c03](https://github.com/game-scrobbler/gs-playnite/commit/3ad7c036cbefb72390496f8eaa8d220f01c0bc09)), closes [#169](https://github.com/game-scrobbler/gs-playnite/issues/169)
* **release:** upload a missing pext when a build is re-run ([f5ef3aa](https://github.com/game-scrobbler/gs-playnite/commit/f5ef3aa0cbd0d7677b2b5c5ac2e21310f785e4a6)), closes [#169](https://github.com/game-scrobbler/gs-playnite/issues/169)


### Miscellaneous Chores

* **release:** make the next version 3.0.0 ([f98fdf3](https://github.com/game-scrobbler/gs-playnite/commit/f98fdf3fc894dc9b10640db3197b31908fb85886))

## [2.10.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.9.3...GsPlugin-v2.10.0) (2026-12-17)


### Highlights

* Give your PC a custom name so your gaming stats are easier to tell apart across multiple computers.
* Linking or unlinking your account now refreshes your dashboard instantly, no more restarting Playnite.
* New installs get a friendly one-time nudge to link their account if they haven't already.
* Re-linking the same account or recovering from a dropped connection during account linking now works more reliably.


### Features

* **linking:** reload hub on link and improve onboarding UX ([e954d56](https://github.com/game-scrobbler/gs-playnite/commit/e954d563f3ff723bab526672a3bbf8a81a4bab27)), closes [#140](https://github.com/game-scrobbler/gs-playnite/issues/140)
* **settings:** add optional PC/device label setting ([09e9f79](https://github.com/game-scrobbler/gs-playnite/commit/09e9f79f358d23114808546cdc4b786e6bd4c661))


### Bug Fixes

* **agent:** close gaps in the push guard ([e581bad](https://github.com/game-scrobbler/gs-playnite/commit/e581badf45d6479e8fa2e70672f29b582b98b708))
* **hooks:** check comment lines when core.commentChar is auto ([f7706e5](https://github.com/game-scrobbler/gs-playnite/commit/f7706e5e8c2bd94ed760b9ce1b5ca2762d78fba3))
* **hooks:** infer nothing about the auto comment character ([eae42b0](https://github.com/game-scrobbler/gs-playnite/commit/eae42b03a79da813cdabd88b5d1edb3b83c90ac2))
* **hooks:** read the auto comment character from git's hint line ([21c9a33](https://github.com/game-scrobbler/gs-playnite/commit/21c9a3383bbdf059394dd85a1c1f159f93564479))
* **hooks:** take the auto hint only from git's trailing block ([081a95d](https://github.com/game-scrobbler/gs-playnite/commit/081a95da5b0ea9372c68b287138388533700acd3))
* **linking:** address PR review findings ([94c3ff6](https://github.com/game-scrobbler/gs-playnite/commit/94c3ff62227708622fe4f251f6ae7ef20d08a697))
* **settings:** address PR review findings on device label sync ([b8a9a45](https://github.com/game-scrobbler/gs-playnite/commit/b8a9a45571a6c3c1692bb4ffe405587359256345))

## [2.9.3](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.9.2...GsPlugin-v2.9.3) (2026-12-14)


### Highlights

* Your game sync is now much more resilient: play time and achievement uploads recover properly after dropped connections, app crashes, or interrupted syncs instead of silently going stale.
* Library and achievement syncs no longer get stuck waiting on each other, so your stats stay up to date even when both are syncing at once.
* Fixed a case where tracking could resume sending data too early after you opted back in, before Playnite restarted.
* Updated screenshots and descriptions in the extension listing to match the current Game Scrobbler dashboard.


### Bug Fixes

* **analytics:** keep ProjectApiKey for the PostHog client ([d7148d4](https://github.com/game-scrobbler/gs-playnite/commit/d7148d4868a34bab26b6e9804e82dc86b883d3bd)), closes [#133](https://github.com/game-scrobbler/gs-playnite/issues/133)
* back off rejected achievement sync repairs ([333ac70](https://github.com/game-scrobbler/gs-playnite/commit/333ac70c72e203e42df001ea90f92fdb3c755ec1))
* bound Playnite sync retries and preserve deferred work ([fec2831](https://github.com/game-scrobbler/gs-playnite/commit/fec283185eaa75af42cd6f258f4bfb294734ca2d))
* distinguish unadmitted and overlapping syncs ([20849c6](https://github.com/game-scrobbler/gs-playnite/commit/20849c63e52fca9ad7c4f5fe597818d79405f8bf))
* **i18n:** stop describing usage analytics as anonymous ([167b5c2](https://github.com/game-scrobbler/gs-playnite/commit/167b5c2648e666c394661a90bcd2ea965fb797bb))
* keep owed sync uploads scheduled without forcing repairs ([8a242d5](https://github.com/game-scrobbler/gs-playnite/commit/8a242d59ec862b723b96a9a7505cc5b58e7e51df))
* **opt-in:** keep IsTrackingPaused true through a rollback or opt-out ([e280776](https://github.com/game-scrobbler/gs-playnite/commit/e2807763432a5788e982841b1ced25e78775baf8))
* **opt-in:** keep tracking paused until restart in the services too ([96f2075](https://github.com/game-scrobbler/gs-playnite/commit/96f207583ec410d811f1037b3c2051bb7bbf5bc5))
* reconcile pending Playnite sync jobs ([cf81b75](https://github.com/game-scrobbler/gs-playnite/commit/cf81b75e3bfe947e762dc834c7c2b3cf087d24e7))
* record sync request attempts and preserve achievement retries ([c57b6d4](https://github.com/game-scrobbler/gs-playnite/commit/c57b6d4245366711909f82be872ccaf4dbc3607b))
* recover interrupted Playnite sync uploads ([abb09ab](https://github.com/game-scrobbler/gs-playnite/commit/abb09abd348ba1a66c7db3609834e9d1d3022dd8))
* **sync:** delete leftover legacy .tmp on ClearAll; tighten migration docs ([8c49539](https://github.com/game-scrobbler/gs-playnite/commit/8c495393b206938284deec563c8b026e59908e7b))
* **sync:** delete retained legacy snapshot once every half is durable ([2e4a9c9](https://github.com/game-scrobbler/gs-playnite/commit/2e4a9c9f2a89bc369eb899c27384d32a863a3166))
* **sync:** delete stale hash-index files when a reset save fails ([d5093a4](https://github.com/game-scrobbler/gs-playnite/commit/d5093a4508f40c8d8851decff1ea6318d6835f03))
* **sync:** drop baselines the server has moved past ([dc04afd](https://github.com/game-scrobbler/gs-playnite/commit/dc04afd1a85439fe3b65ca82b783e104b1d9fad1))
* **sync:** finish a blocked baseline invalidation on the next launch ([03a276a](https://github.com/game-scrobbler/gs-playnite/commit/03a276aa52e09c9de0a10705a31ca4b411dce8d8))
* **sync:** invalidate baselines after either local write fails ([61c2046](https://github.com/game-scrobbler/gs-playnite/commit/61c204614e363a97a6cc85065d610698cae5c2c8))
* **sync:** keep legacy snapshot when a half cannot be derived ([07098fb](https://github.com/game-scrobbler/gs-playnite/commit/07098fba1a6134adb2d697d95cc5dc7d2807cf0e))
* **sync:** preserve compact indexes on blocked reads ([c3cf815](https://github.com/game-scrobbler/gs-playnite/commit/c3cf81544bab05e340f60c8548e5dc740fd00966))
* **sync:** preserve legacy snapshot after index write failures ([fc5474a](https://github.com/game-scrobbler/gs-playnite/commit/fc5474a790da01ef7c0ec532bb0e28e3ecc4c2c4))

## [2.9.2](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.9.1...GsPlugin-v2.9.2) (2026-10-06)


### Highlights

* Bug fixes and under-the-hood improvements for a smoother experience.


### Bug Fixes

* **scrobble:** report a 4xx start rejection even when its body read fails ([730c121](https://github.com/game-scrobbler/gs-playnite/commit/730c1216d5fefd54967da17ecfdbf3049e52a8c2))
* **scrobble:** stop reporting transient start failures the queue replays ([6dc7592](https://github.com/game-scrobbler/gs-playnite/commit/6dc759287e36795ca514fbc9a43a717e4e50d073))

## [2.9.1](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.9.0...GsPlugin-v2.9.1) (2026-10-03)


### Highlights

* Linking your account or deleting your data in Settings no longer risks crashing Playnite if something unexpected goes wrong.
* Bug fixes and under-the-hood improvements for a smoother experience.


### Bug Fixes

* **release:** fail the highlights job when a release has no Highlights ([3f6af1e](https://github.com/game-scrobbler/gs-playnite/commit/3f6af1ee113fa01225fb90a2e43a72f7f87f94aa))
* resolve SonarCloud findings, fail closed on Sentry scrub timeout ([ba56797](https://github.com/game-scrobbler/gs-playnite/commit/ba567979d80a8df4c292cfcb028cb813c74a8e5a))
* **settings:** run link and data deletion as tasks instead of async void ([90985ea](https://github.com/game-scrobbler/gs-playnite/commit/90985ea2690f87c7501d4ea2f57b6351a7ddae45))
* **telemetry:** fail closed when the Sentry profile-path scrub times out ([2b70317](https://github.com/game-scrobbler/gs-playnite/commit/2b70317f60b2bea6793bcb0e4f4450f0c856ef3d))
* **telemetry:** keep non-Playnite hosts off the production DSN ([8ee3d53](https://github.com/game-scrobbler/gs-playnite/commit/8ee3d53a4024018bf8a7b0aca05bd817d516678e))

## [2.9.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.8.4...GsPlugin-v2.9.0) (2026-09-19)


### Highlights

* When you've opted out, the dashboard now shows a clear "Tracking is off" panel instead of a blank space, with a button to opt back in.
* After opting back in, Game Scrobbler now asks you to restart Playnite and stays fully paused until you do, instead of partly resuming in the current session.
* If opting back in can't be saved, you now stay opted out instead of ending up half re-enabled.


### Features

* **dashboard:** show a native opted-out panel instead of a blank iframe ([a848336](https://github.com/game-scrobbler/gs-playnite/commit/a848336ca28e6b7d21441f6887cf8e0b307150aa))


### Bug Fixes

* **opt-in:** hide linking and skip startup work until restart ([5ee421a](https://github.com/game-scrobbler/gs-playnite/commit/5ee421ac013ddfcbcca2a708e8b44e57be523d40))
* **opt-in:** keep tracking paused until restart and fail closed on save ([72ac1b4](https://github.com/game-scrobbler/gs-playnite/commit/72ac1b40536a0501636a426f06399ad60be044f3))
* **scrobble:** breadcrumb expected finish rejections and report unparsed 4xx ([a84074a](https://github.com/game-scrobbler/gs-playnite/commit/a84074a64a87d31014e7c6adddc44bfa0ec5bb49))
* **scrobble:** stop reporting OPTED_OUT 403s as GS-PLAYNITE-PT ([f3c7817](https://github.com/game-scrobbler/gs-playnite/commit/f3c781753cb618d4e74721ee58d130ef31a7a476))

## [2.8.4](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.8.3...GsPlugin-v2.8.4) (2026-09-11)


### Highlights

* Your saved play stats are now much more resistant to being lost if antivirus or other software briefly locks a file during saving.
* Fixed a bug that could stop the extension from loading at all for some players after the last update.
* Trying to link an already-linked Playnite installation no longer gets mistakenly flagged as an error on our end.
* Sync failure messages in the log are now clearer, making it easier for us to diagnose upload problems you report.
* Documented the dashboard widget theme creators can use to bring Game Scrobbler into Fullscreen mode.


### Bug Fixes

* give a locked file long enough to be retried ([a5f6183](https://github.com/game-scrobbler/gs-playnite/commit/a5f6183c6571c829853bead8be84e2e745aaf48d))
* **linking:** stop reporting expected link rejections as Sentry issues ([e611913](https://github.com/game-scrobbler/gs-playnite/commit/e6119131f53336d8c11279f197e5ad4497f76e2f))
* **loading:** serve the cross-major references our own package set needs ([651f817](https://github.com/game-scrobbler/gs-playnite/commit/651f8177f1d83adb8d0014f62f785f98f00ec94d))
* make 2.8.3 loadable again and quiet expected linking rejections ([b65c897](https://github.com/game-scrobbler/gs-playnite/commit/b65c8978af45cc973636726bc81a46d676aa6e71))
* **persistence:** give a locked file long enough to be retried ([ae50d7d](https://github.com/game-scrobbler/gs-playnite/commit/ae50d7d2cebc8b07e7df4df7f92a3c78e025f6b3))
* **sync:** make v4 upload failures diagnosable in the log ([57804e4](https://github.com/game-scrobbler/gs-playnite/commit/57804e42096fa3717a9ff22ea0ad6fa3cbab6cce))

## [2.8.3](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.8.2...GsPlugin-v2.8.3) (2026-09-08)


### Highlights

* Play sessions and achievement progress are now tracked more reliably, even through short sessions, restarts, or a rough shutdown.
* Fixed a bug where some achievement unlock times could show up hours off from when you actually earned them.
* Your dashboard now uses its own private browsing profile, keeping your login separate from other Playnite extensions.
* Improved handling for spotty internet connections so queued play sessions and achievements reach your stats without getting lost or duplicated.
* Fixed an issue where corrupted or unreadable game data could prevent the extension from loading at all.


### Bug Fixes

* **accounts:** reject stale link and unlink completions ([ed1f58e](https://github.com/game-scrobbler/gs-playnite/commit/ed1f58eaa3beb3cb2a29f71a010a341e5cdad8ce))
* **achievements:** distinguish unavailable reads from empty snapshots ([24c739d](https://github.com/game-scrobbler/gs-playnite/commit/24c739dea065cead1fc5b76c85736d02b081a071))
* **api:** attach plugin version to every production request ([70222b5](https://github.com/game-scrobbler/gs-playnite/commit/70222b5d2c3d3e792f7a02e04c40a4ae8473265a))
* **api:** recover queued scrobbles and retry transient HTTP errors ([c3cd3d2](https://github.com/game-scrobbler/gs-playnite/commit/c3cd3d2865a48e37284ba6187d392b32d297ce63))
* harden session recovery, sync integrity, and telemetry privacy ([810b902](https://github.com/game-scrobbler/gs-playnite/commit/810b9025d48fdd9cc11f159aad9bb0eb6a94c6bf))
* **hashes:** normalize wire values independently of Windows locale ([341465e](https://github.com/game-scrobbler/gs-playnite/commit/341465e6d8882825109889a324e5a8c7603996f1))
* **host:** constrain assembly resolution and isolate dashboard storage ([b3a084c](https://github.com/game-scrobbler/gs-playnite/commit/b3a084c8c18ffc805dcb44583d5ffc07ec71c3e1))
* **host:** require exact assembly signing identities ([a2a6304](https://github.com/game-scrobbler/gs-playnite/commit/a2a63040fd292c810352caa99727cd1a93b48195))
* **release:** align Sentry release names and portable symbols ([a6bfccc](https://github.com/game-scrobbler/gs-playnite/commit/a6bfcccd45f357970b273a91da92d02a376179b4))
* **release:** preserve changelog text across manifest updates ([0163190](https://github.com/game-scrobbler/gs-playnite/commit/0163190df6398a972ca1879f165c1733f2ac3621))
* **reliability:** address code review findings across sync, queue and telemetry ([dfea5bf](https://github.com/game-scrobbler/gs-playnite/commit/dfea5bf640f542e0bddb30cca5ca463531107303))
* **reliability:** address CodeRabbit review findings on [#97](https://github.com/game-scrobbler/gs-playnite/issues/97) ([35911cb](https://github.com/game-scrobbler/gs-playnite/commit/35911cb51d5f8c3cfa9f69151066a9c5f4cdc8e9))
* **scrobble:** attach game name to typed start-fail Sentry extras ([83b7ecf](https://github.com/game-scrobbler/gs-playnite/commit/83b7ecfddf71cccb9f595ffec2d87daad8a9ff9f))
* **scrobble:** classify start failures and stop per-game Sentry issues ([b983041](https://github.com/game-scrobbler/gs-playnite/commit/b98304151ae8064c454e6a5c583efa826ed324d6))
* **scrobbling:** persist session events before network waits ([ea83df9](https://github.com/game-scrobbler/gs-playnite/commit/ea83df9b373b14722cc97e7833c50015e9b355e4))
* **state:** preserve identity and durable queue transitions ([5b13fb4](https://github.com/game-scrobbler/gs-playnite/commit/5b13fb4719792c7fdfe0442f759b3d418ca95e87))
* **sync:** require confirmed jobs before advancing local baselines ([2a13694](https://github.com/game-scrobbler/gs-playnite/commit/2a136947b3f691a6dfea51dcd07b86df8050a4c9))
* **telemetry:** enforce consent throughout SDK lifetimes ([9499314](https://github.com/game-scrobbler/gs-playnite/commit/9499314208f950ec310f9087ec58e34b55bad9da))
* **telemetry:** redact relocated Windows profile roots ([8aa6ebb](https://github.com/game-scrobbler/gs-playnite/commit/8aa6ebbc7a3ff69f57b63d44522c90d9bead3118))

## [2.8.2](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.8.1...GsPlugin-v2.8.2) (2026-08-28)


### Highlights

* Fixed an issue that could cause your library updates to be silently rejected, so your stats stay accurate and in sync with gamescrobbler.com.
* Repeatedly rejected updates could wrongly disable tracking for other games, sometimes even pausing your live scrobbles — that's now resolved.
* Failed uploads now leave clearer details in your log, making it easier to get help if something goes wrong.


### Bug Fixes

* **sync:** serialize hashed dates in the form they are hashed ([4abe345](https://github.com/game-scrobbler/gs-playnite/commit/4abe345ec0c9c3c94a96317983602a709762ebb7))

## [2.8.1](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.8.0...GsPlugin-v2.8.1) (2026-08-10)


### Highlights

* Your library and achievement syncs are now double-checked, so stats no longer look "synced" if the upload actually failed on our end.
* Fixed a rare issue where Playnite could hang on exit while closing in the background.


### Bug Fixes

* **sync:** confirm queue completion before committing sync baseline ([cdb43bd](https://github.com/game-scrobbler/gs-playnite/commit/cdb43bd9d82a167cf54e82e54df46a7387077256))
* **telemetry:** bound PostHog client dispose during shutdown ([625154c](https://github.com/game-scrobbler/gs-playnite/commit/625154cded28948ea49076bc5c82499255d6bc4c)), closes [#84](https://github.com/game-scrobbler/gs-playnite/issues/84)
* **telemetry:** observe PostHog dispose fault after shutdown timeout ([1176e0f](https://github.com/game-scrobbler/gs-playnite/commit/1176e0f3fe59bc2f98d320e31a3538fa65d3780a))

## [2.8.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.7.0...GsPlugin-v2.8.0) (2026-07-16)


### Highlights

* You can now enjoy Game Scrobbler while playing in Fullscreen mode, once your theme adds support for it.
* Fixed a mix-up where achievements could show frozen or incomplete progress if you'd previously used a different achievement tracker.
* Fixed "Delete My Data" sometimes getting stuck or failing forever, including when your data was already deleted.
* Fixed account linking sometimes showing "Successfully linked!" while your account was actually still disconnected.


### Features

* **theme:** embeddable dashboard control for Fullscreen/Desktop themes ([#74](https://github.com/game-scrobbler/gs-playnite/issues/74)) ([c44f3d1](https://github.com/game-scrobbler/gs-playnite/commit/c44f3d15a1ee028e8ecb4c9ddb81319f7c00d544))
* **theme:** expose dashboard as embeddable control for Fullscreen/Desktop themes ([d94bbff](https://github.com/game-scrobbler/gs-playnite/commit/d94bbff7dc1ae3f76806ef4213df3e81ab2c97b5))


### Bug Fixes

* **achievements:** prefer live plugin over stale on-disk provider data ([192f620](https://github.com/game-scrobbler/gs-playnite/commit/192f620aa624fd37acc684d47792c440935202b1)), closes [#66](https://github.com/game-scrobbler/gs-playnite/issues/66)
* **hooks:** address review feedback on the format check ([4566ec3](https://github.com/game-scrobbler/gs-playnite/commit/4566ec3d46c18f86069827f76c6b0177abc27111))
* **hooks:** run format check under a capable .NET SDK ([562af21](https://github.com/game-scrobbler/gs-playnite/commit/562af21101cff53c9648e5a2bb372ad93cf14f76))
* **hooks:** run pre-commit format check under a capable .NET SDK ([fa124e2](https://github.com/game-scrobbler/gs-playnite/commit/fa124e24ee7c5d0fda6bb58c1585aeecdcc5d617))
* **linking:** localize invalid user ID error message ([be9888f](https://github.com/game-scrobbler/gs-playnite/commit/be9888f2da31610c3afee4319f87b616c5d5ff0a))
* **linking:** stop reporting success when verify returns not-linked ([ffdd5f2](https://github.com/game-scrobbler/gs-playnite/commit/ffdd5f254ff708376893f7ac116b0a1dbe446001))
* **privacy:** make Delete My Data resilient to token and opt-out states ([331c148](https://github.com/game-scrobbler/gs-playnite/commit/331c1481091525ca8b6e3e2ca697668701922914)), closes [#61](https://github.com/game-scrobbler/gs-playnite/issues/61)
* **token:** serialize install-token registration across concurrent callers ([1974510](https://github.com/game-scrobbler/gs-playnite/commit/1974510f2ae9c1a9896136fb828b68355654e0de))

## [2.7.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.6.0...GsPlugin-v2.7.0) (2026-07-15)


### Highlights

* Your library and achievement uploads now sync in smaller, sturdier batches, so even huge libraries upload reliably.
* Fixed an issue where your play stats or achievements could get out of sync after an interrupted sync.
* Renamed the "new dashboard" toggle to "beta channel" in settings for clarity.
* Made background error reporting more reliable so it can no longer cause slowdowns when Playnite closes.


### Features

* **settings:** rebrand new dashboard toggle as beta channel ([b18ca26](https://github.com/game-scrobbler/gs-playnite/commit/b18ca2661441d73538b7d23e61abb63f9574238b))
* **sync:** replace fat snapshots with chunked hash-index sync ([0b98019](https://github.com/game-scrobbler/gs-playnite/commit/0b9801923663908f1959050b1a16ba877d504b65))
* **sync:** split v4 full-sync chunks by payload byte size ([3d5633e](https://github.com/game-scrobbler/gs-playnite/commit/3d5633e4aa3fde53f919e8a07d6a52f4366adaa5))


### Bug Fixes

* **telemetry:** harden Sentry lifecycle in Playnite's shared process ([0cd6dbb](https://github.com/game-scrobbler/gs-playnite/commit/0cd6dbb76d48993f99ba2da93cbd5d592f004ede))

## [2.6.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.5.0...GsPlugin-v2.6.0) (2026-07-11)


### Highlights

* Games from launchers like GOG OSS, Legendary, and Amazon Games now count toward your stats instead of being skipped.
* Playing two games at once? Each one's playtime is now tracked correctly.
* Safer account linking: Playnite now asks for your confirmation before connecting to a link you opened in the browser.
* Turning scrobbling back on after opting out now works properly again.
* Your library and achievements stay up to date more dependably, even when your connection hiccups.


### Features

* **observability:** report sync, flush and token-parse failures to Sentry ([57531e3](https://github.com/game-scrobbler/gs-playnite/commit/57531e3200721afad9dcbdb3fac4bdb4368f7762))
* **playnite:** allow source-aware library plugins ([7130ba2](https://github.com/game-scrobbler/gs-playnite/commit/7130ba29585ceaf1cc48eaf897c7da8a0ce89882))
* **scrobbling:** track multiple concurrent game sessions per game ID ([67543d0](https://github.com/game-scrobbler/gs-playnite/commit/67543d04d7f951068af6696e5b4866fc7d451de0))
* **sync:** migrate library sync to the slim v3 DTO and endpoints ([ea24584](https://github.com/game-scrobbler/gs-playnite/commit/ea24584b8cb0e01bfc99b75a0a1fb5707d27431d))
* **sync:** send result_snapshot_hash on achievement diff sync ([aa9fe0a](https://github.com/game-scrobbler/gs-playnite/commit/aa9fe0a3f3130d68e477c992fb86e85ae9b842be))
* **sync:** send result_snapshot_hash on v3 diff sync ([0b5f92a](https://github.com/game-scrobbler/gs-playnite/commit/0b5f92a50ad9aaa8660710fbf4e33582119f9b13))
* wire OptBackIn to server-side /v2/opt-in endpoint ([8f8a959](https://github.com/game-scrobbler/gs-playnite/commit/8f8a9596a1cb9f3bc8b7157a10dcbe3fa6752b85))


### Bug Fixes

* **api:** don't overwrite process-wide TLS SecurityProtocol setting ([d67eb0d](https://github.com/game-scrobbler/gs-playnite/commit/d67eb0d4af55923823e545cf21165d2f17de277f))
* **data:** increment PendingScrobble.FlushAttempts under GsDataManager lock ([a58e268](https://github.com/game-scrobbler/gs-playnite/commit/a58e2684164d615cb09e7421effe994dc235ca1c))
* **data:** retry GsData save on transient IOException ([43a373d](https://github.com/game-scrobbler/gs-playnite/commit/43a373d2194d061514094197586fb36ba0f933a1))
* **security:** require confirmation before deep-link account linking ([da64c0d](https://github.com/game-scrobbler/gs-playnite/commit/da64c0d1beee96a3d088134fdf51e51cb1afa5a2))
* **startup:** prevent orphaned flush timer when Dispose races startup ([dab7ca8](https://github.com/game-scrobbler/gs-playnite/commit/dab7ca803127e5df5d2b7a3068b47f482267f311))
* stop sending "queued" string as session_id in async scrobble start ([f03f764](https://github.com/game-scrobbler/gs-playnite/commit/f03f764c2e88f38dde119a23c4046383ee61ab7e))
* store null instead of \"queued\" as session_id in pending finish scrobbles ([e6c7129](https://github.com/game-scrobbler/gs-playnite/commit/e6c71296cf0d7100cbde6058c56cb15659a33f40))
* **sync:** apply library snapshot diff before committing hash baseline ([7beb594](https://github.com/game-scrobbler/gs-playnite/commit/7beb594fa24ebb2c19f5f2933e011a835716d0e2))
* **tests:** implement RequestOptIn in MockGsApiClient ([766047f](https://github.com/game-scrobbler/gs-playnite/commit/766047f541342e0cd2dcc2550068d68ca9213130))

## [2.5.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.4.0...GsPlugin-v2.5.0) (2026-03-27)


### Features

* add localization for pt-BR, de-DE, fr-FR, zh-CN, hi-IN ([563f67b](https://github.com/game-scrobbler/gs-playnite/commit/563f67b8d95486b2a48e39121c6215be4ddc29bd))
* add localization infrastructure and linking strings ([1d24ef1](https://github.com/game-scrobbler/gs-playnite/commit/1d24ef1652ce389618b623ef3de8ae31c7a14dc1))
* add Russian localization (thanks to [[@god](https://github.com/god)OFslaves](https://github.com/godOFslaves)) ([544f538](https://github.com/game-scrobbler/gs-playnite/commit/544f538552fe00d16f790c41b8b3cc077f7f6e12))
* improve token expiry UX and add account disconnect ([f01d8a5](https://github.com/game-scrobbler/gs-playnite/commit/f01d8a5df565d345fdbb68f7b51d3a9ee09de4ec))
* localize all remaining hardcoded UI strings for Russian support ([962284b](https://github.com/game-scrobbler/gs-playnite/commit/962284b0c0eb14091a45e8608457222eb0dcabc5))


### Bug Fixes

* clean up leading spaces in Russian localization ([8378ee1](https://github.com/game-scrobbler/gs-playnite/commit/8378ee1f4f5299cca85c5cd76ea43433d61cf7c2))

## [2.4.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.3.3...GsPlugin-v2.4.0) (2026-03-25)


### Features

* add diagnostic logging for achievement provider resolution ([c97ee7c](https://github.com/game-scrobbler/gs-playnite/commit/c97ee7c55da2e3e04fd11902b3967664afb6431e))


### Bug Fixes

* enforce thread-safe mutations and bound retry recursion ([16b0a3a](https://github.com/game-scrobbler/gs-playnite/commit/16b0a3a879f35be1b76d0e4a923b479d41884d0a))
* improve token expiry error with actionable guidance and downgrade Sentry level ([9f7924c](https://github.com/game-scrobbler/gs-playnite/commit/9f7924ca007086f31e32e0168ff9173b41f445ec))
* make circuit breaker detect HTTP server errors ([cc654c5](https://github.com/game-scrobbler/gs-playnite/commit/cc654c545639c91bba1d4d7551bf981955796bab))
* restrict WebView external URLs and surface dropped scrobbles ([c03b7cc](https://github.com/game-scrobbler/gs-playnite/commit/c03b7cc41f313887f2767382e8e0cd12a4587513))
* use atomic file writes for persistent state ([c2eb8df](https://github.com/game-scrobbler/gs-playnite/commit/c2eb8df9c170c38b7979155d111405ab24db9ee6))

## [2.3.3](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.3.2...GsPlugin-v2.3.3) (2026-03-24)


### Bug Fixes

* inherit Playnite theme TextBox style to fix non-editable token input ([c5cbf67](https://github.com/game-scrobbler/gs-playnite/commit/c5cbf6747e5abefae1ed4563477da3676a6a499d))

## [2.3.2](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.3.1...GsPlugin-v2.3.2) (2026-03-24)


### Bug Fixes

* parse verify error responses instead of treating 400 as network error ([02646ad](https://github.com/game-scrobbler/gs-playnite/commit/02646ad34748ea113b26a856bd82aeaf021e8823))

## [2.3.1](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.3.0...GsPlugin-v2.3.1) (2026-03-24)


### Bug Fixes

* address high-priority Sentry errors and fix CI for windows-2022 ([bbf3e51](https://github.com/game-scrobbler/gs-playnite/commit/bbf3e51d462bb55143a78147e4f5489fb88c4889))

## [2.3.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.2.0...GsPlugin-v2.3.0) (2026-03-21)


### Features

* add opt-out and delete my data support ([88a04ef](https://github.com/game-scrobbler/gs-playnite/commit/88a04efdaacd8592cd139943716b02d64d703992))
* add opt-out, delete my data, and fix update notification ([d559a6f](https://github.com/game-scrobbler/gs-playnite/commit/d559a6f94021f3dc2a49e7076220bb076c24090e))
* add per-install token authentication and identity management ([a75cb9e](https://github.com/game-scrobbler/gs-playnite/commit/a75cb9ec280d40489108ceaecd4bce980cde2273))
* add server notification system with settings controls ([9b519c7](https://github.com/game-scrobbler/gs-playnite/commit/9b519c705f30730c3eb6ce8141638e9a0f8bb35c))
* add sidebar dashboard auto-refresh with token expiry detection ([a17ab59](https://github.com/game-scrobbler/gs-playnite/commit/a17ab59598c77af85497564ccec70ad6573cc94c))
* crash-safe pending scrobble flush with periodic retry and startup improvements ([8a20107](https://github.com/game-scrobbler/gs-playnite/commit/8a20107ce3cb37b8de50adddf4079a18cb40371e))
* overhaul settings view with localized sections and diagnostics ([52281b9](https://github.com/game-scrobbler/gs-playnite/commit/52281b91320f8c06db2978223e31a336d430b340))


### Bug Fixes

* add MutateAndSave for atomic data mutations and library sync guard ([715058c](https://github.com/game-scrobbler/gs-playnite/commit/715058ca8bff727202c55cfbe2ea88d8d592b444))
* add System.Net.Http reference to test project for HttpClient tests ([db89bb3](https://github.com/game-scrobbler/gs-playnite/commit/db89bb35e82e016e4b9be8c508ed01c08d67d17f))
* harden achievement providers and infrastructure resilience ([b56ed1c](https://github.com/game-scrobbler/gs-playnite/commit/b56ed1c4c15841dbd7def401715530329775cd7f))
* harden WebView2 security and remove dead code ([cb415ee](https://github.com/game-scrobbler/gs-playnite/commit/cb415ee64bf454c34eccd95c4661ea6c87293a8e))
* open Add-ons dialog instead of plugin settings on update notification click ([05d9889](https://github.com/game-scrobbler/gs-playnite/commit/05d98895357cd7d78b9d280d0e56d5058d17bc18))
* remove missing package urls and add changelogs to installer manifest ([bfb4b20](https://github.com/game-scrobbler/gs-playnite/commit/bfb4b200007641e3501d478ed601fa478d77a457))
* revert debug API URL and restore permissive pre-commit hook ([4be29b2](https://github.com/game-scrobbler/gs-playnite/commit/4be29b2ecf692a22a533c2ff050793d5a90fc41e))
* use theme-aware TextBrush for library sync status text ([77b9378](https://github.com/game-scrobbler/gs-playnite/commit/77b9378ea2596c024782443dd90d91096e7e0a12))


### Performance Improvements

* cache reflection lookups and replace debug MessageBox with logging ([86e5fe2](https://github.com/game-scrobbler/gs-playnite/commit/86e5fe28406e1b9841ded51ccf19dc22b448b6be))

## [2.2.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.1.1...GsPlugin-v2.2.0) (2026-03-10)


### Features

* add PostHog analytics alongside Sentry ([82b0090](https://github.com/game-scrobbler/gs-playnite/commit/82b00902e901ce194828f4e2a1c1b39420571d6a))
* embed YouTube video in README.md ([748fb2d](https://github.com/game-scrobbler/gs-playnite/commit/748fb2dab6a5c3e9e152f9db8d18f7dde5d12149))
* send integration account identities during library sync ([43bdf5a](https://github.com/game-scrobbler/gs-playnite/commit/43bdf5a5c54742b9b9c472207efa3c42ecd12be8))


### Bug Fixes

* deduplicate achievements by name in diff sync path ([043f163](https://github.com/game-scrobbler/gs-playnite/commit/043f163f9f2e8690db8430b0c15d7926ccabd0fe))
* deduplicate achievements by name in full sync path ([a9ebc48](https://github.com/game-scrobbler/gs-playnite/commit/a9ebc487a0f52d828d84a701c42c5ed5ec6eeff3))
* improve Sentry exception filtering and handle missing data directory ([45ab138](https://github.com/game-scrobbler/gs-playnite/commit/45ab1384d60130ca99b9d1e50e785473959305db))
* wrap all SentrySdk calls in try/catch for graceful fallback ([063aa19](https://github.com/game-scrobbler/gs-playnite/commit/063aa19d00eaa4f06ef7b81724cf120ce3776527))

## [2.1.1](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.1.0...GsPlugin-v2.1.1) (2026-02-24)


### Bug Fixes

* add click action to update notification to open plugin settings ([f9e8998](https://github.com/game-scrobbler/gs-playnite/commit/f9e899851517bbb5199c091e6dbd201fb7125e3d))

## [2.1.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.0.1...GsPlugin-v2.1.0) (2026-02-24)


### Features

* add Playnite Achievements plugin support alongside SuccessStory ([526b876](https://github.com/game-scrobbler/gs-playnite/commit/526b8761c9e4b92f1507fdccfe1990a6d65ebbc4))

## [2.0.1](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v2.0.0...GsPlugin-v2.0.1) (2026-02-24)


### Bug Fixes

* correct $PSScriptRoot paths in installer manifest script after move to scripts/ ([e1ef7ce](https://github.com/game-scrobbler/gs-playnite/commit/e1ef7cec92e09738e924e62af8ba5f8e0071990a))
* prevent JSON crash on non-JSON responses, add gzip compression, and filter third-party Sentry errors ([344a843](https://github.com/game-scrobbler/gs-playnite/commit/344a8439c1554aa7629ccf43af10c4fd528493ee))

## [2.0.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v1.1.0...GsPlugin-v2.0.0) (2026-02-21)


### ⚠ BREAKING CHANGES

* All public types have moved to sub-namespaces. Code referencing GsPlugin.GsApiClient must now use GsPlugin.Api.GsApiClient, GsPlugin.GsData must use GsPlugin.Models.GsData, etc.

### Features

* add 'Link Account on Website' button to settings UI ([6637801](https://github.com/game-scrobbler/gs-playnite/commit/6637801727dc922657883f5a4398e333db5f5a33))
* add achievement hash tracking, remove legacy v1 sync, and update docs ([c649b54](https://github.com/game-scrobbler/gs-playnite/commit/c649b54c2626d7c326fde43c1d26eb148efc732a))
* add achievement sync via SuccessStory plugin and v2/sync endpoint ([2b44254](https://github.com/game-scrobbler/gs-playnite/commit/2b4425444e1d8bfb94f585972d81258af41a7a3e))
* add diff-based library and achievement sync with snapshot state ([c7d6a6b](https://github.com/game-scrobbler/gs-playnite/commit/c7d6a6b1accef10335009c3f873cb3ab953e98b8))
* add Extensions top-menu with Open Dashboard, Sync Library Now, and Open Settings ([88920fa](https://github.com/game-scrobbler/gs-playnite/commit/88920faa37681f702b03c88cf58c178479a5f929))
* add in-app update notification via GitHub releases API ([7f3de64](https://github.com/game-scrobbler/gs-playnite/commit/7f3de641276c73707597c385db743ccaed38966b))
* add offline queue with retry on circuit breaker recovery ([7cba211](https://github.com/game-scrobbler/gs-playnite/commit/7cba2114db1b557f5754f52a4f7310d6e7cab280))
* extend GameSyncDto with scores, release year, dates, and user flags ([aa7f2ee](https://github.com/game-scrobbler/gs-playnite/commit/aa7f2eee6dc427f8a851a5f958f8da5e5f9e72d9))
* handle sync cooldown from server and enforce client-side guard ([53392bf](https://github.com/game-scrobbler/gs-playnite/commit/53392bff1642e6da29c49e070a720d36491a6457))
* show last sync status in settings UI ([943a342](https://github.com/game-scrobbler/gs-playnite/commit/943a3422bef2aef0e7f4df738fc17a2e6ce9f995))
* show SuccessStory install status in settings UI ([467036a](https://github.com/game-scrobbler/gs-playnite/commit/467036acffde7cabeefd49a1273dfa525cf7c182))


### Bug Fixes

* re-queue failed pending scrobbles, pair orphaned sessions, and resolve static binding ([699ca0c](https://github.com/game-scrobbler/gs-playnite/commit/699ca0c68d5ab9f88251b08ff48590f75d55142e))
* remove duplicate LibraryFullSyncReq_CanBeConstructed test method ([2642e50](https://github.com/game-scrobbler/gs-playnite/commit/2642e50af00ffb3964e82f92e9e34f150c561f52))


### Performance Improvements

* skip sync when library hash is unchanged between sessions ([24dc390](https://github.com/game-scrobbler/gs-playnite/commit/24dc390a9fc1f838bd4a7dad96cb6d6ebdb4fc5e))


### Code Refactoring

* reorganize root files into Api, Services, Models, Infrastructure subfolders ([059c6d5](https://github.com/game-scrobbler/gs-playnite/commit/059c6d572e08c6735949ad66440e870e719b70b8))

## [1.1.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v1.0.0...GsPlugin-v1.1.0) (2026-02-13)


### Features

* add dynamic client-side plugin filtering for library sync and scrobbling ([d58910b](https://github.com/game-scrobbler/gs-playnite/commit/d58910b9522a6597f465a78127d02950f414e581))
* add new dashboard toggle and scrobbling disabled warning to settings UI ([dc6703a](https://github.com/game-scrobbler/gs-playnite/commit/dc6703abe85e9dbaaec70c171b42fb0b0daa8518))

## [1.0.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.11.0...GsPlugin-v1.0.0) (2025-10-25)


### ⚠ BREAKING CHANGES

* This marks the first stable release of GsPlugin with all core features tested and production-ready. The plugin now has stable scrobbling, library sync, and account linking functionality.

### Features

* mark plugin as stable for 1.0.0 release ([b95f93e](https://github.com/game-scrobbler/gs-playnite/commit/b95f93ef241fdc7954dba8f0b4cfeae05c902c83))

## [0.11.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.10.3...GsPlugin-v0.11.0) (2025-10-25)


### ⚠ BREAKING CHANGES

* Library sync now sends all game data as-is without filtering image URLs. Previously attempted to filter out local paths and keep only web URLs, but this caused issues with Playnite UI display and was not needed for the API integration.

### Features

* simplify library sync by removing image URL enrichment ([0ffb20f](https://github.com/game-scrobbler/gs-playnite/commit/0ffb20f486338f3416b666256f5e2c6a45f9b2ed))
* **ui:** update plugin icon and sidebar icon with new brand design ([944659b](https://github.com/game-scrobbler/gs-playnite/commit/944659bedb54c130a28d887fd72d10af2d4ead09))

## [0.10.3](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.10.2...GsPlugin-v0.10.3) (2025-10-24)


### Bug Fixes

* **ci:** improve PowerShell script to handle changelog parsing edge cases ([e4405a6](https://github.com/game-scrobbler/gs-playnite/commit/e4405a6c3685bc2788b11a5cf1e90c9a50665dfa))

## [0.10.2](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.10.1...GsPlugin-v0.10.2) (2025-10-24)


### Bug Fixes

* **ci:** fix YAML generation in update-installer-manifest script ([6e8e36b](https://github.com/game-scrobbler/gs-playnite/commit/6e8e36be7ba53538048773cc6a4d6314a648f543))

## [0.10.1](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.10.0...GsPlugin-v0.10.1) (2025-10-24)


### Bug Fixes

* **ci:** automate installer_manifest.yaml updates and add missing versions ([0c8f750](https://github.com/game-scrobbler/gs-playnite/commit/0c8f7501da61fc23f4647bbe15096a330c3b2441))
* improve performance and error handling across multiple components ([1168593](https://github.com/game-scrobbler/gs-playnite/commit/116859303d2003b3c18d0884e7b8dea9011457df))

## [0.10.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.9.0...GsPlugin-v0.10.0) (2025-10-16)


### Features

* **sentry:** add user control for error reporting and scrobbling tracking ([e055acb](https://github.com/game-scrobbler/gs-playnite/commit/e055acb6b388c61c5eef1915acf6f0505fe1a98c))

## [0.9.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.8.0...GsPlugin-v0.9.0) (2025-10-16)


### Features

* **ci:** integrate Sentry release management in GitHub Actions ([226e7a0](https://github.com/game-scrobbler/gs-playnite/commit/226e7a066b51b206acc658de56399451a2c3c9ce))

## [0.8.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.7.0...GsPlugin-v0.8.0) (2025-10-15)


### Features

* **api:** add support for asynchronous operations ([c50d466](https://github.com/game-scrobbler/gs-playnite/commit/c50d466aa12ebdcbcb9a71155aee1074ad57fc6a))

## [0.7.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.6.2...GsPlugin-v0.7.0) (2025-10-12)


### ⚠ BREAKING CHANGES

* **git-hooks:** Commit messages must now follow the Conventional Commits specification to ensure proper versioning and release notes.

### Features

* **api:** add support for Git operations and API URLs ([8fd2cd9](https://github.com/game-scrobbler/gs-playnite/commit/8fd2cd9ecaff4561b9f95bb522d3d9379a1091db))
* **git-hooks:** enhance hooks and add automated versioning ([257c47e](https://github.com/game-scrobbler/gs-playnite/commit/257c47eeddaf8bf50941b903083ff2e307d18c8c))

## [0.6.2](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.6.1...GsPlugin-v0.6.2) (2025-10-02)


### Bug Fixes

* **dependencies**: Fix System.Text.Json version compatibility with Sentry 5.15.1
  - Downgraded System.Text.Json from 9.0.9 to 6.0.10 to match Sentry requirements
  - Downgraded System.Text.Encodings.Web from 9.0.9 to 6.0.0 for compatibility
  - Updated System.Memory reference from 4.0.5.0 to 4.0.1.2 to match actual package version
  - Fixed FileNotFoundException errors during plugin initialization
  - Updated all assembly binding redirects to match installed package versions

## [0.6.1](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.6.0...GsPlugin-v0.6.1) (2025-09-24)


### Bug Fixes

* Add pre-commit hook for automatic code formatting ([b3ba718](https://github.com/game-scrobbler/gs-playnite/commit/b3ba71825a8677a7889ed0a8a37f1ea787f47d05))
* dump version ([70a636a](https://github.com/game-scrobbler/gs-playnite/commit/70a636ab2dbe957c95e968e6a3eef2ae23998d8f))

## [0.6.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.5.0...GsPlugin-v0.6.0) (2025-09-22)

### 🚀 Major Features

* **Circuit Breaker Pattern**: Implemented advanced fault tolerance with automatic failure detection and recovery
* **Exponential Backoff Retry Logic**: Added intelligent retry mechanism with jitter to prevent thundering herd problems
* **Global Exception Protection**: Enhanced UnobservedTaskException handling to prevent application crashes
* **Enhanced Logging**: Added contextual logging with game IDs, session IDs, and detailed error information

### 🛡️ Reliability Improvements

* **API Input Validation**: Comprehensive null and empty string validation across all API endpoints
* **JSON Deserialization Safety**: Added safe JSON parsing with error recovery and detailed logging
* **Session Management**: Enhanced null safety checks in game session tracking
* **Error Context**: Improved error messages with game context for better debugging

### 📦 Dependencies

* **Sentry**: Updated from 5.1.0 to 5.15.1 for improved error tracking and performance
* **PlayniteSDK**: Updated from 6.11.0 to 6.12.0 for latest platform features
* **System Libraries**: Updated all System.* packages to latest stable versions for better compatibility
* **Microsoft.Web.WebView2**: Updated to 1.0.3485.44 for enhanced web view functionality

### 🔧 Technical Improvements

* **Assembly Binding**: Updated all assembly redirects for latest dependency versions
* **Build Configuration**: Enhanced MSBuild configuration with proper NuGet package management
* **Code Quality**: Added comprehensive code analysis with Microsoft.CodeAnalysis.NetAnalyzers 9.0.0

### 🐛 Bug Fixes

* **UnobservedTaskException**: Fixed crash issues by implementing proper task exception observation
* **Null Reference Exceptions**: Resolved null reference issues in game session handling
* **API Response Parsing**: Fixed argument null exceptions in API response deserialization
* **Memory Leaks**: Improved resource cleanup and disposal patterns

### 📚 Documentation

* **README Updates**: Comprehensive documentation of new reliability features and architecture
* **Code Comments**: Enhanced inline documentation for better maintainability
* **Architecture Diagrams**: Updated project structure to reflect new components

## [0.5.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.4.0...GsPlugin-v0.5.0) (2025-06-12)


### Features

* release 0.5 ([04bbadb](https://github.com/game-scrobbler/gs-playnite/commit/04bbadb5d87354685669b099e15fe30b386b13b1))

## [0.4.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.3.0...GsPlugin-v0.4.0) (2025-02-19)


### Features

* add Privacy Controls to plugin settings ([3e0d8f9](https://github.com/game-scrobbler/gs-playnite/commit/3e0d8f99ceb6d07256f9691401d68d4c27d0182d))
* add ShowNonBlockingNotification for visibility in development ([7228c4c](https://github.com/game-scrobbler/gs-playnite/commit/7228c4cd680c5d413bc3a8216b7d7a2cd1f13abf))
* added dark mode ([952dc26](https://github.com/game-scrobbler/gs-playnite/commit/952dc26634abaa3891ecaee45f1c8aa78eded166))
* updated setting so user can copy their ID ([bdf5a02](https://github.com/game-scrobbler/gs-playnite/commit/bdf5a025798170b2aaf695fc29fe540c0ea87188))


### Bug Fixes

* address concerns of migrating user_id ([8003277](https://github.com/game-scrobbler/gs-playnite/commit/8003277bdfdeda5d84d0527f7e02b36203ff1909))
* set different sentry Environment for development and production ([608de0a](https://github.com/game-scrobbler/gs-playnite/commit/608de0a2c6a62c6bcc9a08a8e3e05169b10f4aca))
* fix wrong session_id model ([d0914c1](https://github.com/game-scrobbler/gs-playnite/commit/d0914c1a88d680d7ee31e95336c06cd7b1108d37))

## [0.3.0](https://github.com/game-scrobbler/gs-playnite/compare/GsPlugin-v0.2.0...GsPlugin-v0.3.0) (2025-02-10)


### Features

* add favicon to project ([f5ce14c](https://github.com/game-scrobbler/gs-playnite/commit/f5ce14c6ee26e62d12bb2cbec5efa0e901367d14))
* added sentry logs and ver to the web view link ([c9d3650](https://github.com/game-scrobbler/gs-playnite/commit/c9d365081132933d251c54dd6909fe4566f0cf31))
* added sentry package(not implemented) and resolved conflicts. ([e1e7adc](https://github.com/game-scrobbler/gs-playnite/commit/e1e7adc65e41397bc4db73c27e6a7dbdd0bfb662))


### Bug Fixes

* added sync on app exit ([3131cd0](https://github.com/game-scrobbler/gs-playnite/commit/3131cd0d2b432f79007238a73105542dc48a985b))
* remove extra lines ([eed04ef](https://github.com/game-scrobbler/gs-playnite/commit/eed04efcb94fd155f3fd8864faf99b2c8f8487ae))
* the data is now sync when the game library is updated ([c274b2e](https://github.com/game-scrobbler/gs-playnite/commit/c274b2e8fa28a34af29f9065257ca8185c96dd98))

## [0.2.0](https://github.com/game-scrobbler/gs-playnite/releases/tag/GsPlugin-v0.2.0) (2025-02-06)


### Features

* add permissions ([6f486b3](https://github.com/game-scrobbler/gs-playnite/commit/6f486b37b4a35bd65a5d5374f1ebb86dfe6c07ef))
* api fully implement and GUID ([1b99895](https://github.com/game-scrobbler/gs-playnite/commit/1b99895548f6f0f0ef09fe7723b24aa370620821))
* init commit ([0a002fc](https://github.com/game-scrobbler/gs-playnite/commit/0a002fcd88e799ca70d61ab61d7cf71b9fd187cf))
* update manifests and icon ([cf1199d](https://github.com/game-scrobbler/gs-playnite/commit/cf1199deaa22fa2317396e406b94c6d0335ffa1f))
* updated the Ifarame ([bf610bc](https://github.com/game-scrobbler/gs-playnite/commit/bf610bc0eb403d975aabf37ca488d79c6b556517))


### Bug Fixes

* added one log for onAppStart ([fe1de34](https://github.com/game-scrobbler/gs-playnite/commit/fe1de344d25aa47aed9b64c7a5ee905c5803c9c8))
* change release draft status ([aa82c2d](https://github.com/game-scrobbler/gs-playnite/commit/aa82c2dea8bee719a20fb59193d3320e934635b2))
* changed to Utf8Json ([63afa08](https://github.com/game-scrobbler/gs-playnite/commit/63afa08d883b40b06b9fefb125909c11f39d1a93))
* dummy release for ci fix ([7ab7d58](https://github.com/game-scrobbler/gs-playnite/commit/7ab7d58e6f57e767135c06d200c65eaa99d8cfef))
* release please config typo ([96decf2](https://github.com/game-scrobbler/gs-playnite/commit/96decf2e1c10436a4d40519f134628683a0e2aa0))
* release process of pext file ([65d97a3](https://github.com/game-scrobbler/gs-playnite/commit/65d97a350b4d52935945c097284e342e8b0f449c))
* remove ignored files ([aa8faa1](https://github.com/game-scrobbler/gs-playnite/commit/aa8faa10a426bcfbce62a36c19269781899037ae))
* remove Links from addon manifest ([92a570a](https://github.com/game-scrobbler/gs-playnite/commit/92a570aa1cf09868275149e956759488b6408fbc))
* removed all logs ([60fb3e6](https://github.com/game-scrobbler/gs-playnite/commit/60fb3e63978b0d6ba6305b80d11299a80a784c74))
* start api wrong tag ([91b0c24](https://github.com/game-scrobbler/gs-playnite/commit/91b0c243bbec236ad730ca0604ed8dc3be8bae4c))
* sync api ([4197c40](https://github.com/game-scrobbler/gs-playnite/commit/4197c408d40e5352da62f4645f6e2dd50b9b79d7))
* type of manifest should be Generic not GenericPlugin ([0b5ed04](https://github.com/game-scrobbler/gs-playnite/commit/0b5ed043f8c4d0482f44c7209c425ec981d8e103))
* update gitignore ([ef17cc9](https://github.com/game-scrobbler/gs-playnite/commit/ef17cc9654ceaa31974f6ab9cee252e80843a718))
