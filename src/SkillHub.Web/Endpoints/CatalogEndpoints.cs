using SkillHub.Application.Web;
using SkillHub.Web.Dto;

namespace SkillHub.Web.Endpoints;

internal static class CatalogEndpoints
{
    public static void MapCatalog(this IEndpointRouteBuilder app)
    {
        // US1、FR-002：每次請求重新掃描與驗證（research R17）
        app.MapGet("/api/skills", async (BrowseCatalogUseCase useCase, WebSettings settings, CancellationToken cancellationToken) =>
        {
            var catalog = await useCase.ExecuteAsync(settings.SkillsRoot, cancellationToken).ConfigureAwait(false);
            return Results.Json(catalog.ToDto());
        });
    }
}
