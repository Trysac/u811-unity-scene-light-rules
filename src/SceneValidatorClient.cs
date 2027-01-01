using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Trysac.UnitySceneLightRules;

/// <summary>Result of starting an external process.</summary>
public sealed class ProcessResult
{
    private ProcessResult(bool started, bool timedOut, int exitCode)
    {
        Started = started;
        TimedOut = timedOut;
        ExitCode = exitCode;
    }

    /// <summary>The process could be started.</summary>
    public bool Started { get; }

    /// <summary>The process was killed after the timeout.</summary>
    public bool TimedOut { get; }

    /// <summary>Exit code (-1 when it did not exit by itself).</summary>
    public int ExitCode { get; }

    /// <summary>The process could not be started.</summary>
    /// <returns>The result.</returns>
    public static ProcessResult NotStarted() => new(false, false, -1);

    /// <summary>The process did not finish in time.</summary>
    /// <returns>The result.</returns>
    public static ProcessResult Expired() => new(true, true, -1);

    /// <summary>The process exited.</summary>
    /// <param name="exitCode">Its exit code.</param>
    /// <returns>The result.</returns>
    public static ProcessResult Exited(int exitCode) => new(true, false, exitCode);
}

/// <summary>Runs an external command with an argument list, never through a shell.</summary>
public interface IProcessRunner
{
    /// <summary>Runs the command and waits for it.</summary>
    /// <param name="executable">Executable path.</param>
    /// <param name="arguments">Arguments, one element per argument.</param>
    /// <param name="timeout">Maximum run time.</param>
    /// <returns>The outcome.</returns>
    ProcessResult Run(string executable, IReadOnlyList<string> arguments, TimeSpan timeout);
}

/// <summary>Runs real processes.</summary>
public sealed class SystemProcessRunner : IProcessRunner
{
    /// <inheritdoc />
    public ProcessResult Run(string executable, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        // Windows does not start "tools/x.exe" by a relative path with forward slashes.
        var target = File.Exists(executable) ? Path.GetFullPath(executable) : executable;
        var info = new ProcessStartInfo(target)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }
        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return ProcessResult.NotStarted();
            }
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit((int)Math.Min(timeout.TotalMilliseconds, int.MaxValue)))
            {
                try
                {
                    process.Kill(true);
                }
                catch (InvalidOperationException)
                {
                    // The process ended between the wait and the kill.
                }
                return ProcessResult.Expired();
            }
            process.WaitForExit();
            return ProcessResult.Exited(process.ExitCode);
        }
        catch (Win32Exception)
        {
            return ProcessResult.NotStarted();
        }
        catch (InvalidOperationException)
        {
            return ProcessResult.NotStarted();
        }
    }
}

/// <summary>Outcome of calling the external scene validator.</summary>
public sealed class SceneValidatorOutcome
{
    private SceneValidatorOutcome(bool measured, string reason, IReadOnlyList<Finding> findings)
    {
        Measured = measured;
        Reason = reason;
        Findings = findings;
    }

    /// <summary>A valid report was read.</summary>
    public bool Measured { get; }

    /// <summary>Why it was not measured (empty when measured).</summary>
    public string Reason { get; }

    /// <summary>Findings of its report, unchanged.</summary>
    public IReadOnlyList<Finding> Findings { get; }

    /// <summary>The command produced a valid report.</summary>
    /// <param name="findings">Its findings.</param>
    /// <returns>The outcome.</returns>
    public static SceneValidatorOutcome Success(IReadOnlyList<Finding> findings) => new(true, string.Empty, findings);

    /// <summary>The command failed; the verdict must be not_measured.</summary>
    /// <param name="reason">Short reason.</param>
    /// <returns>The outcome.</returns>
    public static SceneValidatorOutcome Failure(string reason) => new(false, reason, new List<Finding>());
}

/// <summary>Calls the separate scene validator console command and reads its C5 report.</summary>
public static class SceneValidatorClient
{
    private const long MaxReportBytes = 8L * 1024 * 1024;

    /// <summary>Runs the validator.</summary>
    /// <param name="runner">Process runner.</param>
    /// <param name="executable">Validator executable.</param>
    /// <param name="rules">Rules with the key scene_validator_args (placeholders {project} and {report}).</param>
    /// <param name="projectRoot">Project root.</param>
    /// <param name="timeout">Maximum run time.</param>
    /// <returns>Its findings, or a failure that means not measured.</returns>
    /// <exception cref="ToolException">The rules file has no scene_validator_args.</exception>
    public static SceneValidatorOutcome Run(IProcessRunner runner, string executable, Rules rules, string projectRoot, TimeSpan timeout)
    {
        var template = rules.GetStringList("scene_validator_args");
        if (template is null)
        {
            throw new ToolException("usage", "--scene-validator needs scene_validator_args in the rules file", 2);
        }
        var report = Path.Combine(Path.GetTempPath(), "c5-" + Guid.NewGuid().ToString("N") + ".json");
        var arguments = new List<string>();
        foreach (var item in template)
        {
            arguments.Add(item.Replace("{project}", projectRoot, StringComparison.Ordinal).Replace("{report}", report, StringComparison.Ordinal));
        }
        try
        {
            var result = runner.Run(executable, arguments, timeout);
            if (!result.Started)
            {
                return SceneValidatorOutcome.Failure("scene validator could not be started");
            }
            if (result.TimedOut)
            {
                return SceneValidatorOutcome.Failure("scene validator timed out");
            }
            if (result.ExitCode != 0 && result.ExitCode != 1)
            {
                return SceneValidatorOutcome.Failure("scene validator exited with code " + result.ExitCode.ToString(CultureInfo.InvariantCulture));
            }
            if (!File.Exists(report))
            {
                return SceneValidatorOutcome.Failure("scene validator wrote no report");
            }
            var text = Encoding.UTF8.GetString(SafeFile.ReadAllBytes(report, "scene validator report", MaxReportBytes, 3));
            if (ReportValidator.Validate(text).Count > 0)
            {
                return SceneValidatorOutcome.Failure("scene validator wrote an invalid report");
            }
            return Parse(text);
        }
        finally
        {
            try
            {
                File.Delete(report);
            }
            catch (IOException)
            {
                // A leftover temporary file is harmless.
            }
            catch (UnauthorizedAccessException)
            {
                // A leftover temporary file is harmless.
            }
        }
    }

    private static SceneValidatorOutcome Parse(string text)
    {
        using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 16 });
        var root = doc.RootElement;
        if (root.GetProperty("verdict").GetString() == "not_measured")
        {
            return SceneValidatorOutcome.Failure("scene validator reported not_measured");
        }
        var findings = new List<Finding>();
        foreach (var item in root.GetProperty("findings").EnumerateArray())
        {
            findings.Add(new Finding(
                item.GetProperty("rule").GetString() ?? string.Empty,
                item.GetProperty("severity").GetString() ?? string.Empty,
                item.GetProperty("subject").GetString() ?? string.Empty,
                Scalar(item.GetProperty("value")),
                Scalar(item.GetProperty("limit")),
                item.GetProperty("message").GetString() ?? string.Empty));
        }
        return SceneValidatorOutcome.Success(findings);
    }

    private static object? Scalar(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                return element.TryGetInt64(out var whole) ? whole : element.GetDouble();
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                return null;
        }
    }
}
