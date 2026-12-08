using System;
using Key2Joy.Contracts;
using Key2Joy.Extensions;
using Key2Joy.LowLevelInput.SimulatedGamePad;
using Key2Joy.Mapping;
using Key2Joy.Mapping.Actions.Logic;
using Key2Joy.Util;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Key2Joy.App;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : Application
{
    public static Window? CurrentWindow { get; private set; }

    private static bool shouldStartMinimized;
    private static Action? cleanupHandle;

    /// <summary>
    /// Initializes the singleton application object.  This is the first line of authored code
    /// executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App() => this.InitializeComponent();

    /// <summary>
    /// Invoked when the application is launched.
    /// </summary>
    /// <param name="args">Details about the launch request and process.</param>
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Everything below reads from and writes to this directory, crashing without a trace if it can't.
        if (!Output.CanWriteToAppDataDirectory(out var appDataDirectory, out var error))
        {
            PInvoke.MessageBox(
                HWND.Null,
                $"{Output.GetAppDataDirectoryNotWritableMessage(appDataDirectory, error)}\n\nKey2Joy will now close.",
                "Key2Joy can't start",
                MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONERROR | MESSAGEBOX_STYLE.MB_SETFOREGROUND);

            // Nothing has been initialized and no window exists yet, so there's nothing to clean up.
            // Unlike Exit() this ends the process right away and with a failure exit code.
            Environment.Exit(1);
            return;
        }

        cleanupHandle = Key2JoyManager.InitHandle(OnRunAppCommand);
        var commandLineArguments = Environment.GetCommandLineArgs();

        foreach (var arg in commandLineArguments)
        {
            if (arg == "--minimized")
            {
                shouldStartMinimized = true;
            }
        }

        ShowWindow(GetStartupWindow());
    }

    public static void ShowWindow(Window window)
    {
        if (window is MainWindow)
        {
            MappingProfile.ExtractDefaultIfNotExists();
            var gamePadService = ServiceContainer.Get<ISimulatedGamePadService>();

            window.Closed += static (_, _) => cleanupHandle?.Invoke();

            try
            {
                gamePadService.Initialize();
            }
            catch
            {
                window.Activate();

                var dialog = new ContentDialog
                {
                    Title = "Key2Joy",
                    Content = "Failed to initialize the virtual gamepad driver. Please ensure that the SCP Virtual Bus Driver is correctly installed.",
                    CloseButtonText = "OK",
                    XamlRoot = window.Content.XamlRoot
                };

                _ = dialog.ShowAsync();

                return;
            }
        }

        window.Activate();

        var oldWindow = CurrentWindow;
        CurrentWindow = window;
        oldWindow?.Close();
    }

    public static void ShowMainWindow() => ShowWindow(new MainWindow(shouldStartMinimized));

    private static Window GetStartupWindow()
    {
        if (ScpBusExtensions.IsDriverInstalled())
        {
            return new MainWindow(shouldStartMinimized);
        }

        return new SetupWindow();
    }

    private static bool OnRunAppCommand(AppCommand command)
    {
        if (CurrentWindow is IAcceptAppCommands window)
        {
            return window.RunAppCommand(command);
        }

        return false;
    }
}
