using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
using Playnite.SDK;
using Playnite.SDK.Events;
using Xunit;

namespace GsPlugin.Tests {
    [Collection("StaticManagerTests")]
    public class AccountLinkingUxTests {
        private sealed class StubHttpHandler : HttpMessageHandler {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

            public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) {
                _responder = responder;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
                return Task.FromResult(_responder(request));
            }
        }

        private sealed class CapturingPlayniteProxy : RealProxy {
            private readonly string _dialogResultName;
            public string LastMessage { get; private set; }
            public string LastCaption { get; private set; }
            public List<string> Messages { get; } = new List<string>();

            public CapturingPlayniteProxy(Type interfaceType, string dialogResultName = "Yes") : base(interfaceType) {
                _dialogResultName = dialogResultName;
            }

            public override IMessage Invoke(IMessage message) {
                var call = (IMethodCallMessage)message;
                var method = (MethodInfo)call.MethodBase;
                object result;
                if (method.Name == "get_Dialogs") {
                    result = new CapturingDialogsProxy(method.ReturnType, _dialogResultName, this).GetTransparentProxy();
                }
                else {
                    return new ReturnMessage(new InvalidOperationException("Unexpected Playnite call: " + method.Name), call);
                }

                return new ReturnMessage(result, null, 0, call.LogicalCallContext, call);
            }

            internal void RecordDialog(string message, string caption) {
                LastMessage = message;
                LastCaption = caption;
                Messages.Add(message);
            }

            private sealed class CapturingDialogsProxy : RealProxy {
                private readonly string _dialogResultName;
                private readonly CapturingPlayniteProxy _parent;

                public CapturingDialogsProxy(Type interfaceType, string dialogResultName, CapturingPlayniteProxy parent)
                    : base(interfaceType) {
                    _dialogResultName = dialogResultName;
                    _parent = parent;
                }

                public override IMessage Invoke(IMessage message) {
                    var call = (IMethodCallMessage)message;
                    var method = (MethodInfo)call.MethodBase;
                    if (method.Name == "ShowMessage") {
                        var args = call.Args;
                        _parent.RecordDialog(
                            args.Length > 0 ? args[0] as string : null,
                            args.Length > 1 ? args[1] as string : null);
                        var result = Enum.Parse(method.ReturnType, _dialogResultName);
                        return new ReturnMessage(result, null, 0, call.LogicalCallContext, call);
                    }

                    return new ReturnMessage(new InvalidOperationException("Unexpected Dialogs call: " + method.Name), call);
                }
            }
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json) {
            return new HttpResponseMessage(statusCode) {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }

        private static GsAccountLinkingService CreateService(
            Func<HttpRequestMessage, HttpResponseMessage> responder,
            out CapturingPlayniteProxy proxy,
            string dialogResult = "Yes") {
            proxy = new CapturingPlayniteProxy(typeof(IPlayniteAPI), dialogResult);
            return new GsAccountLinkingService(
                new GsApiClient(new HttpClient(new StubHttpHandler(responder))),
                (IPlayniteAPI)proxy.GetTransparentProxy());
        }

        [Fact]
        public async Task LinkAccountAsync_StoresDisplayNameAndFiresLinkingStatusChanged() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                int statusChangedCount = 0;
                EventHandler handler = (s, e) => statusChangedCount++;
                GsAccountLinkingService.LinkingStatusChanged += handler;
                try {
                    var service = CreateService(
                        _ => JsonResponse(HttpStatusCode.OK, "{\"success\":true,\"userId\":\"user-123\",\"displayName\":\"PlayerOne\"}"),
                        out _);

                    var result = await service.LinkAccountAsync("valid-token", LinkingContext.AutomaticUri);

                    Assert.True(result.Success);
                    Assert.False(result.AlreadyLinkedToSameAccount);
                    Assert.Equal("user-123", result.UserId);
                    Assert.Equal("PlayerOne", result.DisplayName);
                    Assert.Equal("user-123", GsDataManager.Data.LinkedUserId);
                    Assert.Equal("PlayerOne", GsDataManager.Data.LinkedUserName);
                    Assert.Equal(1, statusChangedCount);
                }
                finally {
                    GsAccountLinkingService.LinkingStatusChanged -= handler;
                }
            }
        }

        [Fact]
        public async Task LinkAccountAsync_SameAccountSecondLink_MarksSameAccountPreservesNameAndRefreshesHub() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => {
                    d.LinkedUserId = "user-123";
                    d.LinkedUserName = "PlayerOne";
                });

                int statusChangedCount = 0;
                EventHandler handler = (s, e) => statusChangedCount++;
                GsAccountLinkingService.LinkingStatusChanged += handler;
                try {
                    var service = CreateService(
                        _ => JsonResponse(HttpStatusCode.OK, "{\"success\":true,\"userId\":\"user-123\",\"message\":\"Playnite account already linked\"}"),
                        out _);

                    var result = await service.LinkAccountAsync("second-token", LinkingContext.AutomaticUri);

                    Assert.True(result.Success);
                    Assert.True(result.AlreadyLinkedToSameAccount);
                    Assert.Equal("user-123", result.UserId);
                    Assert.Equal("PlayerOne", result.DisplayName);
                    Assert.Equal("PlayerOne", GsDataManager.Data.LinkedUserName);
                    Assert.Equal(1, statusChangedCount);
                }
                finally {
                    GsAccountLinkingService.LinkingStatusChanged -= handler;
                }
            }
        }

        [Fact]
        public async Task LinkAccountAsync_Conflict409_ReturnsAlreadyLinkedConflictWithoutOverwritingState() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => {
                    d.LinkedUserId = "user-123";
                    d.LinkedUserName = "PlayerOne";
                });

                var service = CreateService(
                    _ => JsonResponse(HttpStatusCode.Conflict, "{\"error\":\"This Playnite installation is already linked to another account\"}"),
                    out _);

                var result = await service.LinkAccountAsync("other-token", LinkingContext.AutomaticUri);

                Assert.False(result.Success);
                Assert.True(result.IsAlreadyLinkedConflict);
                Assert.Equal("user-123", GsDataManager.Data.LinkedUserId);
                Assert.Equal("PlayerOne", GsDataManager.Data.LinkedUserName);
            }
        }

        [Fact]
        public async Task UnlinkAccountAsync_ClearsLinkedUserNameAndFiresLinkingStatusChanged() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.SetInstallTokenIfActive("install-token");
                GsDataManager.MutateAndSave(d => {
                    d.LinkedUserId = "user-123";
                    d.LinkedUserName = "PlayerOne";
                });

                int statusChangedCount = 0;
                EventHandler handler = (s, e) => statusChangedCount++;
                GsAccountLinkingService.LinkingStatusChanged += handler;
                try {
                    var service = CreateService(
                        _ => JsonResponse(HttpStatusCode.OK, "{\"success\":true}"),
                        out _);

                    var result = await service.UnlinkAccountAsync();

                    Assert.True(result.Success);
                    Assert.Null(GsDataManager.Data.LinkedUserId);
                    Assert.Null(GsDataManager.Data.LinkedUserName);
                    Assert.Equal(1, statusChangedCount);
                }
                finally {
                    GsAccountLinkingService.LinkingStatusChanged -= handler;
                }
            }
        }

        [Fact]
        public void ShouldProceedWithRelinking_DoesNotExposeRawUuid() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                const string rawUuid = "550e8400-e29b-41d4-a716-446655440000";
                GsDataManager.MutateAndSave(d => {
                    d.LinkedUserId = rawUuid;
                    d.LinkedUserName = null;
                });

                var service = CreateService(
                    _ => JsonResponse(HttpStatusCode.OK, "{}"),
                    out var proxy,
                    dialogResult: "No");

                bool proceed = service.ShouldProceedWithRelinking();

                Assert.False(proceed);
                Assert.NotNull(proxy.LastMessage);
                Assert.DoesNotContain(rawUuid, proxy.LastMessage);
                Assert.Contains("another GameScrobbler account", proxy.LastMessage);
            }
        }

        [Fact]
        public async Task UriHandler_ConfirmedFreshLink_ShowsCleanMessageWithoutUuid() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                const string rawUuid = "550e8400-e29b-41d4-a716-446655440000";
                var service = CreateService(
                    _ => JsonResponse(HttpStatusCode.OK, "{\"success\":true,\"userId\":\"" + rawUuid + "\",\"displayName\":\"PlayerOne\"}"),
                    out var proxy,
                    dialogResult: "Yes");
                var handler = new GsUriHandler((IPlayniteAPI)proxy.GetTransparentProxy(), service);

                await handler.HandleUriRequestAsync(new PlayniteUriEventArgs {
                    Arguments = new[] { "link", "valid-token" }
                });

                Assert.Equal(2, proxy.Messages.Count);
                Assert.Contains("PlayerOne", proxy.LastMessage);
                Assert.DoesNotContain(rawUuid, proxy.LastMessage);
            }
        }

        [Fact]
        public async Task UriHandler_ConfirmedFreshLinkWithoutName_UsesGenericMessageWithoutUuid() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                const string rawUuid = "550e8400-e29b-41d4-a716-446655440000";
                var service = CreateService(
                    _ => JsonResponse(HttpStatusCode.OK, "{\"success\":true,\"userId\":\"" + rawUuid + "\"}"),
                    out var proxy,
                    dialogResult: "Yes");
                var handler = new GsUriHandler((IPlayniteAPI)proxy.GetTransparentProxy(), service);

                await handler.HandleUriRequestAsync(new PlayniteUriEventArgs {
                    Arguments = new[] { "link", "valid-token" }
                });

                Assert.Equal(2, proxy.Messages.Count);
                Assert.Contains("now linked to this PC", proxy.LastMessage);
                Assert.DoesNotContain(rawUuid, proxy.LastMessage);
            }
        }

        [Fact]
        public async Task UriHandler_ConfirmedSameAccountLink_ShowsInfoWithoutSwitchQuestion() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => {
                    d.LinkedUserId = "user-123";
                    d.LinkedUserName = "PlayerOne";
                });
                var service = CreateService(
                    _ => JsonResponse(HttpStatusCode.OK, "{\"success\":true,\"userId\":\"user-123\",\"message\":\"Playnite account already linked\"}"),
                    out var proxy,
                    dialogResult: "Yes");
                var handler = new GsUriHandler((IPlayniteAPI)proxy.GetTransparentProxy(), service);

                await handler.HandleUriRequestAsync(new PlayniteUriEventArgs {
                    Arguments = new[] { "link", "second-token" }
                });

                Assert.Equal(2, proxy.Messages.Count);
                Assert.Contains("already linked to PlayerOne", proxy.LastMessage);
                Assert.DoesNotContain("different account", proxy.LastMessage);
            }
        }

        [Fact]
        public async Task UriHandler_Confirmed409Conflict_ShowsDisconnectFirstMessage() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => {
                    d.LinkedUserId = "user-123";
                    d.LinkedUserName = "PlayerOne";
                });
                var service = CreateService(
                    _ => JsonResponse(HttpStatusCode.Conflict, "{\"error\":\"This Playnite installation is already linked to another account\"}"),
                    out var proxy,
                    dialogResult: "Yes");
                var handler = new GsUriHandler((IPlayniteAPI)proxy.GetTransparentProxy(), service);

                await handler.HandleUriRequestAsync(new PlayniteUriEventArgs {
                    Arguments = new[] { "link", "other-token" }
                });

                Assert.Equal(2, proxy.Messages.Count);
                Assert.Contains("already linked to PlayerOne", proxy.LastMessage);
                Assert.Contains("Disconnect", proxy.LastMessage);
            }
        }

        [Fact]
        public async Task UriHandler_DeclinedConfirmationWhenLocallyLinked_DoesNotCallServer() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => d.LinkedUserId = "user-123");
                int calls = 0;
                var service = CreateService(
                    _ => {
                        calls++;
                        return JsonResponse(HttpStatusCode.OK, "{\"success\":true,\"userId\":\"attacker\"}");
                    },
                    out var proxy,
                    dialogResult: "No");
                var handler = new GsUriHandler((IPlayniteAPI)proxy.GetTransparentProxy(), service);

                await handler.HandleUriRequestAsync(new PlayniteUriEventArgs {
                    Arguments = new[] { "link", "attacker-token" }
                });

                Assert.Equal(0, calls);
                Assert.Equal(1, proxy.Messages.Count);
                Assert.Equal("user-123", GsDataManager.Data.LinkedUserId);
            }
        }

        [Fact]
        public async Task DashboardNavigationController_OverlappingNavigations_DiscardsSupersededToken() {
            var controller = new GsDashboardNavigationController(null);
            var firstToken = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondToken = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            int call = 0;
            var navigatedUrls = new List<string>();
            int restoreCount = 0;
            int errorCount = 0;

            Task<string> GetToken() => Interlocked.Increment(ref call) == 1 ? firstToken.Task : secondToken.Task;

            var firstNav = controller.NavigateAsync(
                isRefresh: false,
                cannotLoadHub: () => false,
                showOptedOut: () => { },
                hasInstallToken: () => true,
                getTheme: () => "Dark",
                getDashboardToken: GetToken,
                isWebViewReady: () => true,
                restoreWebView: () => restoreCount++,
                navigate: url => navigatedUrls.Add(url),
                showError: _ => errorCount++);

            var secondNav = controller.NavigateAsync(
                isRefresh: true,
                cannotLoadHub: () => false,
                showOptedOut: () => { },
                hasInstallToken: () => true,
                getTheme: () => "Light",
                getDashboardToken: GetToken,
                isWebViewReady: () => true,
                restoreWebView: () => restoreCount++,
                navigate: url => navigatedUrls.Add(url),
                showError: _ => errorCount++);

            secondToken.SetResult("new-token");
            await secondNav;
            firstToken.SetResult("stale-token");
            await firstNav;

            Assert.Single(navigatedUrls);
            Assert.Contains("new-token", navigatedUrls[0]);
            Assert.Equal(1, restoreCount);
            Assert.Equal(0, errorCount);
            Assert.True(controller.HasNavigated);
        }

        [Fact]
        public async Task DashboardNavigationController_RefreshFailureAfterLoad_PreservesHubAndRecovers() {
            var controller = new GsDashboardNavigationController(null);
            var navigatedUrls = new List<string>();
            var errors = new List<string>();
            int restoreCount = 0;

            // Initial failure shows error
            await controller.NavigateAsync(
                isRefresh: false,
                cannotLoadHub: () => false,
                showOptedOut: () => { },
                hasInstallToken: () => false,
                getTheme: () => "Dark",
                getDashboardToken: () => Task.FromResult<string>(null),
                isWebViewReady: () => true,
                restoreWebView: () => restoreCount++,
                navigate: url => navigatedUrls.Add(url),
                showError: msg => errors.Add(msg));
            Assert.Single(errors);
            Assert.False(controller.HasNavigated);

            // Subsequent success restores WebView and navigates
            await controller.NavigateAsync(
                isRefresh: true,
                cannotLoadHub: () => false,
                showOptedOut: () => { },
                hasInstallToken: () => true,
                getTheme: () => "Dark",
                getDashboardToken: () => Task.FromResult("ok-token"),
                isWebViewReady: () => true,
                restoreWebView: () => restoreCount++,
                navigate: url => navigatedUrls.Add(url),
                showError: msg => errors.Add(msg));
            Assert.Single(navigatedUrls);
            Assert.Equal(1, restoreCount);
            Assert.True(controller.HasNavigated);

            // Transient refresh failure (null token, WebView not ready, exception) keeps Hub intact
            await controller.NavigateAsync(
                isRefresh: true,
                cannotLoadHub: () => false,
                showOptedOut: () => { },
                hasInstallToken: () => true,
                getTheme: () => "Dark",
                getDashboardToken: () => Task.FromResult<string>(null),
                isWebViewReady: () => true,
                restoreWebView: () => restoreCount++,
                navigate: url => navigatedUrls.Add(url),
                showError: msg => errors.Add(msg));
            await controller.NavigateAsync(
                isRefresh: true,
                cannotLoadHub: () => false,
                showOptedOut: () => { },
                hasInstallToken: () => true,
                getTheme: () => "Dark",
                getDashboardToken: () => Task.FromResult("ok-token"),
                isWebViewReady: () => false,
                restoreWebView: () => restoreCount++,
                navigate: url => navigatedUrls.Add(url),
                showError: msg => errors.Add(msg));
            await controller.NavigateAsync(
                isRefresh: true,
                cannotLoadHub: () => false,
                showOptedOut: () => { },
                hasInstallToken: () => true,
                getTheme: () => "Dark",
                getDashboardToken: () => Task.FromException<string>(new InvalidOperationException("boom")),
                isWebViewReady: () => true,
                restoreWebView: () => restoreCount++,
                navigate: url => navigatedUrls.Add(url),
                showError: msg => errors.Add(msg));

            Assert.Single(errors);
        }

        [Fact]
        public async Task DashboardNavigationController_CannotLoadHub_ShowsOptedOut() {
            var controller = new GsDashboardNavigationController(null);
            int optedOutCount = 0;

            await controller.NavigateAsync(
                isRefresh: false,
                cannotLoadHub: () => true,
                showOptedOut: () => optedOutCount++,
                hasInstallToken: () => true,
                getTheme: () => "Dark",
                getDashboardToken: () => Task.FromResult("tok"),
                isWebViewReady: () => true,
                restoreWebView: () => { },
                navigate: _ => { },
                showError: _ => { });

            bool optedOutAfterAwait = false;
            await controller.NavigateAsync(
                isRefresh: false,
                cannotLoadHub: () => optedOutAfterAwait,
                showOptedOut: () => optedOutCount++,
                hasInstallToken: () => true,
                getTheme: () => "Dark",
                getDashboardToken: () => {
                    optedOutAfterAwait = true;
                    return Task.FromResult("tok");
                },
                isWebViewReady: () => true,
                restoreWebView: () => { },
                navigate: _ => { },
                showError: _ => { });

            Assert.Equal(2, optedOutCount);
        }

        private sealed class CapturingNotificationsProxy : RealProxy {
            public List<string> AddedIds { get; } = new List<string>();
            public List<string> RemovedIds { get; } = new List<string>();
            public Action OnAdd { get; set; }
            public bool ThrowOnCall { get; set; }

            public CapturingNotificationsProxy() : base(typeof(INotificationsAPI)) { }

            public override IMessage Invoke(IMessage message) {
                var call = (IMethodCallMessage)message;
                var method = (MethodInfo)call.MethodBase;
                if (ThrowOnCall) {
                    return new ReturnMessage(new InvalidOperationException("notification failure"), call);
                }

                if (method.Name == "Add" && call.Args.Length == 1 && call.Args[0] is NotificationMessage nm) {
                    AddedIds.Add(nm.Id);
                    OnAdd?.Invoke();
                    return new ReturnMessage(null, null, 0, call.LogicalCallContext, call);
                }

                if (method.Name == "Remove" && call.Args.Length == 1 && call.Args[0] is string id) {
                    RemovedIds.Add(id);
                    return new ReturnMessage(null, null, 0, call.LogicalCallContext, call);
                }

                return new ReturnMessage(new InvalidOperationException("Unexpected Notifications call: " + method.Name), call);
            }
        }

        [Fact]
        public void FirstRunLinkNotification_ShowsOnFirstRunAndHandlesConcurrentLinkAndDismiss() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var proxy = new CapturingNotificationsProxy();
                var api = (INotificationsAPI)proxy.GetTransparentProxy();

                GsPlugin.TryShowFirstRunLinkNotification(api, isFirstRun: true, onClick: () => { });
                Assert.Single(proxy.AddedIds);
                Assert.Equal(GsPlugin.FirstRunLinkNotificationId, proxy.AddedIds[0]);
                Assert.Empty(proxy.RemovedIds);

                // Concurrent link during Add() immediately removes the notification
                var racingProxy = new CapturingNotificationsProxy {
                    OnAdd = () => GsDataManager.MutateAndSave(d => d.LinkedUserId = "user-123")
                };
                GsPlugin.TryShowFirstRunLinkNotification((INotificationsAPI)racingProxy.GetTransparentProxy(), isFirstRun: true, onClick: () => { });
                Assert.Single(racingProxy.AddedIds);
                Assert.Single(racingProxy.RemovedIds);
                Assert.Equal(GsPlugin.FirstRunLinkNotificationId, racingProxy.RemovedIds[0]);

                // Dismiss removes when linked
                GsPlugin.TryDismissFirstRunLinkNotification(api);
                Assert.Single(proxy.RemovedIds);
                Assert.Equal(GsPlugin.FirstRunLinkNotificationId, proxy.RemovedIds[0]);

                // Exceptions are swallowed cleanly
                proxy.ThrowOnCall = true;
                GsPlugin.TryDismissFirstRunLinkNotification(api);
                GsDataManager.MutateAndSave(d => d.LinkedUserId = null);
                GsPlugin.TryShowFirstRunLinkNotification(api, isFirstRun: true, onClick: () => { });
            }
        }

        [Fact]
        public void FormatManualLinkResultMessage_HandlesSuccessSameAccountAndConflict() {
            var fresh = LinkingResult.CreateSuccess("user-1", LinkingContext.ManualSettings);
            Assert.Contains("Successfully linked", GsPluginSettingsViewModel.FormatManualLinkResultMessage(fresh, null));

            var same = LinkingResult.CreateSuccess("user-1", LinkingContext.ManualSettings, displayName: "PlayerOne", alreadyLinkedToSameAccount: true);
            Assert.Contains("already linked to PlayerOne", GsPluginSettingsViewModel.FormatManualLinkResultMessage(same, "PlayerOne"));

            var conflict = LinkingResult.CreateError("409", LinkingContext.ManualSettings, isAlreadyLinkedConflict: true);
            Assert.Contains("already linked to PlayerOne", GsPluginSettingsViewModel.FormatManualLinkResultMessage(conflict, "PlayerOne"));

            var other = LinkingResult.CreateError("Some error", LinkingContext.ManualSettings);
            Assert.Equal("Some error", GsPluginSettingsViewModel.FormatManualLinkResultMessage(other, null));
        }

        [Fact]
        public async Task LinkAccountAsync_DifferentAccountWithoutNameAndNotLinked_ClearsStoredDisplayName() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => {
                    d.LinkedUserId = "old-user";
                    d.LinkedUserName = "OldName";
                });

                var switchService = CreateService(
                    _ => JsonResponse(HttpStatusCode.OK, "{\"success\":true,\"userId\":\"new-user\"}"),
                    out _);
                var switchResult = await switchService.LinkAccountAsync("valid-token", LinkingContext.AutomaticUri);
                Assert.True(switchResult.Success);
                Assert.False(switchResult.AlreadyLinkedToSameAccount);
                Assert.Null(GsDataManager.Data.LinkedUserName);

                GsDataManager.MutateAndSave(d => d.LinkedUserName = "TempName");
                var notLinkedService = CreateService(
                    _ => JsonResponse(HttpStatusCode.OK, "{\"success\":true,\"userId\":\"not_linked\"}"),
                    out _);
                var notLinkedResult = await notLinkedService.LinkAccountAsync("valid-token", LinkingContext.AutomaticUri);
                Assert.False(notLinkedResult.Success);
                Assert.Null(GsDataManager.Data.LinkedUserId);
                Assert.Null(GsDataManager.Data.LinkedUserName);
            }
        }

        [Fact]
        public async Task DashboardNavigationController_PublicOverloadAndInitialFailures_HandledCleanly() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.SetInstallTokenIfActive("install-token");
                var apiClient = new GsApiClient(new HttpClient(new StubHttpHandler(
                    _ => JsonResponse(HttpStatusCode.OK, "{\"success\":true,\"token\":\"dash-tok\"}"))));
                var controller = new GsDashboardNavigationController(apiClient);
                var navigated = new List<string>();
                var errors = new List<string>();

                await controller.NavigateAsync(
                    isRefresh: false,
                    cannotLoadHub: () => false,
                    showOptedOut: () => { },
                    isWebViewReady: () => true,
                    restoreWebView: () => { },
                    navigate: url => navigated.Add(url),
                    showError: msg => errors.Add(msg));
                Assert.Single(navigated);
                Assert.Contains("dash-tok", navigated[0]);

                // Null client, null token, webview not ready, and exception on initial load all show error
                var fresh = new GsDashboardNavigationController(null);
                await fresh.NavigateAsync(false, () => false, () => { }, () => true, () => { }, _ => { }, msg => errors.Add(msg));
                await fresh.NavigateAsync(false, () => false, () => { }, () => true, () => "Dark", () => Task.FromResult("tok"), () => false, () => { }, _ => { }, msg => errors.Add(msg));
                await fresh.NavigateAsync(false, () => false, () => { }, () => true, () => "Dark", () => Task.FromException<string>(new InvalidOperationException("err")), () => true, () => { }, _ => { }, msg => errors.Add(msg));
                Assert.Equal(3, errors.Count);

                // Opted out during exception calls showOptedOut instead of showError
                int optedOut = 0;
                bool paused = false;
                await fresh.NavigateAsync(false, () => paused, () => optedOut++, () => true, () => "Dark", () => {
                    paused = true;
                    return Task.FromException<string>(new InvalidOperationException("err"));
                }, () => true, () => { }, _ => { }, msg => errors.Add(msg));
                Assert.Equal(1, optedOut);
                Assert.Equal(3, errors.Count);

                // Superseded exception is ignored
                var slowFail = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                var t1 = fresh.NavigateAsync(false, () => false, () => { }, () => true, () => "Dark", () => slowFail.Task, () => true, () => { }, _ => { }, msg => errors.Add(msg));
                var t2 = fresh.NavigateAsync(false, () => false, () => { }, () => true, () => "Dark", () => Task.FromResult("win"), () => true, () => { }, url => navigated.Add(url), msg => errors.Add(msg));
                await t2;
                slowFail.SetException(new InvalidOperationException("late"));
                await t1;
                Assert.Equal(3, errors.Count);
            }
        }

        [Fact]
        public void DashboardNavigationController_RestoreWebViewChildAndScheduleRefresh_WorkAsExpected() {
            var webView = new object();
            var children = new List<object> { "error-text" };

            Assert.True(GsDashboardNavigationController.RestoreWebViewChild(children, webView));
            Assert.Single(children);
            Assert.Same(webView, children[0]);
            Assert.False(GsDashboardNavigationController.RestoreWebViewChild(children, webView));
            Assert.False(GsDashboardNavigationController.RestoreWebViewChild(null, webView));
            Assert.False(GsDashboardNavigationController.RestoreWebViewChild(children, null));

            int dispatched = 0;
            GsDashboardNavigationController.ScheduleRefreshOnLinkingChange(true, a => a(), () => dispatched++);
            Assert.Equal(0, dispatched);
            GsDashboardNavigationController.ScheduleRefreshOnLinkingChange(false, a => a(), () => dispatched++);
            Assert.Equal(1, dispatched);
        }

        [Fact]
        public void OpenLinkingPageInBrowser_LaunchesLinkUrlAndSwallowsErrors() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                System.Diagnostics.ProcessStartInfo captured = null;
                GsPlugin.OpenLinkingPageInBrowser(psi => captured = psi);
                Assert.NotNull(captured);
                Assert.True(captured.UseShellExecute);
                Assert.StartsWith("https://gamescrobbler.com/link", captured.FileName);

                // Exceptions from launcher are swallowed cleanly
                GsPlugin.OpenLinkingPageInBrowser(_ => throw new InvalidOperationException("no browser"));

                // Null notifications API is a safe no-op
                GsPlugin.TryShowFirstRunLinkNotification(null, isFirstRun: true, onClick: () => { });
                GsPlugin.TryDismissFirstRunLinkNotification(null);
            }
        }

        [Theory]
        [InlineData("home", "https://gamescrobbler.com/dashboard/hub?access_token=t&theme=dark")]
        [InlineData("stats", "https://gamescrobbler.com/dashboard/hub/stats?access_token=t&theme=dark")]
        public async Task Dashboard_OpensTheRequestedTab(string tab, string expected) {
            string navigated = null;

            await new GsDashboardNavigationController(null, tab).NavigateAsync(
                isRefresh: false,
                cannotLoadHub: () => false,
                showOptedOut: () => { },
                hasInstallToken: () => true,
                getTheme: () => "Dark",
                getDashboardToken: () => Task.FromResult("t"),
                isWebViewReady: () => true,
                restoreWebView: () => { },
                navigate: url => navigated = url,
                showError: _ => { });

            Assert.Equal(expected, navigated);
        }
    }
}
