using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace SkillHub.Web.IntegrationTests.Support;

/// <summary>以子程序執行 F01 的 skillhub validate --ci，作為比對的基準（FR-006、SC-003）。</summary>
internal static class CliBaseline
{
    public static JsonElement ValidateCi(string path)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = new UTF8Encoding(false),
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "skillhub.dll"));
        start.ArgumentList.Add("validate");
        start.ArgumentList.Add(path);
        start.ArgumentList.Add("--ci");

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        _ = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("skillhub validate 超過 60 秒");
        }

        return JsonDocument.Parse(stdout.Result).RootElement.Clone();
    }

    /// <summary>單一 Skill 資料夾的結果（--ci 輸出的 results[0]）。</summary>
    public static JsonElement SingleResult(string skillDirectory) =>
        ValidateCi(skillDirectory).GetProperty("results").EnumerateArray().Single();

    public static IEnumerable<string> Describe(JsonElement issues, bool withText = false) =>
        issues.EnumerateArray().Select(i =>
            $"{i.GetProperty("code").GetString()}|{i.GetProperty("field").GetString()}|{i.GetProperty("line").GetInt32()}"
            + (withText ? $"|{i.GetProperty("message").GetString()}|{i.GetProperty("suggestion").GetString()}" : ""));
}
