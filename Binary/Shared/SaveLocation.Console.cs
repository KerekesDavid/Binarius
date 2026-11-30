using Endscript.Core;

using System;
using System.IO;

namespace Binary
{
    /// <summary>
    /// The part of <see cref="SaveLocation"/> that does not need a user interface.
    /// </summary>
    internal static partial class SaveLocation
    {
        /// <summary>
        /// Argument that opens a launcher in the editor: --editor [launcher]
        /// </summary>
        public const string EditorArgument = "--editor";

        /// <summary>
        /// Argument that installs a launcher: --install [launcher] [game folder]
        /// </summary>
        public const string InstallArgument = "--install";

        // This, StartProcess and IsElevated are the only things here that reach outside of Binarius
        internal static Func<string> GetDesktop { get; set; } = () =>
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

            // Linux desktops without a Desktop folder
            return String.IsNullOrEmpty(desktop) || !Directory.Exists(desktop)
                ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                : desktop;
        };

        /// <summary>
        /// The same question in the console.
        /// </summary>
        /// <returns>False if cancelled.</returns>
        public static bool ResolveInConsole(Launch launch, string launcher)
        {
            var denied = SaveRedirect.FindDenied(launch.Directory, launch.Files);

            if (denied is null)
            {
                SaveRedirect.Stop();
                return true;
            }

            var output = SaveRedirect.FindFolder(GetDesktop(), launcher, launch.Directory, out var reused);

            Console.WriteLine(GetReason(denied));
            Console.WriteLine(GetDesktopText(output, reused));
            Console.WriteLine(OperatingSystem.IsWindows()
                ? "To save to the game folder, answer no and run Binarius as administrator."
                : "To save to the game folder, answer no and run Binarius as a user that can write to it.");
            Console.WriteLine("Save to Desktop? [yes, no]: ");

            var answer = Console.ReadLine()?.Trim();

            if (!String.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(answer, "y", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Cancelled, nothing was changed.");
                return false;
            }

            SaveRedirect.Start(launch.Directory, output, launcher);
            return true;
        }

        /// <summary>
        /// Tells where the files were saved and what to do with them.
        /// </summary>
        public static string GetSavedText()
        {
            return $"The files are saved to {SaveRedirect.Output}, the game folder was not changed." +
                Environment.NewLine + Environment.NewLine +
                $"To apply them, follow the steps in {SaveRedirect.InfoName} in that folder.";
        }

        private static string GetReason(string denied) =>
            $"Binarius does not have permission to write to {denied}, so it cannot save to the game folder.";

        private static string GetDesktopText(string output, bool reused)
        {
            var text = $"Save to Desktop: saves to {output} instead and leaves the game folder as it is.";

            if (reused) text += " That folder has files saved earlier for this game, which are used instead of the ones in the game folder.";

            return text;
        }
    }
}
