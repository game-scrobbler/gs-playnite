using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
using Playnite.SDK;
using Playnite.SDK.Events;
using Sentry;
using Xunit;

namespace GsPlugin.Tests {
    [Collection("StaticManagerTests")]
    public class GsTelemetryTests {
        [Fact]
        public async Task SentryLifecycle_StopsOwnedSdkAndAutomaticTrafficWhenDisabled() {
            using (var temp = CreateWithTelemetryAllowed()) {
                var transport = new CountingHandler();
                try {
                    Exception initializationError = null;
                    GsSentry.InitializeWithHandler(() => transport, error => initializationError = error);
                    Assert.True(GsSentry.IsInitialized, "Plugin Sentry initialization failed: " + initializationError);
                    Assert.True(SentrySdk.IsEnabled, "The Sentry hub is disabled after initialization.");
                    GsSentry.CaptureMessage("synthetic startup test");
                    await SentrySdk.FlushAsync(TimeSpan.FromSeconds(2));
                    Assert.True(transport.Calls > 0, "No synthetic envelope reached the mock transport.");

                    GsDataManager.MutateAndSave(d => d.UpdateFlags(true, false, true));
                    var beforeShutdown = transport.Calls;
                    GsSentry.ApplyPreferences();
                    Assert.False(GsSentry.IsInitialized);
                    Assert.Equal(beforeShutdown, transport.Calls);
                    GsSentry.CaptureException(new InvalidOperationException("synthetic disabled error"));
                    Assert.Equal(beforeShutdown, transport.Calls);
                }
                finally {
                    GsSentry.Shutdown();
                }
            }
        }

        [Fact]
        public void Initialize_WithTelemetryDisabled_InitializesTypeWithoutStartingSdk() {
            using (var temp = CreateWithTelemetryAllowed()) {
                GsDataManager.MutateAndSave(d => d.UpdateFlags(true, false, true));
                // Exercises the same static initializer that previously threw on plugin startup.
                GsSentry.Initialize();
                GsSentry.ApplyPreferences();
                GsPostHog.ApplyPreferences();
                Assert.False(GsSentry.IsInitialized);
            }
        }

        [Fact]
        public void Initialize_OutsidePlaynite_NeverStartsTheProductionSdk() {
            using (var temp = CreateWithTelemetryAllowed()) {
                try {
                    Assert.True(GsTelemetryConsent.HasConsent("no-sentry"));
                    GsSentry.Initialize();
                    Assert.False(GsSentry.IsInitialized);
                    GsSentry.ApplyPreferences();
                    Assert.False(GsSentry.IsInitialized);
                }
                finally {
                    GsSentry.Shutdown();
                }
            }
        }

        [Theory]
        [InlineData("Playnite.DesktopApp", true)]
        [InlineData("Playnite.FullscreenApp", true)]
        [InlineData("playnite.desktopapp", true)]
        [InlineData("testhost", false)]
        [InlineData("testhost.x86", false)]
        [InlineData("PlayniteToolbox", false)]
        [InlineData("Playnite.TestHost", false)]
        [InlineData("Playnite.DesktopApp.Tests", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsPlayniteProcessName_AcceptsOnlyPlayniteExecutables(string name, bool expected) {
            Assert.Equal(expected, GsSentry.IsPlayniteProcessName(name));
        }

        [Theory]
        [InlineData(@"Could not read C:\Users\Alice\AppData\state.json", @"Could not read C:\Users\%USER%\AppData\state.json")]
        [InlineData(@"Could not read 'D:\Users\Alice Jones\state.json'", @"Could not read 'C:\Users\%USER%\state.json'")]
        [InlineData(@"C:\Users\کاربر\state.json", @"C:\Users\%USER%\state.json")]
        [InlineData("No user path here", "No user path here")]
        public void ScrubText_RemovesProfileNameWithoutBreakingThePath(string input, string expected) {
            Assert.Equal(expected, GsSentry.ScrubText(input));
        }

        [Fact]
        public void ScrubText_FailsClosedWhenTheMatchTimesOut() {
            // Nested quantifiers backtrack exponentially on a near miss, so this cannot finish
            // within the timeout. Scrub() sends an event unscrubbed if ScrubText throws, so the
            // timeout has to come back as a redaction, never as the original value.
            var slow = new Regex(@"(a+)+\\Users", RegexOptions.None, TimeSpan.FromMilliseconds(1));
            var input = @"C:\Users\Alice\" + new string('a', 40) + "!";

            var scrubbed = GsSentry.ScrubText(input, slow);

            Assert.Equal(GsSentry.ScrubTimedOutPlaceholder, scrubbed);
            Assert.DoesNotContain("Alice", scrubbed);
        }

        [Theory]
        [InlineData(@"D:\Profiles\Alice", @"Error in D:\Profiles\Alice\AppData\state.json", @"Error in C:\Users\%USER%\AppData\state.json")]
        [InlineData(@"D:\Profiles\Alice", @"'d:\profiles\ALICE'", @"'C:\Users\%USER%'")]
        [InlineData(@"D:\Profiles\Alice\", @"D:\Profiles\Alice", @"C:\Users\%USER%")]
        [InlineData(@"D:\Profiles\Alice (QA)+", @"D:\Profiles\Alice (QA)+\state.json", @"C:\Users\%USER%\state.json")]
        [InlineData(@"D:\Profiles\Alice", @"D:\Profiles\AliceOther\state.json", @"D:\Profiles\AliceOther\state.json")]
        [InlineData(null, "No user path here", "No user path here")]
        [InlineData("", "No user path here", "No user path here")]
        [InlineData("", @"C:\Users\Alice\state.json", @"C:\Users\%USER%\state.json")]
        [InlineData(@"D:\Profiles\Alice", @"C:\Users\Bob\state.json", @"C:\Users\%USER%\state.json")]
        public void ProfileRedaction_SupportsRelocatedRootsAndSafeFallback(string profileRoot, string input, string expected) {
            var regex = GsSentry.CreateUserProfilePathRegex(profileRoot);
            Assert.Equal(expected, regex.Replace(input, @"C:\Users\%USER%"));
        }

        [Theory]
        [InlineData("no-sentry")]
        [InlineData("no-posthog")]
        public async Task Transport_DiscardsBufferedWorkAfterPreferenceWithdrawal(string flag) {
            using (var temp = CreateWithTelemetryAllowed()) {
                var transport = new CountingHandler();
                var consent = new GsTelemetryConsent(flag);
                using (var client = new HttpClient(new GsTelemetryConsentHandler(consent, transport))) {
                    using (await client.PostAsync("https://telemetry.invalid/batch", new StringContent("before"))) { }
                    Assert.Equal(1, transport.Calls);

                    GsDataManager.MutateAndSave(d => d.Flags.Add(flag));
                    using (await client.PostAsync("https://telemetry.invalid/batch", new StringContent("buffered"))) { }
                    Assert.Equal(1, transport.Calls);

                    consent.Revoke();
                    GsDataManager.MutateAndSave(d => d.Flags.Remove(flag));
                    using (await client.PostAsync("https://telemetry.invalid/batch", new StringContent("old-worker"))) { }
                    Assert.Equal(1, transport.Calls);
                    Assert.True(new GsTelemetryConsent(flag).IsAllowed);
                }
            }
        }

        [Theory]
        [InlineData("no-sentry")]
        [InlineData("no-posthog")]
        public async Task Transport_StopsAutomaticTrafficAfterDataDeletion(string flag) {
            using (var temp = CreateWithTelemetryAllowed()) {
                var transport = new CountingHandler();
                using (var client = new HttpClient(new GsTelemetryConsentHandler(new GsTelemetryConsent(flag), transport))) {
                    GsDataManager.PerformOptOut();
                    using (await client.PostAsync("https://telemetry.invalid/session", new StringContent("automatic-session-end"))) { }
                    Assert.Equal(0, transport.Calls);
                }
            }
        }

        [Theory]
        [InlineData("no-sentry")]
        [InlineData("no-posthog")]
        public async Task Transport_StaysBlockedWhileRestartIsPending(string flag) {
            using (var temp = CreateWithTelemetryAllowed()) {
                var transport = new CountingHandler();
                using (var client = new HttpClient(new GsTelemetryConsentHandler(new GsTelemetryConsent(flag), transport))) {
                    GsDataManager.PerformOptOut();
                    Assert.True(GsDataManager.PerformOptIn());
                    using (await client.PostAsync("https://telemetry.invalid/session", new StringContent("pending-restart"))) { }
                    Assert.Equal(0, transport.Calls);
                    Assert.False(GsTelemetryConsent.HasConsent(flag));
                }
            }
        }

        [Theory]
        [InlineData("no-sentry")]
        [InlineData("no-posthog")]
        public async Task Transport_SendsNothingUntilTheUserAnswers(string flag) {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var transport = new CountingHandler();
                using (var client = new HttpClient(new GsTelemetryConsentHandler(new GsTelemetryConsent(flag), transport))) {
                    using (await client.PostAsync("https://telemetry.invalid/batch", new StringContent("undecided"))) { }
                    Assert.Equal(0, transport.Calls);
                    Assert.False(GsTelemetryConsent.HasConsent(flag));
                }
            }
        }

        [Fact]
        public void UndecidedUser_SeesBothSwitchesOff_AndSavingThePageIsAnAnswer() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var settings = new GsPluginSettings { DisablePostHog = true };
                GsPluginSettingsViewModel.ResolveUndecidedTelemetry(settings);
                Assert.True(settings.DisableSentry);
                Assert.True(settings.DisablePostHog);
                GsPluginSettingsViewModel.ApplySettingsToData(settings);
                Assert.False(GsDataManager.Data.TelemetryChoiceMade);

                settings.DisableSentry = false;
                GsPluginSettingsViewModel.ApplySettingsToData(settings, isTelemetryChoice: true);
                Assert.True(GsTelemetryConsent.HasConsent("no-sentry"));
                Assert.False(GsTelemetryConsent.HasConsent("no-posthog"));

                // A later load applies the stored settings and must not undo the answer.
                GsPluginSettingsViewModel.ResolveUndecidedTelemetry(settings);
                GsPluginSettingsViewModel.ApplySettingsToData(settings);
                Assert.False(settings.DisableSentry);
                Assert.True(GsDataManager.Data.TelemetryChoiceMade);
            }
        }

        [Fact]
        public void SavingAnotherSetting_IsNotAnAnswerAndKeepsTheEarlierChoices() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var settings = new GsPluginSettings { DisablePostHog = true };
                var offered = GsPluginSettingsViewModel.ResolveUndecidedTelemetry(settings);

                bool? storedSentryOff = null;
                bool? storedPostHogOff = null;
                settings.Theme = "Light";
                GsPluginSettingsViewModel.SavePage(settings, offered, s => {
                    storedSentryOff = s.DisableSentry;
                    storedPostHogOff = s.DisablePostHog;
                });

                Assert.False(GsDataManager.Data.TelemetryChoiceMade);
                Assert.Equal("Light", GsDataManager.Data.Theme);
                Assert.False(GsTelemetryConsent.HasConsent("no-sentry"));
                Assert.False(storedSentryOff);
                Assert.True(storedPostHogOff);
                Assert.True(settings.DisableSentry);

                // The next start must still ask about the one that was not turned off.
                Assert.Equal(offered, GsPluginSettingsViewModel.ResolveUndecidedTelemetry(
                    new GsPluginSettings { DisableSentry = false, DisablePostHog = true }));
            }
        }

        [Fact]
        public void TurningASwitchOnInSettings_IsAnAnswer() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var settings = new GsPluginSettings();
                var offered = GsPluginSettingsViewModel.ResolveUndecidedTelemetry(settings);
                settings.DisablePostHog = false;
                int saves = 0;
                GsPluginSettingsViewModel.SavePage(settings, offered, s => saves++);

                Assert.Equal(1, saves);
                Assert.True(GsTelemetryConsent.HasConsent("no-posthog"));
                Assert.False(GsTelemetryConsent.HasConsent("no-sentry"));

                // Turning it off again later is kept.
                settings.DisablePostHog = true;
                GsPluginSettingsViewModel.SavePage(settings, offered, s => saves++);
                Assert.True(GsDataManager.Data.TelemetryChoiceMade);
                Assert.False(GsTelemetryConsent.HasConsent("no-posthog"));
            }
        }

        [Fact]
        public void UserWhoHadDisabledBoth_IsNotAsked() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                GsPluginSettingsViewModel.ResolveUndecidedTelemetry(
                    new GsPluginSettings { DisableSentry = true, DisablePostHog = true });
                Assert.True(GsDataManager.Data.TelemetryChoiceMade);
            }
        }

        [Fact]
        public void UndecidedUser_NeitherSdkStartsNorCaptures() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                GsPostHog.Initialize();
                GsSentry.InitializeWithHandler(() => new CountingHandler());
                GsPostHog.CapturePluginStarted(isFirstRun: true);
                GsSentry.CaptureMessage("undecided");
                GsSentry.CaptureException(new InvalidOperationException("undecided"));
                GsSentry.AddBreadcrumb("undecided");
                Assert.False(SentrySdk.IsEnabled);
                Assert.Null(typeof(GsPostHog)
                    .GetField("_client", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null));
            }
        }

        [Fact]
        public void Question_IsAskedOnceAndStoresTheAnswer() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                int shown = 0;
                var answers = new List<GsTelemetryAnswer>();
                Func<GsTelemetryAnswer> show = () => {
                    shown++;
                    return new GsTelemetryAnswer(errorReports: true, usageData: false);
                };
                Action<GsTelemetryAnswer> save = answer => {
                    answers.Add(answer);
                    GsDataManager.MutateAndSave(d => d.TelemetryChoiceMade = true);
                };

                Assert.True(GsTelemetryQuestion.Ask(show, () => false, save, isFirstRun: false));
                Assert.False(GsTelemetryQuestion.Ask(show, () => false, save, isFirstRun: false));

                Assert.Equal(1, shown);
                Assert.Equal(new GsTelemetryAnswer(true, false), Assert.Single(answers));
            }
        }

        [Fact]
        public void Question_StoresNothingWhenPlayniteStopsWhileItIsOpen() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                int shown = 0;
                bool saved = false;
                Assert.False(GsTelemetryQuestion.Ask(
                    () => { shown++; return new GsTelemetryAnswer(true, true); },
                    () => shown > 0, answer => saved = true, false));
                Assert.Equal(1, shown);
                Assert.False(saved);
            }
        }

        [Fact]
        public void Window_StartsEmptyAndAllowsNothingUntilSaved() {
            RunOnSta(() => {
                var view = new GsTelemetryQuestionView(new GsTelemetryAnswer(true, true));
                Assert.False(view.ErrorReportsBox.IsChecked);
                Assert.False(view.UsageDataBox.IsChecked);

                view.ChooseButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                // Ticked, but the window is closed without Save.
                view.UsageDataBox.IsChecked = true;
                Assert.Equal(default(GsTelemetryAnswer), view.Answer);

                bool closed = false;
                view.Answered += (sender, args) => closed = true;
                view.SaveButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.True(closed);
                Assert.Equal(new GsTelemetryAnswer(false, true), view.Answer);
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Window_OneClickAllowsOrRefusesBoth(bool isAllowed) {
            RunOnSta(() => {
                var view = new GsTelemetryQuestionView(new GsTelemetryAnswer(true, true));
                int answered = 0;
                view.Answered += (sender, args) => answered++;
                (isAllowed ? view.AllowButton : view.RefuseButton)
                    .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.Equal(1, answered);
                Assert.Equal(new GsTelemetryAnswer(isAllowed, isAllowed), view.Answer);
            });
        }

        [Fact]
        public void Window_OpensThePrivacyPolicyWithoutAnswering() {
            RunOnSta(() => {
                string opened = null;
                var view = new GsTelemetryQuestionView(
                    new GsTelemetryAnswer(true, false), isFullscreen: false, openUrl: url => opened = url);
                view.Answered += (sender, args) => Assert.Fail("Opening the policy is not an answer.");
                view.PolicyLink.DoClick();
                Assert.Equal("https://gamescrobbler.com/privacy", opened);
                Assert.Equal(default(GsTelemetryAnswer), view.Answer);
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ShownWindow_AllowsTheTickedChoiceOnlyWhenSaved(bool isSaved) {
            RunOnSta(() => {
                var dialogs = new WindowDialogsProxy(window => {
                    var view = (GsTelemetryQuestionView)window.Content;
                    view.ChooseButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    view.ErrorReportsBox.IsChecked = true;
                    if (isSaved) {
                        view.SaveButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    }
                    else {
                        window.Close();
                    }
                });

                // Returns only once the window is closed, so Save must close it.
                var answer = GsTelemetryQuestion.ShowWindow(
                    (IDialogsFactory)dialogs.GetTransparentProxy(), new GsTelemetryAnswer(true, true));

                Assert.Equal(new GsTelemetryAnswer(isSaved, false), answer);
                Assert.True(dialogs.Options.ShowCloseButton);
            });
        }

        [Theory]
        [InlineData(false, ControllerInput.A, ControllerInput.B)]
        [InlineData(true, ControllerInput.B, ControllerInput.A)]
        public void FullscreenWindow_CanBeAnsweredWithAController(
            bool isSwapped, ControllerInput confirm, ControllerInput cancel) {
            RunOnSta(() => {
                var dialogs = new WindowDialogsProxy(window => {
                    var view = (GsTelemetryQuestionView)window.Content;

                    // Only the confirm button acts, and only when it goes down.
                    GsTelemetryQuestion.OnControllerButton(cancel, ControllerInputState.Pressed, isSwapped);
                    GsTelemetryQuestion.OnControllerButton(confirm, ControllerInputState.Released, isSwapped);
                    Assert.False(view.ErrorReportsBox.IsLoaded);

                    // "Choose" has the focus from the start, then the first checkbox.
                    GsTelemetryQuestion.OnControllerButton(confirm, ControllerInputState.Pressed, isSwapped);
                    Assert.True(view.ErrorReportsBox.IsLoaded);
                    Assert.False(view.ErrorReportsBox.IsChecked);
                    GsTelemetryQuestion.OnControllerButton(confirm, ControllerInputState.Pressed, isSwapped);
                    Assert.True(view.ErrorReportsBox.IsChecked);

                    view.SaveButton.Focus();
                    GsTelemetryQuestion.OnControllerButton(confirm, ControllerInputState.Pressed, isSwapped);
                });

                var answer = GsTelemetryQuestion.ShowWindow(
                    (IDialogsFactory)dialogs.GetTransparentProxy(), new GsTelemetryAnswer(true, true), isFullscreen: true);

                Assert.Equal(new GsTelemetryAnswer(true, false), answer);

                // Without a question on screen the button does nothing.
                GsTelemetryQuestion.OnControllerButton(confirm, ControllerInputState.Pressed, isSwapped);
            });
        }

        /// <summary>Gives out a real window and acts on it once it is shown.</summary>
        private sealed class WindowDialogsProxy : RealProxy {
            private readonly Action<Window> _onShown;

            public WindowDialogsProxy(Action<Window> onShown) : base(typeof(IDialogsFactory)) {
                _onShown = onShown;
            }

            public WindowCreationOptions Options { get; private set; }

            public override IMessage Invoke(IMessage message) {
                var call = (IMethodCallMessage)message;
                object result = null;
                if (call.MethodName == nameof(IDialogsFactory.CreateWindow)) {
                    Options = (WindowCreationOptions)call.InArgs[0];
                    var window = new Window { ShowActivated = false, ShowInTaskbar = false };
                    window.ContentRendered += (sender, args) => {
                        try { _onShown(window); }
                        finally { window.Close(); }
                    };
                    result = window;
                }
                return new ReturnMessage(result, null, 0, call.LogicalCallContext, call);
            }
        }

        [Fact]
        public void ChoiceDisabledBefore_IsNotOfferedAndStaysOff() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var offered = GsPluginSettingsViewModel.ResolveUndecidedTelemetry(
                    new GsPluginSettings { DisableSentry = true });
                Assert.Equal(new GsTelemetryAnswer(false, true), offered);
                RunOnSta(() => {
                    var view = new GsTelemetryQuestionView(offered);
                    Assert.Null(view.ChooseButton);
                    view.AllowButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.Equal(new GsTelemetryAnswer(false, true), view.Answer);
                });
            }
        }

        [Fact]
        public void RefusingBoth_IsPersistedAsAnAnswer() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var settings = new GsPluginSettings();
                GsPluginSettings persisted = null;
                GsPluginSettingsViewModel.SaveTelemetryChoice(settings, default(GsTelemetryAnswer), s => persisted = s);
                Assert.Same(settings, persisted);
                Assert.True(settings.DisableSentry);
                Assert.True(settings.DisablePostHog);
                Assert.True(GsDataManager.Data.TelemetryChoiceMade);
                Assert.Equal(GsTelemetryQuestion.TextVersion, GsDataManager.Data.TelemetryTextVersion);
                Assert.False(GsTelemetryConsent.HasConsent("no-sentry"));
                Assert.False(GsTelemetryConsent.HasConsent("no-posthog"));
            }
        }

        /// <summary>WPF elements need a single-threaded apartment, which xUnit does not provide.</summary>
        private static void RunOnSta(Action body) {
            Exception failure = null;
            var thread = new Thread(() => {
                try { body(); }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private static TempPluginDir CreateWithTelemetryAllowed() {
            var temp = TempPluginDir.CreateWithDataManager();
            GsDataManager.MutateAndSave(d => d.TelemetryChoiceMade = true);
            return temp;
        }

        private sealed class CountingHandler : HttpMessageHandler {
            public int Calls { get; private set; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
                Calls++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
            }
        }
    }
}
