using System;
using System.Text.Json;

namespace Key2Joy.Mapping;

/// <summary>
/// Thrown when a mapping profile file can't be read or isn't valid JSON (e.g. after
/// being edited by hand).
/// </summary>
public class MappingProfileLoadException : Exception
{
    /// <summary>
    /// The path of the profile that failed to load.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// The 1-based line where the JSON became invalid, if known.
    /// </summary>
    public long? LineNumber { get; }

    /// <summary>
    /// The 1-based position on <see cref="LineNumber"/> where the JSON became invalid, if known.
    /// </summary>
    public long? Position { get; }

    public MappingProfileLoadException(string filePath, string reason, Exception innerException = null)
        : this(filePath, reason, null, null, innerException)
    { }

    // System.Text.Json reports 0-based positions, people count from 1
    public MappingProfileLoadException(string filePath, JsonException innerException)
        : this(
            filePath,
            GetReason(innerException),
            innerException.LineNumber + 1,
            innerException.BytePositionInLine + 1,
            innerException)
    { }

    private MappingProfileLoadException(string filePath, string reason, long? lineNumber, long? position, Exception innerException)
        : base(BuildMessage(filePath, reason, lineNumber, position), innerException)
    {
        this.FilePath = filePath;
        this.LineNumber = lineNumber;
        this.Position = position;
    }

    private static string BuildMessage(string filePath, string reason, long? lineNumber, long? position)
    {
        var location = lineNumber != null
            ? $" (line {lineNumber}, position {position})"
            : string.Empty;

        return $"The profile \"{filePath}\" could not be loaded{location}: {reason}";
    }

    /// <summary>
    /// System.Text.Json appends a 0-based "Path: ... | LineNumber: ... | BytePositionInLine: ..."
    /// suffix to its messages. We report the (1-based) location ourselves, so strip it.
    /// </summary>
    private static string GetReason(JsonException exception)
    {
        var message = exception.Message;
        var suffixIndex = message.IndexOf(" Path: ", StringComparison.Ordinal);

        if (suffixIndex < 0)
        {
            suffixIndex = message.IndexOf(" LineNumber: ", StringComparison.Ordinal);
        }

        return suffixIndex > 0
            ? message.Substring(0, suffixIndex)
            : message;
    }
}
