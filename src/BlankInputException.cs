namespace Trysac.UnitySceneLightRules;

/// <summary>Base error of the library with a stable machine-readable code and a process exit code.</summary>
public sealed class ToolException : Exception
{
    private const int MaxMessage = 200;

    /// <summary>Creates a generic tool error.</summary>
    public ToolException()
        : this("tool-error", "tool error", 2)
    {
    }

    /// <summary>Creates a generic tool error with a message.</summary>
    /// <param name="message">The message, clipped to 200 characters.</param>
    public ToolException(string message)
        : this("tool-error", message, 2)
    {
    }

    /// <summary>Creates a generic tool error with a message and a cause.</summary>
    /// <param name="message">The message, clipped to 200 characters.</param>
    /// <param name="innerException">The cause.</param>
    public ToolException(string message, Exception innerException)
        : base(Clip(message), innerException)
    {
        Code = "tool-error";
        ExitCode = 2;
    }

    /// <summary>Creates a tool error.</summary>
    /// <param name="code">Stable machine-readable code.</param>
    /// <param name="message">The message, clipped to 200 characters.</param>
    /// <param name="exitCode">Process exit code that the error maps to (2 usage or configuration, 3 not measured).</param>
    public ToolException(string code, string message, int exitCode)
        : base(Clip(message))
    {
        Code = code;
        ExitCode = exitCode;
    }

    /// <summary>Stable machine-readable code of the error.</summary>
    public string Code { get; } = "tool-error";

    /// <summary>Process exit code that the error maps to.</summary>
    public int ExitCode { get; } = 2;

    private static string Clip(string message)
    {
        if (message is null)
        {
            return string.Empty;
        }
        return message.Length <= MaxMessage ? message : message.Substring(0, MaxMessage);
    }
}
