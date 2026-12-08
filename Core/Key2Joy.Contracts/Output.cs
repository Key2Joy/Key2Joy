using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using Key2Joy.Contracts.Util;

namespace Key2Joy.Contracts;

public static class Output
{
    private const string APP_DIR = "Key2Joy";
    private const string LogOutputPath = "Logs";

    public enum OutputModes
    {
        /// <summary>
        /// Outputs prints, warnings and error messages
        /// </summary>
        Default,

        /// <summary>
        /// Prints everything
        /// </summary>
        Verbose
    }

    public static event Action<string> OnNewLogLine;

    public static OutputModes OutputMode { get; set; } = OutputModes.Verbose;

    private static string GetAppDataDirectoryPath()
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            APP_DIR);

    /// <summary>
    /// Checks that the app data directory (in the user's Documents) exists or can be created, and
    /// that files can be written to it. Key2Joy stores its config, profiles and logs there, so it
    /// can't run without it. Writing can be blocked by e.g. Windows' Controlled folder access.
    /// </summary>
    /// <param name="directory">The full path of the app data directory that was checked.</param>
    /// <param name="error">Why the directory isn't writable, or null if it is.</param>
    public static bool CanWriteToAppDataDirectory(out string directory, out Exception error)
    {
        // If there's no Documents folder its path is empty, making the app data directory relative to
        // the working directory. Resolve it, so the user is told where we actually tried to write.
        directory = Path.GetFullPath(GetAppDataDirectoryPath());

        return CanWriteToDirectory(directory, out error);
    }

    /// <summary>
    /// Checks that the directory exists or can be created, and that files can be created in it.
    /// </summary>
    /// <param name="directory">The directory to check.</param>
    /// <param name="error">Why the directory isn't writable, or null if it is.</param>
    public static bool CanWriteToDirectory(string directory, out Exception error)
    {
        error = null;

        try
        {
            Directory.CreateDirectory(directory);

            var probePath = Path.Combine(directory, $".write-test-{Guid.NewGuid():N}");
            // The probe file removes itself when closed, even if we're killed before getting to that.
            using (new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            { }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            error = ex;
            return false;
        }
    }

    /// <summary>
    /// Explains to the user why Key2Joy can't run when <see cref="CanWriteToAppDataDirectory"/> fails,
    /// and what they can do about it.
    /// </summary>
    public static string GetAppDataDirectoryNotWritableMessage(string directory, Exception error)
        => $"Key2Joy can't write to \"{directory}\", where it stores its settings, profiles and logs:\n\n"
            + $"{error?.Message}\n\n"
            + "Make sure the folder isn't read-only and that your Documents folder is available. "
            + "If Windows Security's \"Controlled folder access\" is turned on, allow Key2Joy through it.";

    public static string GetAppDataDirectory()
    {
        var directory = GetAppDataDirectoryPath();

        if (!string.IsNullOrWhiteSpace(directory)
            && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        return directory;
    }

    public static string GetLogPath(DateTime? day = null)
    {
        if (day == null)
        {
            day = DateTime.Now;
        }

        var directory = Path.Combine(GetAppDataDirectory(), LogOutputPath);

        if (!string.IsNullOrWhiteSpace(directory)
            && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var dayString = ((DateTime)day).ToString("yyyy-MM-dd");
        return Path.Combine(directory, $"{dayString}.log");
    }

    public static void WriteLine(params object[] parts)
    {
        StringBuilder output = new();
        output.Append("[");
        output.Append(DateTime.Now.ToString("HH:mm:ss"));
        output.Append("] ");

        foreach (var part in parts)
        {
            output.Append(part.ToString());
        }

        var outputLine = output.ToString();

        using (EventLog eventLog = new("Application"))
        {
            eventLog.Source = "Application";
            eventLog.WriteEntry(outputLine, EventLogEntryType.Information, 101, 1);
        }

        Debug.WriteLine(outputLine);
        RetryHelper.RetryOnException(
            () => File.AppendAllText(GetLogPath(), outputLine + Environment.NewLine),
            TimeSpan.FromSeconds(1),
            5,
            typeof(IOException)
        );

        OnNewLogLine?.Invoke(outputLine);
    }

    public static void WriteLine(OutputModes messageMode = OutputModes.Default, params object[] parts)
    {
        if (OutputMode != OutputModes.Verbose && messageMode == OutputModes.Verbose)
        {
            return;
        }

        WriteLine(parts);
    }
}
