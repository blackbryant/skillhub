using SkillHub.Domain.Model;

namespace SkillHub.Application.Registry.Ports;

/// <summary>一個 CLI 的轉換輸出：相對路徑（<c>/</c> 分隔，等同 zip 內路徑）與位元組。</summary>
public sealed record ConvertedFile(string Path, byte[] Content);

/// <summary>轉換器回報的一筆訊息（錯誤或警告），原樣帶出碼與訊息。</summary>
public sealed record ConverterMessage(string Code, string Message);

/// <summary>轉換結果。<see cref="Errors"/> 非空＝失敗（SH-E326）。</summary>
public sealed record ConverterOutput(
    IReadOnlyDictionary<CliTarget, IReadOnlyList<ConvertedFile>> Files,
    IReadOnlyList<ConverterMessage> Warnings,
    IReadOnlyList<ConverterMessage> Errors);

/// <summary>
/// research R15：呼叫 002 轉換器把某個 commit 中的 Skill 資料夾轉成每個 <c>targets</c> CLI 的檔案（不寫入 repo）。
/// 實作：<c>ConverterAdapter</c>（Infrastructure）。
/// </summary>
public interface ISkillConverter
{
    /// <param name="skillDirectory">Skill 資料夾（相對 repo 根目錄、<c>/</c> 分隔）。</param>
    Task<ConverterOutput> ConvertAsync(string commit, string skillDirectory, CancellationToken cancellationToken);
}
