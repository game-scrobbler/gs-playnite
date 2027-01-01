using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.Services;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>
    /// Tests for <see cref="GsAccountLinkingService.IsLinkedUserId"/> — the guard that prevents a
    /// verify response with the "not_linked" sentinel (or an empty user id) from being reported as a
    /// successful link (issue #54).
    /// </summary>
    public class AccountLinkingResponseTests {
        [Fact]
        public void RealUserId_IsLinked() {
            Assert.True(GsAccountLinkingService.IsLinkedUserId("user_abc123"));
        }

        [Fact]
        public void NotLinkedSentinel_IsNotLinked() {
            Assert.False(GsAccountLinkingService.IsLinkedUserId(GsData.NotLinkedValue));
        }

        [Fact]
        public void LiteralNotLinkedString_IsNotLinked() {
            // Guards against the sentinel value changing.
            Assert.False(GsAccountLinkingService.IsLinkedUserId("not_linked"));
        }

        [Fact]
        public void Null_IsNotLinked() {
            Assert.False(GsAccountLinkingService.IsLinkedUserId(null));
        }

        [Fact]
        public void Empty_IsNotLinked() {
            Assert.False(GsAccountLinkingService.IsLinkedUserId(""));
        }

        [Fact]
        public void Whitespace_IsNotLinked() {
            Assert.False(GsAccountLinkingService.IsLinkedUserId("   "));
        }
    }

    /// <summary>
    /// Tests for <see cref="GsAccountLinkingService.IsExpectedLinkingRejection"/> — the guard that
    /// keeps "this Playnite installation is already linked to another account" out of Sentry.
    /// </summary>
    public class ExpectedLinkingRejectionTests {
        [Fact]
        public void Conflict_IsExpected() {
            Assert.True(GsAccountLinkingService.IsExpectedLinkingRejection(
                new TokenVerificationRes { success = false, statusCode = 409 }));
        }

        // Only the conflict. A 500 still deserves an issue.
        [Theory]
        [InlineData(0)]
        [InlineData(400)]
        [InlineData(401)]
        [InlineData(403)]
        [InlineData(429)]
        [InlineData(500)]
        [InlineData(503)]
        public void OtherStatuses_AreNotExpected(int statusCode) {
            Assert.False(GsAccountLinkingService.IsExpectedLinkingRejection(
                new TokenVerificationRes { success = false, statusCode = statusCode }));
        }

        // A transport failure yields no response at all, which is not an expected rejection.
        [Fact]
        public void NullResponse_IsNotExpected() {
            Assert.False(GsAccountLinkingService.IsExpectedLinkingRejection(null));
        }

        // Server wording must never reach the issue title.
        [Fact]
        public void FailureMessage_CarriesNoServerWordingOrContext() {
            Assert.Equal("Account linking failed", GsAccountLinkingService.LinkingFailureMessage);
            Assert.DoesNotContain("{", GsAccountLinkingService.LinkingFailureMessage);
            Assert.NotEmpty(GsAccountLinkingService.LinkingFailureFingerprint);
        }

        // statusCode is set by the client and never read from the body.
        [Fact]
        public void StatusCode_IsNotDeserializedFromTheBody() {
            var parsed = System.Text.Json.JsonSerializer.Deserialize<TokenVerificationRes>(
                "{\"success\":false,\"statusCode\":418}");
            Assert.Equal(0, parsed.statusCode);
        }
    }
}
