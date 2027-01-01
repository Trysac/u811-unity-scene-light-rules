using System.Globalization;
using Xunit;

namespace Trysac.UnitySceneLightRules.Tests;

internal sealed class FakeRunner : IProcessRunner
{
    public FakeRunner(Func<IReadOnlyList<string>, ProcessResult> behaviour)
    {
        Behaviour = behaviour;
    }

    public string? Executable { get; private set; }

    public List<IReadOnlyList<string>> Calls { get; } = new();

    private Func<IReadOnlyList<string>, ProcessResult> Behaviour { get; }

    public ProcessResult Run(string executable, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        Executable = executable;
        Calls.Add(arguments);
        return Behaviour(arguments);
    }
}

/// <summary>Tests of the command line entry point with a fake process runner.</summary>
public sealed class CliTests
{
    private static readonly DateTimeOffset Now = new(2025, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static (int Code, string Out, string Err) Exec(IProcessRunner runner, params string[] args)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var code = Cli.Run(args, output, error, runner, Now);
        return (code, output.ToString(), error.ToString());
    }

    private static FakeRunner Unused()
    {
        return new FakeRunner(_ => ProcessResult.NotStarted());
    }

    private static string ReportJson(params Finding[] findings)
    {
        return Report.ToJson(Now, new List<InputFile>(), new string('0', 64), findings.Length == 0 ? "pass" : "fail", findings, "validator summary");
    }

    private static FakeRunner Writing(string content, int exit = 0)
    {
        return new FakeRunner(args =>
        {
            File.WriteAllText(args[2], content);
            return ProcessResult.Exited(exit);
        });
    }

    [Fact]
    public void PassingProjectExitsZeroAndWritesAValidReport()
    {
        using var p = FixtureProject.Create();
        var json = Path.Combine(p.Root, "out.json");
        var run = Exec(Unused(), p.Root, "--rules", p.RulesPath, "--json", json);
        Assert.Equal(0, run.Code);
        Assert.Contains("pass", run.Out, StringComparison.Ordinal);
        Assert.Contains("not run", run.Out, StringComparison.Ordinal);
        var text = File.ReadAllText(json);
        Assert.Empty(ReportValidator.Validate(text));
        Assert.DoesNotContain(p.Root, text, StringComparison.Ordinal);
        Assert.Contains("Assets/Scenes/Main.unity", text, StringComparison.Ordinal);
    }

    [Fact]
    public void FailingProjectExitsOne()
    {
        using var p = FixtureProject.Create(before: true);
        var run = Exec(Unused(), p.Root, "--rules", p.RulesPath);
        Assert.Equal(1, run.Code);
        Assert.Contains("quality-level-profile", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void UsageErrorsExitTwo()
    {
        using var p = FixtureProject.Create();
        Assert.Equal(2, Exec(Unused()).Code);
        Assert.Equal(2, Exec(Unused(), p.Root).Code);
        Assert.Equal(2, Exec(Unused(), "--bogus").Code);
        Assert.Equal(2, Exec(Unused(), p.Root, "--rules", "--json", "x").Code);
        Assert.Equal(2, Exec(Unused(), p.Root, "--rules").Code);
        Assert.Equal(2, Exec(Unused(), p.Root, "other", "--rules", p.RulesPath).Code);
        Assert.Equal(2, Exec(Unused(), p.Root, "--rules", Path.Combine(p.Root, "missing.json")).Code);
        Assert.Equal(2, Exec(Unused(), Path.Combine(p.Root, "nope"), "--rules", p.RulesPath).Code);
        Assert.Equal(2, Exec(Unused(), p.Root, "--rules", p.RulesPath, "--json", Path.Combine(p.Root, "no-dir", "out.json")).Code);
        p.Write("bad.json", "{not json");
        var bad = Exec(Unused(), p.Root, "--rules", Path.Combine(p.Root, "bad.json"));
        Assert.Equal(2, bad.Code);
        Assert.Contains("rules-invalid", bad.Err, StringComparison.Ordinal);
        p.Write("list.json", "[]");
        Assert.Equal(2, Exec(Unused(), p.Root, "--rules", Path.Combine(p.Root, "list.json")).Code);
        p.Write("type.json", "{\"platform\":3}");
        Assert.Equal(2, Exec(Unused(), p.Root, "--rules", Path.Combine(p.Root, "type.json")).Code);
    }

    [Fact]
    public void ValidatorFindingsAppearInTheReport()
    {
        using var p = FixtureProject.Create();
        var finding = new Finding("scene-missing-script", "error", "Assets/Scenes/Main.unity", 3, null, "A script is missing, because its file was removed.");
        var runner = Writing(ReportJson(finding));
        var json = Path.Combine(p.Root, "out.json");
        var run = Exec(runner, p.Root, "--rules", p.RulesPath, "--scene-validator", "u612-fake", "--json", json);
        Assert.Equal(1, run.Code);
        Assert.Equal("u612-fake", runner.Executable);
        Assert.Equal(p.Root, runner.Calls[0][0]);
        Assert.Equal("--json", runner.Calls[0][1]);
        var text = File.ReadAllText(json);
        Assert.Contains("scene-missing-script", text, StringComparison.Ordinal);
        Assert.Empty(ReportValidator.Validate(text));
    }

    [Fact]
    public void AValidatorThatPassesKeepsTheVerdictPass()
    {
        using var p = FixtureProject.Create();
        var run = Exec(Writing(ReportJson()), p.Root, "--rules", p.RulesPath, "--scene-validator", "u612-fake");
        Assert.Equal(0, run.Code);
        Assert.DoesNotContain("not run", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidatorFailuresAreNotMeasured()
    {
        using var p = FixtureProject.Create();
        var json = Path.Combine(p.Root, "out.json");
        var cases = new List<FakeRunner>
        {
            Writing(ReportJson(), 2),
            Writing(ReportJson(), 3),
            Writing("{}"),
            Writing("not json at all"),
            Writing(ReportJson().Replace("\"pass\"", "\"not_measured\"", StringComparison.Ordinal)),
            new FakeRunner(_ => ProcessResult.Exited(0)),
            new FakeRunner(_ => ProcessResult.NotStarted()),
            new FakeRunner(_ => ProcessResult.Expired()),
        };
        foreach (var runner in cases)
        {
            var run = Exec(runner, p.Root, "--rules", p.RulesPath, "--scene-validator", "u612-fake", "--json", json);
            Assert.Equal(3, run.Code);
            Assert.Contains("not_measured", run.Out, StringComparison.Ordinal);
            Assert.Contains("\"verdict\": \"not_measured\"", File.ReadAllText(json), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AValidatorWithoutArgumentsInTheRulesIsAUsageError()
    {
        using var p = FixtureProject.Create();
        p.Write("rules.json", FixtureProject.BaseRules.Replace(",\"scene_validator_args\":[\"{project}\",\"--json\",\"{report}\"]", string.Empty, StringComparison.Ordinal));
        var run = Exec(Unused(), p.Root, "--rules", p.RulesPath, "--scene-validator", "u612-fake");
        Assert.Equal(2, run.Code);
    }

    [Fact]
    public void ABinarySceneExitsThreeWithUseForceText()
    {
        using var p = FixtureProject.Create();
        p.WriteBytes("Assets/Scenes/Bin.unity", new byte[] { 0x55, 0x6E, 0x69, 0x74, 0x79, 0x46, 0x53, 0x00 });
        var json = Path.Combine(p.Root, "out.json");
        var run = Exec(Unused(), p.Root, "--rules", p.RulesPath, "--json", json);
        Assert.Equal(3, run.Code);
        Assert.Contains("use Force Text", run.Err, StringComparison.Ordinal);
        Assert.Empty(ReportValidator.Validate(File.ReadAllText(json)));
    }

    [Fact]
    public void AnEmptyProjectExitsThree()
    {
        using var p = new FixtureProject();
        p.Write("rules.json", FixtureProject.BaseRules);
        var run = Exec(Unused(), p.Root, "--rules", p.RulesPath);
        Assert.Equal(3, run.Code);
        Assert.Contains("not_measured", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void NullArgumentsAreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => Cli.Run(null!, TextWriter.Null, TextWriter.Null, Unused(), Now));
    }

    [Fact]
    public void TheSystemRunnerReportsAMissingExecutable()
    {
        var runner = new SystemProcessRunner();
        var result = runner.Run(Path.Combine(Path.GetTempPath(), "usl-no-such-command"), new List<string>(), TimeSpan.FromSeconds(5));
        Assert.False(result.Started);
    }

    [Fact]
    public void TheSystemRunnerStartsAnExecutableGivenByARelativePath()
    {
        var host = Environment.ProcessPath!;
        var relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), host).Replace('\\', '/');
        var result = new SystemProcessRunner().Run(relative, new List<string> { "--version" }, TimeSpan.FromSeconds(60));
        Assert.True(result.Started);
    }

    [Fact]
    public void TheSystemRunnerRunsARealCommand()
    {
        var runner = new SystemProcessRunner();
        var result = runner.Run("dotnet", new List<string> { "--version" }, TimeSpan.FromSeconds(60));
        if (result.Started)
        {
            Assert.False(result.TimedOut);
            Assert.Equal(0, result.ExitCode);
        }
    }
}
