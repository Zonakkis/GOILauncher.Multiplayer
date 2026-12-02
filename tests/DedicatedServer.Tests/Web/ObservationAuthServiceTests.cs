using System;
using FluentAssertions;
using GOILauncher.Multiplayer.DedicatedServer.Web;
using NUnit.Framework;

namespace GOILauncher.Multiplayer.DedicatedServer.Tests.Web
{
    [TestFixture]
    public class ObservationAuthServiceTests
    {
        [Test]
        public void TryLogin_ValidCredentials_IssuesWorkingBearerToken()
        {
            var auth = new ObservationAuthService("goi", "goi");

            auth.TryLogin("goi", "goi", out var token).Should().BeTrue();
            token.Should().NotBeNullOrWhiteSpace();

            auth.TryAuthenticate("Bearer " + token, out var authenticatedToken).Should().BeTrue();
            authenticatedToken.Should().Be(token);
        }

        [Test]
        public void TryLogin_InvalidCredentials_FailsWithoutToken()
        {
            var auth = new ObservationAuthService("admin", "secret");

            auth.TryLogin("admin", "wrong", out var token1).Should().BeFalse();
            token1.Should().BeNull();

            auth.TryLogin("other", "secret", out var token2).Should().BeFalse();
            token2.Should().BeNull();

            auth.TryLogin("", "", out var token3).Should().BeFalse();
            token3.Should().BeNull();
        }

        [Test]
        public void TryAuthenticate_RejectsMissingMalformedOrUnknownHeaders()
        {
            var auth = new ObservationAuthService("goi", "goi");

            auth.TryAuthenticate(null, out _).Should().BeFalse();
            auth.TryAuthenticate("", out _).Should().BeFalse();
            auth.TryAuthenticate("Basic Z29pOmdvaQ==", out _).Should().BeFalse();
            auth.TryAuthenticate("Bearer ", out _).Should().BeFalse();
            auth.TryAuthenticate("Bearer unknown-token", out _).Should().BeFalse();
        }

        [Test]
        public void Logout_InvalidatesIssuedToken()
        {
            var auth = new ObservationAuthService("goi", "goi");
            auth.TryLogin("goi", "goi", out var token).Should().BeTrue();

            auth.Logout("Bearer " + token);

            auth.TryAuthenticate("Bearer " + token, out _).Should().BeFalse();
        }

        [Test]
        public void TryAuthenticate_UsesSlidingExpiration()
        {
            var now = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
            var auth = new ObservationAuthService("goi", "goi", () => now, TimeSpan.FromMinutes(10));
            auth.TryLogin("goi", "goi", out var token).Should().BeTrue();

            now = now.AddMinutes(9);
            auth.TryAuthenticate("Bearer " + token, out _).Should().BeTrue();

            // Refreshed at +9m, so at +15m (6m since last use) it is still valid.
            now = now.AddMinutes(6);
            auth.TryAuthenticate("Bearer " + token, out _).Should().BeTrue();

            // 10m with no activity expires it.
            now = now.AddMinutes(10);
            auth.TryAuthenticate("Bearer " + token, out _).Should().BeFalse();
        }
    }
}
