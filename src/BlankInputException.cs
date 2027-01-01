namespace Trysac.UnityPerfProbe;

/// <summary>Base error of the library, with a stable machine-readable code.</summary>
public class PerfException : Exception
{
    private const int MaxMessage = 200;

    /// <summary>Creates a generic error.</summary>
    public PerfException()
        : this("error", "probe error")
    {
    }

    /// <summary>Creates a generic error with a message.</summary>
    /// <param name="message">The message, cut to 200 characters.</param>
    public PerfException(string message)
        : this("error", message)
    {
    }

    /// <summary>Creates a generic error with a message and a cause.</summary>
    /// <param name="message">The message, cut to 200 characters.</param>
    /// <param name="innerException">The cause.</param>
    public PerfException(string message, Exception innerException)
        : this("error", message, innerException)
    {
    }

    /// <summary>Creates an error with a stable code.</summary>
    /// <param name="code">The stable code.</param>
    /// <param name="message">The message, cut to 200 characters.</param>
    public PerfException(string code, string message)
        : base(Trim(message))
    {
        Code = code;
    }

    /// <summary>Creates an error with a stable code and a cause.</summary>
    /// <param name="code">The stable code.</param>
    /// <param name="message">The message, cut to 200 characters.</param>
    /// <param name="innerException">The cause.</param>
    public PerfException(string code, string message, Exception innerException)
        : base(Trim(message), innerException)
    {
        Code = code;
    }

    /// <summary>Gets the stable machine-readable code.</summary>
    public string Code { get; } = "error";

    private static string Trim(string? message)
    {
        var text = message ?? string.Empty;
        return text.Length > MaxMessage ? text[..MaxMessage] : text;
    }
}
