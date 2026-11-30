using CoreExtensions.IO;

using Endscript.Core;
using Endscript.Enums;
using Endscript.Profiles;

using System;
using System.IO;

namespace Binary
{
    /// <summary>
    /// Launcher and command line code that does not need a user interface, shared by the Windows program and the
    /// cross-platform command line one.
    /// </summary>
    internal static class Launcher
    {
        /// <summary>
        /// Usage of the command line mode.
        /// </summary>
        public const string Usage = "modder <launcher.end> <script.end>";

        /// <summary>
        /// Makes the game folder of a launcher absolute when it is given relative to the launcher.
        /// </summary>
        public static void FixDirectory(Launch launch, string filename)
        {
            string directory = Path.GetDirectoryName(filename);

            try
            {
                launch.Directory = PathX.Normalize(launch.Directory);

                if (Path.IsPathRooted(launch.Directory))
                {
                    return;
                }

                string maybePath = Path.GetFullPath(PathX.Combine(directory, launch.Directory));

                if (Directory.Exists(maybePath))
                {
                    launch.Directory = maybePath;
                }
            }
            catch { }
        }

        /// <summary>
        /// Loads a launcher, applies an endscript to it and saves: <see cref="Usage"/>.
        /// </summary>
        /// <param name="args">Command line arguments.</param>
        /// <param name="baseDirectory">Folder of the program, which has the mainkeys folder.</param>
        /// <returns>The exit code: a <see cref="CLI.Result"/>.</returns>
        public static int RunCommandLine(string[] args, string baseDirectory)
        {
            var usage = args[0].ToLowerInvariant() switch
            {
                "modder" => eUsage.Modder,
                "user" => eUsage.User,
                _ => throw new ArgumentException($"Invalid argument: {args[0]} - \"user\" or \"modder\" expected."),
            };

            if (args.Length < 2)
            {
                throw new ArgumentException("Expected argument missing: VERSN1 path missing");
            }

            if (args.Length < 3)
            {
                throw new ArgumentException("Expected argument missing: VERSN2 path missing");
            }

            if (!File.Exists("MainLog.txt")) { using var str = File.Create("MainLog.txt"); }
            if (!File.Exists("EndError.log")) { using var str = File.Create("EndError.log"); }
            SetDependencyPaths(baseDirectory);

            var cli = new CLI();

            var result = cli.LoadProfile(args[1]);
            if (result == CLI.Result.Cancelled) return (int)result;

            result = CLI.Worse(result, cli.ImportEndscript(args[2]));
            result = CLI.Worse(result, cli.Save());
            return (int)result;
        }

        public static void SetDependencyPaths(string thispath)
        {
            string mainkeys = Path.Combine(thispath, "mainkeys");
            string userdir = Path.Combine(thispath, "userkeys");
            string mainc = Path.Combine(mainkeys, "carbon.txt");
            string userc = Path.Combine(userdir, "carbon.txt");
            string mainmw = Path.Combine(mainkeys, "mostwanted.txt");
            string usermw = Path.Combine(userdir, "mostwanted.txt");
            string mainps = Path.Combine(mainkeys, "prostreet.txt");
            string userps = Path.Combine(userdir, "prostreet.txt");
            string mainuc = Path.Combine(mainkeys, "undercover.txt");
            string useruc = Path.Combine(userdir, "undercover.txt");
            string mainug1 = Path.Combine(mainkeys, "underground1.txt");
            string userug1 = Path.Combine(userdir, "underground1.txt");
            string mainug2 = Path.Combine(mainkeys, "underground2.txt");
            string userug2 = Path.Combine(userdir, "underground2.txt");
            string usercustattr = Path.Combine(userdir, "CustomAttributes.txt");

            // Optional vault (attrib) key lists, loaded only if present
            MostWantedProfile.AttribHashList = Path.Combine(mainkeys, "mostwanted_attrib.txt");
            CarbonProfile.AttribHashList = Path.Combine(mainkeys, "carbon_attrib.txt");
            ProstreetProfile.AttribHashList = Path.Combine(mainkeys, "prostreet_attrib.txt");
            UndercoverProfile.AttribHashList = Path.Combine(mainkeys, "undercover_attrib.txt");

            CarbonProfile.MainHashList = mainc;
            CarbonProfile.CustomHashList = userc;
            MostWantedProfile.MainHashList = mainmw;
            MostWantedProfile.CustomHashList = usermw;
            ProstreetProfile.MainHashList = mainps;
            ProstreetProfile.CustomHashList = userps;
            UndercoverProfile.MainHashList = mainuc;
            UndercoverProfile.CustomHashList = useruc;
            Underground1Profile.MainHashList = mainug1;
            Underground1Profile.CustomHashList = userug1;
            Underground2Profile.MainHashList = mainug2;
            Underground2Profile.CustomHashList = userug2;
            Nikki.Core.Map.CustomAttribFile = usercustattr;

            if (!Directory.Exists(userdir))
            {
                _ = Directory.CreateDirectory(userdir);
            }

            if (!File.Exists(userc)) { File.Create(userc).Dispose(); }
            if (!File.Exists(usermw)) { File.Create(usermw).Dispose(); }
            if (!File.Exists(userps)) { File.Create(userps).Dispose(); }
            if (!File.Exists(useruc)) { File.Create(useruc).Dispose(); }
            if (!File.Exists(userug1)) { File.Create(userug1).Dispose(); }
            if (!File.Exists(userug2)) { File.Create(userug2).Dispose(); }
            if (!File.Exists(usercustattr)) { File.Create(usercustattr).Dispose(); }
        }
    }
}
