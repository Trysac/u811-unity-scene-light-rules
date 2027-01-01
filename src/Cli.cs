using System.Text;
using System.Text.RegularExpressions;

namespace Trysac.UnitySceneLightRules;

/// <summary>Command-line entry point of the checker; the logic lives in the library.</summary>
public static class Cli
{
    private static readonly TimeSpan ValidatorTimeout = TimeSpan.FromMinutes(2);

    /// <summary>Runs the command: <c>&lt;project root&gt; --rules &lt;file&gt; [--scene-validator &lt;exe&gt;] [--json &lt;file&gt;]</c>.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="output">Writer of the readable summary.</param>
    /// <param name="error">Writer of errors.</param>
    /// <param name="runner">Runner of the external scene validator.</param>
    /// <param name="now">Report date.</param>
    /// <returns>0 pass or advisory, 1 findings with severity error, 2 usage or configuration, 3 not measured.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, IProcessRunner runner, DateTimeOffset now)
    {
        if (args is null || output is null || error is null || runner is null)
        {
            throw new ArgumentNullException(nameof(args));
        }
        var options = Parse(args, error);
        if (options is null)
        {
            return 2;
        }
        Rules? rules = null;
        try
        {
            rules = Rules.Load(options.RulesPath);
            var result = ProjectChecker.Run(options.Root, rules);
            var findings = new List<Finding>(result.Findings);
            var notes = new List<string>();
            var notMeasured = false;
            if (options.SceneValidator is null)
            {
                notes.Add("scene validator rules not run (no --scene-validator)");
            }
            else
            {
                var outcome = SceneValidatorClient.Run(runner, options.SceneValidator, rules, options.Root, ValidatorTimeout);
                if (outcome.Measured)
                {
                    findings.AddRange(outcome.Findings);
                }
                else
                {
                    notMeasured = true;
                    notes.Add(outcome.Reason);
                }
            }
            if (result.Inputs.Count == 0)
            {
                notes.Add("no project file was read");
            }
            return Finish(options, rules, now, result.Inputs, findings, notMeasured, notes, output);
        }
        catch (ToolException ex)
        {
            error.WriteLine("error [" + ex.Code + "]: " + ex.Message);
            if (ex.ExitCode == 3 && rules is not null)
            {
                TryFinish(options, rules, now, ex.Message, output);
            }
            return ex.ExitCode;
        }
        catch (IOException)
        {
            error.WriteLine("error [io]: a file could not be read or written");
            return 2;
        }
        catch (UnauthorizedAccessException)
        {
            error.WriteLine("error [io]: a file could not be read or written");
            return 2;
        }
        catch (RegexMatchTimeoutException)
        {
            error.WriteLine("error [regex-timeout]: a file took too long to read");
            return 2;
        }
    }

    private static void TryFinish(CliOptions options, Rules rules, DateTimeOffset now, string reason, TextWriter output)
    {
        try
        {
            Finish(options, rules, now, new List<InputFile>(), new List<Finding>(), true, new List<string> { reason }, output);
        }
        catch (ToolException)
        {
            // The original error is already reported.
        }
        catch (IOException)
        {
            // The original error is already reported.
        }
        catch (UnauthorizedAccessException)
        {
            // The original error is already reported.
        }
    }

    private static int Finish(CliOptions options, Rules rules, DateTimeOffset now, IReadOnlyList<InputFile> inputs, List<Finding> findings, bool notMeasured, List<string> notes, TextWriter output)
    {
        var verdict = Report.Verdict(notMeasured, inputs.Count, findings);
        var summary = Report.Summary(verdict, inputs.Count, findings, notes);
        var json = Report.ToJson(now, inputs, rules.Sha256, verdict, findings, summary);
        if (ReportValidator.Validate(json).Count > 0)
        {
            throw new ToolException("report-invalid", "internal error: the report does not match tool-report.v1", 2);
        }
        if (options.JsonPath is not null)
        {
            File.WriteAllText(options.JsonPath, json, new UTF8Encoding(false));
        }
        output.WriteLine(summary);
        foreach (var finding in findings)
        {
            output.WriteLine("[" + finding.Severity + "] " + finding.Rule + " " + finding.Subject + ": " + finding.Message);
        }
        return Report.ExitCode(verdict);
    }

    private static CliOptions? Parse(IReadOnlyList<string> args, TextWriter error)
    {
        string? root = null;
        string? rules = null;
        string? validator = null;
        string? json = null;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg == "--rules" || arg == "--scene-validator" || arg == "--json")
            {
                if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    error.WriteLine("error [usage]: option " + arg + " needs a value");
                    return null;
                }
                i++;
                if (arg == "--rules")
                {
                    rules = args[i];
                }
                else if (arg == "--json")
                {
                    json = args[i];
                }
                else
                {
                    validator = args[i];
                }
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                error.WriteLine("error [usage]: unknown option");
                return null;
            }
            else if (root is null)
            {
                root = arg;
            }
            else
            {
                error.WriteLine("error [usage]: only one project root is accepted");
                return null;
            }
        }
        if (root is null || rules is null)
        {
            error.WriteLine("usage: <project root> --rules <file> [--scene-validator <exe>] [--json <file>]");
            return null;
        }
        return new CliOptions(root, rules, validator, json);
    }

    private sealed class CliOptions
    {
        public CliOptions(string root, string rulesPath, string? sceneValidator, string? jsonPath)
        {
            Root = root;
            RulesPath = rulesPath;
            SceneValidator = sceneValidator;
            JsonPath = jsonPath;
        }

        public string Root { get; }

        public string RulesPath { get; }

        public string? SceneValidator { get; }

        public string? JsonPath { get; }
    }
}
