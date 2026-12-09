using SkillHub.Domain.Registry;
using SkillHub.Domain.Registry.Dependencies;

namespace SkillHub.UnitTests.Domain.Registry;

// T026：research R9（含 Central Package Management，QA analyze F7）
public class DependencyParserTests
{
    private const string Dir = "skills/x";

    private static DependencyScanResult Scan(params (string Path, string Text)[] files) =>
        DependencyScanner.Scan(Dir, files.ToDictionary(f => Dir + "/" + f.Path, f => f.Text));

    [Fact]
    public void Package_json_reads_all_four_sections_with_lines()
    {
        var result = Scan(("package.json", """
            {
              "name": "x",
              "dependencies": { "left-pad": "1.3.0" },
              "devDependencies": { "jest": "^29.0.0" },
              "optionalDependencies": { "fsevents": "2.3.3" },
              "peerDependencies": { "react": "18.2.0" }
            }
            """));
        Assert.Empty(result.Errors);
        Assert.Equal(["left-pad", "jest", "fsevents", "react"], result.Declarations.Select(d => d.Name));
        var leftPad = result.Declarations[0];
        Assert.Equal(PackageEcosystem.Npm, leftPad.Ecosystem);
        Assert.Equal("1.3.0", leftPad.ExactVersion);
        Assert.Equal(3, leftPad.Line);
        Assert.Equal("skills/x/package.json", leftPad.File);
        Assert.Null(result.Declarations[1].ExactVersion);
        Assert.Equal("^29.0.0", result.Declarations[1].VersionText);
    }

    [Fact]
    public void Package_lock_packages_section_marks_transitive_dependencies()
    {
        var result = Scan(("package-lock.json", """
            {
              "lockfileVersion": 3,
              "packages": {
                "": { "dependencies": { "a": "1.0.0" } },
                "node_modules/a": { "version": "1.0.0" },
                "node_modules/b": { "version": "2.0.0" },
                "node_modules/a/node_modules/c": { "version": "3.0.0" },
                "node_modules/@scope/d": { "version": "4.0.0" }
              }
            }
            """));
        var byName = result.Declarations.ToDictionary(d => d.Name);
        Assert.False(byName["a"].IsTransitive);
        Assert.True(byName["b"].IsTransitive);
        Assert.True(byName["c"].IsTransitive);
        Assert.Equal("4.0.0", byName["@scope/d"].ExactVersion);
        Assert.Equal(5, byName["a"].Line);
    }

    [Fact]
    public void Csproj_package_reference_with_version()
    {
        var result = Scan(("src/a.csproj", "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.3\" />\n  </ItemGroup>\n</Project>\n"));
        var d = Assert.Single(result.Declarations);
        Assert.Equal(PackageEcosystem.NuGet, d.Ecosystem);
        Assert.Equal("13.0.3", d.ExactVersion);
        Assert.Equal(3, d.Line);
    }

    [Fact]
    public void Central_package_management_takes_version_from_nearest_props()
    {
        var result = Scan(
            ("Directory.Packages.props", "<Project>\n  <ItemGroup>\n    <PackageVersion Include=\"Serilog\" Version=\"4.4.1\" />\n  </ItemGroup>\n</Project>\n"),
            ("src/a.csproj", "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"serilog\" />\n  </ItemGroup>\n</Project>\n"));
        // 同一套件版本只回報一次（取第一個出現位置）
        var d = Assert.Single(result.Declarations);
        Assert.Equal("4.4.1", d.ExactVersion);
    }

    [Fact]
    public void Version_override_wins_over_central_version()
    {
        var result = Scan(
            ("Directory.Packages.props", "<Project><ItemGroup><PackageVersion Include=\"A\" Version=\"1.0.0\" /></ItemGroup></Project>"),
            ("src/a.csproj", "<Project><ItemGroup><PackageReference Include=\"A\" VersionOverride=\"2.0.0\" /></ItemGroup></Project>"));
        Assert.Contains(result.Declarations, d => d.ExactVersion == "2.0.0" && d.File.EndsWith("a.csproj", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_central_version_is_not_exact_and_points_at_the_csproj_line()
    {
        var result = Scan(("src/a.csproj", "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"A\" />\n  </ItemGroup>\n</Project>\n"));
        var d = Assert.Single(result.Declarations);
        Assert.Null(d.ExactVersion);
        Assert.Equal("", d.VersionText);
        Assert.Equal("skills/x/src/a.csproj", d.File);
        Assert.Equal(3, d.Line);
    }

    [Fact]
    public void Props_outside_the_skill_folder_is_not_used()
    {
        var files = new Dictionary<string, string>
        {
            ["skills/Directory.Packages.props"] = "<Project><ItemGroup><PackageVersion Include=\"A\" Version=\"1.0.0\" /></ItemGroup></Project>",
            ["skills/x/a.csproj"] = "<Project><ItemGroup><PackageReference Include=\"A\" /></ItemGroup></Project>",
        };
        var result = DependencyScanner.Scan(Dir, files.Where(f => f.Key.StartsWith(Dir + "/", StringComparison.Ordinal)).ToDictionary());
        Assert.Null(Assert.Single(result.Declarations).ExactVersion);
    }

    [Fact]
    public void Packages_config_is_read()
    {
        var result = Scan(("packages.config", "<?xml version=\"1.0\"?>\n<packages>\n  <package id=\"jQuery\" version=\"3.7.1\" />\n</packages>\n"));
        var d = Assert.Single(result.Declarations);
        Assert.Equal("jQuery", d.Name);
        Assert.Equal(3, d.Line);
    }

    [Fact]
    public void Packages_lock_json_marks_transitive_and_skips_projects()
    {
        var result = Scan(("packages.lock.json", """
            {
              "version": 1,
              "dependencies": {
                "net8.0": {
                  "A": { "type": "Direct", "requested": "[1.0.0, )", "resolved": "1.0.0" },
                  "B": { "type": "Transitive", "resolved": "2.0.0" },
                  "C": { "type": "Project" }
                }
              }
            }
            """));
        Assert.Equal(["A", "B"], result.Declarations.Select(d => d.Name));
        Assert.False(result.Declarations[0].IsTransitive);
        Assert.True(result.Declarations[1].IsTransitive);
    }

    [Fact]
    public void Same_package_version_is_reported_once()
    {
        var result = Scan(
            ("a/package.json", """{"dependencies":{"x":"1.0.0"}}"""),
            ("b/package.json", """{"dependencies":{"x":"1.0.0"}}"""));
        Assert.Single(result.Declarations);
    }

    [Fact]
    public void Node_modules_files_are_not_scanned() =>
        Assert.Empty(Scan(("node_modules/a/package.json", """{"dependencies":{"x":"^1"}}""")).Declarations);

    [Theory]
    [InlineData("package.json", "{ not json")]
    [InlineData("a.csproj", "<Project><ItemGroup>")]
    public void Unparseable_files_are_reported(string path, string text) => Assert.Single(Scan((path, text)).Errors);
}

// T027：FR-006「確定版本」
public class ExactVersionRulesTests
{
    [Theory]
    [InlineData("1.2.3")]
    [InlineData("1.2.3-beta.1")]
    public void Npm_exact_versions_are_accepted(string version) => Assert.Equal(version, ExactVersionRules.Npm(version));

    [Theory]
    [InlineData("^1.2.3")]
    [InlineData("~1.2.3")]
    [InlineData(">=1")]
    [InlineData("*")]
    [InlineData("1.x")]
    [InlineData("latest")]
    [InlineData("file:../x")]
    [InlineData("git+https://example.invalid/x.git")]
    [InlineData("https://example.invalid/x.tgz")]
    [InlineData("")]
    public void Npm_non_exact_versions_are_rejected(string version) => Assert.Null(ExactVersionRules.Npm(version));

    [Theory]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("[1.2.3]", "1.2.3")]
    [InlineData("1.2.3.4", "1.2.3.4")]
    public void NuGet_exact_versions_are_accepted(string version, string expected) => Assert.Equal(expected, ExactVersionRules.NuGet(version));

    [Theory]
    [InlineData("[1.0,2.0)")]
    [InlineData("1.*")]
    [InlineData("(1.0,)")]
    [InlineData("[1.0,]")]
    [InlineData("")]
    public void NuGet_ranges_and_floating_versions_are_rejected(string version) => Assert.Null(ExactVersionRules.NuGet(version));
}

// T028：SPDX 運算式
public class LicenseExpressionTests
{
    private static readonly HashSet<string> Approved = new(["MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "ISC", "0BSD"], StringComparer.OrdinalIgnoreCase);

    private static bool? Approve(string text) => LicenseExpression.TryParse(text)?.IsApproved(Approved);

    [Theory]
    [InlineData("MIT", true)]
    [InlineData("(MIT OR GPL-3.0-only)", true)]
    [InlineData("MIT AND GPL-3.0-only", false)]
    [InlineData("GPL-3.0-only", false)]
    [InlineData("Apache-2.0 WITH LLVM-exception", true)]
    [InlineData("GPL-2.0-only WITH Classpath-exception-2.0", false)]
    [InlineData("MIT OR GPL-3.0-only AND LGPL-2.1-only", true)]
    [InlineData("(MIT OR GPL-3.0-only) AND LGPL-2.1-only", false)]
    [InlineData("mit or gpl-3.0-only", true)]
    [InlineData("MIT AND (ISC OR GPL-3.0-only)", true)]
    public void Expressions_are_evaluated(string text, bool expected) => Assert.Equal(expected, Approve(text));

    [Theory]
    [InlineData("LicenseRef-x")]
    [InlineData("UNLICENSED")]
    [InlineData("SEE LICENSE IN LICENSE.txt")]
    [InlineData("MIT AND")]
    [InlineData("(MIT")]
    [InlineData("MIT OR OR ISC")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("MIT, ISC")]
    public void Unknown_or_malformed_expressions_are_not_parsed(string? text) => Assert.Null(LicenseExpression.TryParse(text));
}
