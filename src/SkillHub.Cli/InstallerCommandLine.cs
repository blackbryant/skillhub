using SkillHub.Domain.Installer;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Rules;

namespace SkillHub.Cli;

/// <summary>004 的參數（已通過 SH-E190 檢查）。<see cref="Targets"/> 已去重並依 claude、codex、antigravity 排序；未指定為空清單。</summary>
public sealed record InstallerOptions(
    string? SkillName,
    SemVersion? Version,
    IReadOnlyList<CliTarget> Targets,
    InstallMode? CodexMode,
    bool Force,
    bool Major,
    string? RegistryName,
    string? Keyword);

/// <summary>
/// contracts/cli-installer.md §1：<c>install</c>、<c>update</c>、<c>uninstall</c>、<c>list</c>、<c>search</c> 的參數。
/// 所有檢查在連線與讀檔之前完成，失敗回 SH-E190（結束碼 64），沒有任何副作用。
/// </summary>
internal static class InstallerCommandLine
{
    private static string AllowedTargets => string.Join("、", CliTargets.AllowedValues);

    public static ParseResult Parse(string[] args)
    {
        var name = args[0];
        var command = name switch
        {
            "install" => CliCommand.Install,
            "update" => CliCommand.Update,
            "uninstall" => CliCommand.Uninstall,
            "list" => CliCommand.List,
            _ => CliCommand.Search,
        };

        string? positional = null;
        HashSet<CliTarget>? targets = null;
        InstallMode? codexMode = null;
        string? registry = null;
        var force = false;
        var major = false;
        var format = OutputFormat.Text;
        var ci = false;
        var verbose = false;

        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--ci":
                    ci = true;
                    break;
                case "--verbose":
                    verbose = true;
                    break;
                case "--format":
                    if (!TryValue(args, ref i, out var formatValue))
                    {
                        return Fail("--format 缺少值（text 或 json）");
                    }

                    switch (formatValue)
                    {
                        case "text": format = OutputFormat.Text; break;
                        case "json": format = OutputFormat.Json; break;
                        default: return Fail($"--format 的值「{formatValue}」不正確，可用 text 或 json");
                    }

                    break;
                case "--scope":
                    if (!TryValue(args, ref i, out var scope))
                    {
                        return Fail("--scope 缺少值");
                    }

                    if (scope == "user")
                    {
                        return Fail("user 範圍尚未支援，只能安裝到目前 Git repo（project 範圍）");
                    }

                    if (scope != "project")
                    {
                        return Fail($"--scope 的值「{scope}」不認識，只支援 project");
                    }

                    break;
                case "--target":
                    if (command is CliCommand.List or CliCommand.Search)
                    {
                        return Fail($"{name} 不接受 --target");
                    }

                    if (!TryValue(args, ref i, out var targetValue))
                    {
                        return Fail($"--target 缺少值（{AllowedTargets}）");
                    }

                    targets ??= [];
                    foreach (var cli in targetValue.Split(','))
                    {
                        if (!CliTargets.TryParse(cli, out var target))
                        {
                            return Fail($"--target 的值「{cli}」不認識，可用 {AllowedTargets}");
                        }

                        targets.Add(target);
                    }

                    break;
                case "--codex-mode":
                    if (command != CliCommand.Install)
                    {
                        return Fail(command == CliCommand.Update ? "update 不接受 --codex-mode（沿用 lock 檔記錄的方式）" : $"{name} 不接受 --codex-mode");
                    }

                    if (!TryValue(args, ref i, out var modeValue) || !InstallModes.TryParse(modeValue, out var mode))
                    {
                        return Fail("--codex-mode 的值必須是 native 或 agents-md");
                    }

                    codexMode = mode;
                    break;
                case "--force":
                    if (command is CliCommand.List or CliCommand.Search)
                    {
                        return Fail($"{name} 不接受 --force");
                    }

                    force = true;
                    break;
                case "--major":
                    if (command != CliCommand.Update)
                    {
                        return Fail($"{name} 不接受 --major");
                    }

                    major = true;
                    break;
                case "--registry":
                    if (command is not (CliCommand.Install or CliCommand.Search))
                    {
                        return Fail($"{name} 不接受 --registry（一律使用 lock 檔記錄的來源）");
                    }

                    if (!TryValue(args, ref i, out var registryValue) || registryValue.Length == 0)
                    {
                        return Fail("--registry 缺少名稱");
                    }

                    registry = registryValue;
                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        return Fail($"不認識的選項「{arg}」");
                    }

                    if (positional is not null || command == CliCommand.List)
                    {
                        return Fail(command == CliCommand.List ? "list 不接受參數" : "只能指定一個 Skill");
                    }

                    positional = arg;
                    break;
            }
        }

        string? skill = null;
        SemVersion? version = null;
        string? keyword = null;
        if (command == CliCommand.Search)
        {
            keyword = positional;
        }
        else if (positional is not null)
        {
            var at = positional.IndexOf('@', StringComparison.Ordinal);
            skill = at < 0 ? positional : positional[..at];
            if (!FieldPatterns.IsValidName(skill))
            {
                return Fail($"Skill 名稱「{skill}」格式不正確（小寫英數字與 -）");
            }

            if (at >= 0)
            {
                if (command == CliCommand.Uninstall)
                {
                    return Fail("uninstall 不可指定版本");
                }

                var text = positional[(at + 1)..];
                version = SemVersion.TryParse(text);
                if (version is null || version.HasBuild)
                {
                    return Fail($"版本「{text}」格式不正確（SemVer，不含 +build）");
                }
            }
        }

        if (command is CliCommand.Install or CliCommand.Uninstall && skill is null)
        {
            return Fail($"{name} 必須指定 Skill 名稱");
        }

        if (command == CliCommand.Install && targets is null)
        {
            return Fail($"必須至少指定一個 --target（{AllowedTargets}）");
        }

        if (codexMode is not null && targets?.Contains(CliTarget.Codex) != true)
        {
            return Fail("--codex-mode 只能在 --target 含 codex 時使用");
        }

        if (major && version is not null)
        {
            return Fail("--major 不能與指定版本同時使用");
        }

        if (command == CliCommand.Install)
        {
            codexMode ??= InstallMode.Native;
        }

        var installer = new InstallerOptions(skill, version, targets?.Order().ToList() ?? [], codexMode, force, major, registry, keyword);
        return new ParseResult(new CliOptions(command, null, ci ? OutputFormat.Json : format, ci, verbose, Installer: installer), null);
    }

    private static bool TryValue(string[] args, ref int i, out string value)
    {
        if (i + 1 >= args.Length)
        {
            value = "";
            return false;
        }

        value = args[++i];
        return true;
    }

    private static ParseResult Fail(string message) => CommandLineParser.Fail(message);
}
