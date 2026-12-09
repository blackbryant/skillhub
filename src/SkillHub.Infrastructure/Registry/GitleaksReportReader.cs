using System.Text.Json;
using SkillHub.Application.Registry.Ports;

namespace SkillHub.Infrastructure.Registry;

/// <summary>
/// 讀 gitleaks JSON 報告（research R5）。**只**取 <c>File</c>、<c>StartLine</c>、<c>RuleID</c>；<c>Match</c>、<c>Secret</c> 等欄位一律不讀，
/// 也不出現在任何結果、例外訊息或 <c>ToString()</c> 中（FR-003）。
/// </summary>
public static class GitleaksReportReader
{
    public static async Task<SecretsInput> ReadAsync(IReadOnlyList<string> reportPaths, CancellationToken cancellationToken)
    {
        var findings = new List<SecretFinding>();
        var errors = new List<string>();
        foreach (var path in reportPaths)
        {
            byte[] bytes;
            try
            {
                bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add($"機密掃描報告 {Path.GetFileName(path)} 不存在或無法讀取");
                continue;
            }

            var parsed = Parse(bytes);
            if (parsed is null)
            {
                errors.Add($"機密掃描報告 {Path.GetFileName(path)} 不是 gitleaks JSON 格式");
                continue;
            }

            findings.AddRange(parsed);
        }

        return new SecretsInput(false, reportPaths.Count, findings, errors);
    }

    /// <summary>報告必須是陣列；每一筆必須有字串 <c>File</c>、正整數 <c>StartLine</c>、字串 <c>RuleID</c>。否則回傳 null。</summary>
    public static IReadOnlyList<SecretFinding>? Parse(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var result = new List<SecretFinding>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("File", out var file) || file.ValueKind != JsonValueKind.String
                    || !item.TryGetProperty("StartLine", out var line) || line.ValueKind != JsonValueKind.Number || !line.TryGetInt32(out var lineNumber) || lineNumber < 0
                    || !item.TryGetProperty("RuleID", out var rule) || rule.ValueKind != JsonValueKind.String)
                {
                    return null;
                }

                result.Add(new SecretFinding(NormalizePath(file.GetString()!), lineNumber, rule.GetString()!));
            }

            return result;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string NormalizePath(string path)
    {
        var normalized = path.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return normalized;
    }
}
