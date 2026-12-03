namespace SkillHub.Domain.Model;

/// <summary>已切割、YAML 已成功解析的 Skill 來源檔。</summary>
/// <param name="FrontmatterStartLine">開頭 <c>---</c> 的行號。</param>
/// <param name="FrontmatterEndLine">結尾 <c>---</c> 的行號。</param>
/// <param name="Root">描述資訊的根節點（一定是 mapping）。</param>
/// <param name="Body">指令內容。</param>
/// <param name="BodyStartLine">指令內容的起始行號（結尾 <c>---</c> 的下一行）。</param>
public sealed record SkillDocument(int FrontmatterStartLine, int FrontmatterEndLine, FieldNode Root, string Body, int BodyStartLine);
