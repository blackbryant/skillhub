namespace SkillHub.IntegrationTests.Support;

/// <summary>002 T003：以子程序執行 <c>skillhub convert</c>（沿用 <see cref="CliRunner"/>）。</summary>
public static class ConvertRunner
{
    /// <summary>在 <paramref name="workingDirectory"/> 執行 <c>skillhub convert &lt;source&gt; --out &lt;output&gt; [extra…]</c>。</summary>
    public static CliRun RunIn(string workingDirectory, string source, string output, params string[] extra) =>
        CliRunner.RunIn(workingDirectory, ["convert", source, "--out", output, .. extra]);

    /// <summary>在測試輸出資料夾執行（來源以 Fixtures／examples 相對路徑指定）。</summary>
    public static CliRun Run(string source, string output, params string[] extra) =>
        RunIn(CliRunner.BaseDirectory, source, output, extra);
}
