using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using GOILauncher.Multiplayer.DedicatedServer.Api.V1;
using GOILauncher.Multiplayer.DedicatedServer.Web;
using GOILauncher.Multiplayer.Server.Services;
using NUnit.Framework;

namespace GOILauncher.Multiplayer.DedicatedServer.Tests.Api.V1
{
    [TestFixture]
    public class ObservationEndpointsAuthTests
    {
        private sealed class FakeObservationService : IObservationService
        {
            public ServerObservationSnapshot Snapshot => new(
                true,
                new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc),
                TimeSpan.FromSeconds(10),
                1,
                TimeSpan.FromMilliseconds(15),
                0,
                TrafficObservation.Empty,
                new ReadOnlyCollection<ConnectionObservation>(Array.Empty<ConnectionObservation>()),
                new ReadOnlyCollection<RoomObservation>(Array.Empty<RoomObservation>()));

            public void MarkPoll() { }
        }

        [Test]
        public async Task ProtectedEndpoints_RequireLoginToken_AndInvalidateOnLogout()
        {
            var observation = new FakeObservationService();
            var logs = new WebLogTarget { Name = "AuthEndpointTestLogs" };
            var auth = new ObservationAuthService("goi", "secret-pass");

            await using var app = ObservationWeb.Create(observation, logs, auth, webPort: 0, gamePort: 9027, bindHost: "127.0.0.1");
            await app.StartAsync();

            try
            {
                using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

                (await client.GetAsync("/api/v1/snapshot")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
                (await client.GetAsync("/api/v1/logs")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

                var badLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto("goi", "wrong"));
                badLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

                var loginResponse = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto("goi", "secret-pass"));
                loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
                loginResponse.Headers.CacheControl?.NoStore.Should().BeTrue();
                var loginPayload = await loginResponse.Content.ReadFromJsonAsync<LoginResponseDto>();
                loginPayload.Should().NotBeNull();
                loginPayload.Token.Should().NotBeNullOrWhiteSpace();

                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginPayload.Token);

                var snapshotResponse = await client.GetAsync("/api/v1/snapshot");
                snapshotResponse.StatusCode.Should().Be(HttpStatusCode.OK);
                snapshotResponse.Headers.CacheControl?.NoStore.Should().BeTrue();

                var logsResponse = await client.GetAsync("/api/v1/logs");
                logsResponse.StatusCode.Should().Be(HttpStatusCode.OK);

                var logoutResponse = await client.PostAsync("/api/v1/auth/logout", content: null);
                logoutResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

                (await client.GetAsync("/api/v1/snapshot")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            }
            finally
            {
                await app.StopAsync();
            }
        }
    }
}
