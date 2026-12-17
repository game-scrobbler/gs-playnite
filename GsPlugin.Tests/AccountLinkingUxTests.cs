using System;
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
using Playnite.SDK;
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
    }
}
