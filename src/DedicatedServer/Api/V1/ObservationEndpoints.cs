using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using GOILauncher.Multiplayer.DedicatedServer.Web;
using GOILauncher.Multiplayer.Server.Services;

namespace GOILauncher.Multiplayer.DedicatedServer.Api.V1
{
    public static class ObservationEndpoints
    {
        private const int DefaultLogLimit = 300;

        public static RouteGroupBuilder MapObservationApi(
            this WebApplication app,
            IObservationService observation,
            WebLogTarget logs,
            ObservationAuthService auth,
            int gamePort)
        {
            var api = app.MapGroup("/api/v1")
                .WithTags("Observation")
                .AddEndpointFilter(async (context, next) =>
                {
                    context.HttpContext.Response.Headers.CacheControl = "no-store";
                    return await next(context);
                });

            api.MapPost("/auth/login", (LoginRequestDto request) =>
                {
                    if (request == null || !auth.TryLogin(request.Username, request.Password, out var token))
                    {
                        return Results.Json(
                            new { error = "用户名或密码错误" },
                            statusCode: StatusCodes.Status401Unauthorized);
                    }

                    return Results.Json(new LoginResponseDto(token));
                })
                .WithName("LoginObservation");

            api.MapPost("/auth/logout", (HttpContext httpContext) =>
                {
                    auth.Logout(httpContext.Request.Headers.Authorization);
                    return Results.NoContent();
                })
                .WithName("LogoutObservation");

            var protectedApi = api.MapGroup(string.Empty)
                .AddEndpointFilter(async (context, next) =>
                {
                    if (!auth.TryAuthenticate(context.HttpContext.Request.Headers.Authorization, out _))
                        return Results.Unauthorized();

                    return await next(context);
                });

            protectedApi.MapGet("/snapshot", () => Results.Json(
                    ObservationContractMapper.Map(observation.Snapshot, gamePort, System.DateTimeOffset.UtcNow)))
                .WithName("GetObservationSnapshot");

            protectedApi.MapGet("/logs", (long? after, int? limit) =>
                {
                    var rows = logs.Fetch(after ?? 0, limit ?? DefaultLogLimit,
                        out var nextSeq, out var reset);
                    return Results.Json(new LogBatchDto(rows, nextSeq, reset));
                })
                .WithName("GetLogBatch");

            return api;
        }
    }
}
