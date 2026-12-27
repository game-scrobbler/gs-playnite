using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using Playnite.SDK;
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
        public async Task NothingIsSentBeforeTheUserAnswers(string flag) {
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
                GsPostHog.CapturePluginStarted(isFirstRun: true);
                GsSentry.CaptureMessage("undecided");
                GsSentry.CaptureException(new InvalidOperationException("undecided"));
                GsSentry.AddBreadcrumb("undecided");
                Assert.False(SentrySdk.IsEnabled);
                Assert.Null(typeof(GsPostHog)
                    .GetField("_client", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null));
            }
        }

        [Theory]
        [InlineData(0, true, true)]
        [InlineData(1, true, false)]
        [InlineData(2, false, false)]
        [InlineData(-1, false, false)] // closed without an option
        public void Question_StoresTheChosenAnswerAndIsNotAskedAgain(int option, bool errors, bool usage) {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var proxy = new AnsweringDialogsProxy(option);
                var dialogs = (IDialogsFactory)proxy.GetTransparentProxy();
                var answers = new List<Tuple<bool, bool>>();
                Action<bool, bool> save = (allowErrors, allowUsage) => {
                    answers.Add(Tuple.Create(allowErrors, allowUsage));
                    GsDataManager.MutateAndSave(d => d.TelemetryChoiceMade = true);
                };

                Assert.True(GsTelemetryQuestion.Ask(dialogs, () => false, save, isFirstRun: false));
                Assert.False(GsTelemetryQuestion.Ask(dialogs, () => false, save, isFirstRun: false));

                Assert.Equal(1, proxy.Calls);
                Assert.Equal(Tuple.Create(errors, usage), Assert.Single(answers));
            }
        }

        [Fact]
        public void Question_StoresNothingWhenPlayniteStopsWhileItIsOpen() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var proxy = new AnsweringDialogsProxy(0);
                bool saved = false;
                Assert.False(GsTelemetryQuestion.Ask(
                    (IDialogsFactory)proxy.GetTransparentProxy(), () => proxy.Calls > 0, (e, u) => saved = true, false));
                Assert.Equal(1, proxy.Calls);
                Assert.False(saved);
            }
        }

        [Fact]
        public void RefusingBoth_IsPersistedAsAnAnswer() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var settings = new GsPluginSettings();
                GsPluginSettings persisted = null;
                GsPluginSettingsViewModel.SaveTelemetryChoice(settings, false, false, s => persisted = s);
                Assert.Same(settings, persisted);
                Assert.True(settings.DisableSentry);
                Assert.True(settings.DisablePostHog);
                Assert.True(GsDataManager.Data.TelemetryChoiceMade);
                Assert.False(GsTelemetryConsent.HasConsent("no-sentry"));
                Assert.False(GsTelemetryConsent.HasConsent("no-posthog"));
            }
        }

        private sealed class AnsweringDialogsProxy : RealProxy {
            private readonly int _option;
            public int Calls { get; private set; }

            public AnsweringDialogsProxy(int option) : base(typeof(IDialogsFactory)) {
                _option = option;
            }

            public override IMessage Invoke(IMessage message) {
                var call = (IMethodCallMessage)message;
                var options = call.Args[call.ArgCount - 1] as List<MessageBoxOption>;
                if (call.MethodName != "ShowMessage" || options == null) {
                    return new ReturnMessage(new InvalidOperationException("Unexpected Dialogs call: " + call.MethodName), call);
                }

                Calls++;
                var answer = _option < 0 ? null : options[_option];
                return new ReturnMessage(answer, null, 0, call.LogicalCallContext, call);
            }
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
