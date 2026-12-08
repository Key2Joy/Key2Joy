using System;
using System.Linq;
using System.Reflection;
using CommandLine;
using Key2Joy;
using Key2Joy.Contracts;
using Key2Joy.Interop;
using Key2Joy.Interop.Commands;
using Key2Joy.Util;

namespace Key2Joy.Cmd;

internal class Program
{
    private static int Main(string[] args)
    {
        // Initializing reads from and writes to this directory, crashing with a stack trace if it can't.
        if (!Output.CanWriteToAppDataDirectory(out var appDataDirectory, out var error))
        {
            Console.Error.WriteLine(Output.GetAppDataDirectoryNotWritableMessage(appDataDirectory, error));
            return 1;
        }

        Key2JoyManager.InitForClient();

        var types = LoadVerbs();

        Parser.Default.ParseArguments(args, types)
              .WithParsed(Run);

        return 0;
    }

    private static Type[] LoadVerbs() => Assembly.GetExecutingAssembly().GetTypes()
            .Where(t => t.GetCustomAttribute<VerbAttribute>() != null).ToArray();

    private static void Run(object obj)
    {
        if (obj is Options options)
        {
            options.Handle(
                new InteropClient(ServiceContainer.Get<ICommandRepository>())
            );
        }
        else
        {
            Console.WriteLine("Unknown command");
        }
    }
}
