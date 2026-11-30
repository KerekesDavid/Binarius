using CoreExtensions.IO;
using CoreExtensions.Management;

using Endscript.Core;

using System;
using System.Globalization;
using System.Reflection;
using System.Threading;

namespace Binary
{
    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length != 3 || !String.Equals(args[0], "modder", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"Usage: Binarius.Cli {Launcher.Usage}");
                Console.Error.WriteLine("Loads the launcher, applies the endscript to it and saves the game files.");
                return 2;
            }

            var culture = CultureInfo.CreateSpecificCulture("en-US");
            Thread.CurrentThread.CurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;

            Endscript.Version.Value = Assembly.GetExecutingAssembly().GetName().Version;
            SynchronizedDatabase.Watermark = "Binarius | Automated";

            try
            {
                Utils.ApplySaveSettings();
                Launcher.RunCommandLine(args, AppContext.BaseDirectory);
                return 0;
            }
            catch (Exception e)
            {
                using (var logger = new Logger("MainLog.txt", "Binarius : Unknown Exception", true))
                {
                    logger.WriteException(e);
                }

                Console.Error.WriteLine($"Error: {e.GetLowestMessage()}");
                return 1;
            }
        }
    }
}
