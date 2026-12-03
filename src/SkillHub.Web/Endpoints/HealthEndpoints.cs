using System.Reflection;

namespace SkillHub.Web.Endpoints;

internal static class HealthEndpoints
{
    public static string Version { get; } =
        (typeof(HealthEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0")
            .Split('+')[0];

    public static void MapHealth(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/health", () => Results.Json(new { status = "ok", version = Version }));
}
