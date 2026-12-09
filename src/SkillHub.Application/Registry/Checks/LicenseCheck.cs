using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Registry.Dependencies;

namespace SkillHub.Application.Registry.Checks;

/// <summary>FR-006：相依宣告檔 → 確定版本 → 查 registry → 授權判定（research R9）。</summary>
public sealed class LicenseCheck(IPackageRegistry registry)
{
    private readonly Dictionary<(PackageEcosystem, string, string), PackageLookupResult> _cache = [];

    public async Task<CheckResult> RunAsync(SkillSnapshot skill, RegistryPolicy policy, CancellationToken cancellationToken)
    {
        var issues = new List<GateIssue>();
        var scan = DependencyScanner.Scan(skill.SkillDirectory, skill.Texts);
        foreach (var error in scan.Errors)
        {
            issues.Add(new GateIssue(ErrorCodes.CheckIncomplete, error.File, error.Line, $"{error.Message}，授權檢查判定失敗", "修正相依宣告檔的格式"));
        }

        if (policy.ApprovedLicenses is null && scan.Declarations.Count > 0)
        {
            issues.Add(OwnerTeamCheck.PolicyError(RegistryPolicy.ApprovedLicensesFile, policy.LicensesError!));
        }

        foreach (var declaration in scan.Declarations)
        {
            var kind = declaration.Ecosystem == PackageEcosystem.Npm ? "npm" : "NuGet";
            if (declaration.ExactVersion is null)
            {
                var message = declaration.VersionText.Length == 0
                    ? $"找不到 {kind} 套件 {declaration.Name} 的版本"
                    : $"{kind} 套件 {declaration.Name} 的版本「{declaration.VersionText}」不是確定版本";
                issues.Add(new GateIssue(ErrorCodes.VersionNotExact, declaration.File, declaration.Line, message, "寫成確定的版本，例如 1.2.0")
                {
                    Package = new GatePackage(declaration.Ecosystem, declaration.Name, declaration.VersionText, null),
                });
                continue;
            }

            if (policy.ApprovedLicenses is null)
            {
                continue;
            }

            var version = declaration.ExactVersion;
            var key = (declaration.Ecosystem, declaration.Ecosystem == PackageEcosystem.NuGet ? declaration.Name.ToLowerInvariant() : declaration.Name, version.ToLowerInvariant());
            if (!_cache.TryGetValue(key, out var result))
            {
                result = await registry.LookupAsync(declaration.Ecosystem, declaration.Name, version, cancellationToken).ConfigureAwait(false);
                _cache[key] = result;
            }

            var label = $"{kind} 套件 {declaration.Name}@{version}";
            switch (result)
            {
                case PackageLookupResult.NotFound:
                    issues.Add(Issue(ErrorCodes.PackageNotFound, declaration, version, null, $"{label} 不存在", "確認套件名稱與版本拼字（注意仿冒套件）"));
                    break;
                case PackageLookupResult.Unavailable:
                    issues.Add(Issue(ErrorCodes.ExternalServiceUnavailable, declaration, version, null,
                        $"無法連線 {kind} registry（外部服務問題），{label} 的授權檢查未完成", "稍後重新執行檢查"));
                    break;
                case PackageLookupResult.Found found:
                    var expression = LicenseExpression.TryParse(found.License);
                    if (expression is null)
                    {
                        issues.Add(Issue(ErrorCodes.LicenseUnknown, declaration, version, found.License,
                            $"查不到 {label} 的授權", "改用有標示 SPDX 授權的套件版本"));
                    }
                    else if (!expression.IsApproved(policy.ApprovedLicenses))
                    {
                        issues.Add(Issue(ErrorCodes.LicenseNotApproved, declaration, version, found.License,
                            $"{label} 的授權「{found.License}」不在核准清單",
                            $"改用核准授權的套件；核准清單：{string.Join("、", policy.ApprovedLicenses.Order(StringComparer.Ordinal))}"));
                    }

                    break;
            }
        }

        return CheckResult.From(GateCheck.Licenses, issues);
    }

    private static GateIssue Issue(string code, DependencyDeclaration declaration, string version, string? license, string message, string suggestion) =>
        new(code, declaration.File, declaration.Line, message, suggestion)
        {
            Package = new GatePackage(declaration.Ecosystem, declaration.Name, version, license),
        };
}
