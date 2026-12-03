namespace SkillHub.Web.Endpoints;

internal static class DocsEndpoints
{
    private const string ResourceName = "SkillHub.Web.skill-format.md";
    private const string Title = "Skill 來源格式（作者說明）";

    private static readonly Lazy<string> Markdown = new(() =>
    {
        using var stream = typeof(DocsEndpoints).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"找不到內嵌資源 {ResourceName}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    // FR-013：內容就是 F01 的 contracts/skill-format.md，建置時內嵌，只有一個來源（research R18）
    public static void MapDocs(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/docs/skill-format", () => Results.Json(new { title = Title, markdown = Markdown.Value }));
}
