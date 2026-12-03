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

        // US2、FR-004：路徑必須與目錄中某一筆完全相同，否則 404 SH-E201（research R4）
        app.MapGet("/api/skill", async (string? path, GetSkillDetailUseCase useCase, WebSettings settings, CancellationToken cancellationToken) =>
        {
            var detail = await useCase.ExecuteAsync(settings.SkillsRoot, path, cancellationToken).ConfigureAwait(false);
            return detail is null ? ApiErrors.NotFoundSkill() : Results.Json(detail.ToDto());
        });
    }
}
