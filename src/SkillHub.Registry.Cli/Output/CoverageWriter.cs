using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SkillHub.Application.Registry.Coverage;

namespace SkillHub.Registry.Cli.Output;

/// <summary>coverage 指令的輸出（contracts/registry-cli.md 範例）。text 也可直接附加到 <c>$GITHUB_STEP_SUMMARY</c>。</summary>
public static class CoverageWriter
{
    public static string Text(CoverageVerdict verdict)
    {
        var width = verdict.Assemblies.Select(a => a.Assembly.Length).DefaultIfEmpty(0).Max() + 2;
        var lines = verdict.Assemblies
            .Select(a => a.Assembly.PadRight(width) + (a.TotalLines == 0
                ? $"沒有覆蓋率資料（門檻 {Percent(verdict.Threshold)}）  未通過"
                : $"行覆蓋率 {Percent(a.Percent)}（{a.CoveredLines}/{a.TotalLines} 行，門檻 {Percent(verdict.Threshold)}）  {(a.MeetsThreshold ? "通過" : "未通過")}"))
            .ToList();
        var tests = verdict.Tests;
        lines.Add($"測試：通過 {tests.Passed}、失敗 {tests.Failed}、略過 {tests.Skipped}（上限 {verdict.MaxSkipped}）  {(verdict.SkippedWithinLimit ? "通過" : "未通過")}");
        if (!verdict.SkippedWithinLimit)
        {
            lines.Add("略過的測試：");
            lines.AddRange(tests.SkippedTests.Select(t => "  " + t));
        }

        return string.Join("\n", lines) + "\n";
    }

    public static string Json(CoverageVerdict verdict)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteBoolean("passed", verdict.Passed);
            json.WriteNumber("threshold", verdict.Threshold);
            json.WriteStartArray("assemblies");
            foreach (var a in verdict.Assemblies)
            {
                json.WriteStartObject();
                json.WriteString("name", a.Assembly);
                json.WriteNumber("coveredLines", a.CoveredLines);
                json.WriteNumber("totalLines", a.TotalLines);
                json.WriteNumber("percent", Math.Round(a.Percent, 2));
                json.WriteBoolean("passed", a.MeetsThreshold);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartObject("tests");
            json.WriteNumber("passed", verdict.Tests.Passed);
            json.WriteNumber("failed", verdict.Tests.Failed);
            json.WriteNumber("skipped", verdict.Tests.Skipped);
            json.WriteNumber("maxSkipped", verdict.MaxSkipped);
            json.WriteStartArray("skippedTests");
            foreach (var name in verdict.Tests.SkippedTests)
            {
                json.WriteStringValue(name);
            }

            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()).Replace("\r\n", "\n") + "\n";
    }

    /// <summary>無條件捨去到小數 2 位，避免 79.999% 顯示成 80.00% 卻判定未達。</summary>
    internal static string Percent(decimal value) =>
        (Math.Truncate(value * 100m) / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";
}
