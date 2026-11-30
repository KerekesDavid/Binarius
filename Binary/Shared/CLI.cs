using CoreExtensions.Management;

using Endscript.Commands;
using Endscript.Core;
using Endscript.Enums;
using Endscript.Profiles;

using Nikki.Core;

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Binary
{
    public class CLI
    {
        /// <summary>
        /// Outcome of a step, which is also the exit code of the command line mode.
        /// </summary>
        public enum Result
        {
            Success = 0, // maybe with warnings
            Failed = 3, // commands failed, the endscript could not be read, or files could not be loaded or saved
            Cancelled = 4, // the user answered no to a question
        }

        /// <summary>
        /// The result that matters more: failing over cancelling over success.
        /// </summary>
        public static Result Worse(Result a, Result b) =>
            a == Result.Failed || b == Result.Failed ? Result.Failed
            : a == Result.Cancelled || b == Result.Cancelled ? Result.Cancelled
            : Result.Success;

        BaseProfile m_profile;

        public CLI()
        {
        }

        void PrintExceptions(string[] exceptions, string kind = "Exception")
        {
            string print = "";

            foreach (string exception in exceptions)
            {

                print += $"{kind}: {exception}\n";

            }

            Console.WriteLine(print);
        }

        public Result LoadProfile(string path)
        {
            Launch.Deserialize(path, out var launch);
            launch.ThisDir = Path.GetDirectoryName(path);

            Launcher.FixDirectory(launch, path);

            if (launch.UsageID != eUsage.Modder)
            {

                throw new Exception($"Usage type of the endscript is stated to be {launch.Usage}, while should be Modder");

            }

            if (launch.GameID == GameINT.None)
            {

                throw new Exception($"Invalid stated game type named {launch.Game}");

            }

            if (!Directory.Exists(launch.Directory))
            {

                throw new DirectoryNotFoundException($"Directory named {launch.Directory} does not exist");

            }

            if (!SaveLocation.ResolveInConsole(launch, path)) return Result.Cancelled;

            if (SaveRedirect.Read(path) != path) // an edited copy of the launcher is in the folder saved to
            {

                Launch.Deserialize(path, out launch);
                launch.ThisDir = Path.GetDirectoryName(path);
                Launcher.FixDirectory(launch, path);

            }

            this.m_profile = BaseProfile.NewProfile(launch.GameID, launch.Directory);

            var watch = new Stopwatch();
            watch.Start();

            string[] exceptions = this.m_profile.Load(launch);

            watch.Stop();

            this.PrintExceptions(exceptions);
            Console.WriteLine($"Completed in {watch.Elapsed.TotalSeconds} seconds");
            return exceptions.Length == 0 ? Result.Success : Result.Failed;
        }

        public Result ImportEndscript(string path)
        {
            var parser = new EndScriptParser(path)
            {
                VersionMismatchHandler = message =>
                {
                    Console.WriteLine(message);
                    Console.WriteLine("Do you want to continue anyway? [yes, no]: ");
                    var answer = Console.ReadLine();
                    return String.Equals(answer?.Trim(), "yes", StringComparison.OrdinalIgnoreCase) ||
                           String.Equals(answer?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
                },
            };

            BaseCommand[] commands;

            try
            {

                commands = parser.Read();

            }
            catch (Endscript.Exceptions.EndscriptCancelledException ex)
            {

                Console.WriteLine(ex.Message);
                return Result.Cancelled;

            }
            catch (Exception ex)
            {

                string error = $"Error has occured -> File: {parser.CurrentFile}, Line: {parser.CurrentIndex}" +
                    Environment.NewLine + $"Command: [{parser.CurrentLine}]" + Environment.NewLine +
                    $"Error: {ex.GetLowestMessage()}";

                Console.WriteLine(error);
                return Result.Failed;

            }

            var manager = new EndScriptManager(this.m_profile, commands, path);

            try
            {

                manager.CommandChase();

                while (!manager.ProcessScript())
                {

                    var command = manager.CurrentCommand;

                    if (command is InfoboxCommand infobox)
                    {

                        Console.WriteLine(infobox.Description);

                    }
                    else if (command is CheckboxCommand checkbox)
                    {

                        Console.WriteLine(checkbox.Description);
                        Console.WriteLine("Select one [yes, no]: ");
                        string result = Console.ReadLine();

                        checkbox.Choice = GetCheckboxOptionChosen(result);

                    }
                    else if (command is ComboboxCommand combobox)
                    {

                        Console.WriteLine(combobox.Description);
                        Console.WriteLine($"Select one [{GetInlinedOptions(combobox)}]: ");
                        string result = Console.ReadLine();

                        combobox.Choice = GetComboboxOptionChosen(combobox, result);

                    }

                }

            }
            catch (Exception ex)
            {

                Console.WriteLine("Error: " + ex.GetLowestMessage());
                return Result.Failed;

            }

            string script = Path.GetFileName(path);

            if (manager.Errors.Any())
            {

                Utils.WriteErrorsToLog(manager.Errors, path);

                foreach (var error in manager.Errors)
                {

                    foreach (string line in Utils.GetErrorLines(error)) Console.Error.WriteLine(line);

                }

                Console.WriteLine($"Script {script} has been applied, however, {Utils.DescribeErrors(manager.Errors)}" +
                    $". Check EndError.log for more information.");

            }
            else
            {

                Console.WriteLine($"Script {script} has been successfully applied.");

            }

            return manager.Errors.Any(_ => !_.IsWarning) ? Result.Failed : Result.Success;

            string GetInlinedOptions(ComboboxCommand command)
            {
                string result = String.Empty;

                for (int i = 0; i < command.Options.Length - 1; ++i)
                {

                    result += command.Options[i].Name + ", ";

                }

                return result + command.Options[^1].Name;
            }

            int GetCheckboxOptionChosen(string strOption)
            {
                return String.Compare(strOption, "YES", StringComparison.OrdinalIgnoreCase) == 0
                    ? 1
                    : String.Compare(strOption, "NO", StringComparison.OrdinalIgnoreCase) == 0
                    ? 0
                    : throw new Exception("Argument passed is invalid, terminating execution...");
            }

            int GetComboboxOptionChosen(ComboboxCommand command, string strOption)
            {
                for (int i = 0; i < command.Options.Length; ++i)
                {

                    if (String.Compare(strOption, command.Options[i].Name, StringComparison.OrdinalIgnoreCase) == 0)
                    {

                        return i;

                    }

                }

                throw new Exception("Argument passed is invalid, terminating execution...");
            }
        }

        public Result Save()
        {
            Console.WriteLine("Saving... Please wait...");

            var watch = new Stopwatch();
            watch.Start();

            string[] exceptions = this.m_profile.Save();

            watch.Stop();

            this.PrintExceptions(exceptions, this.m_profile.LastSaveSucceeded ? "Warning" : "Exception");
            if (this.m_profile.LastSaveSucceeded && SaveRedirect.Active) Console.WriteLine(SaveLocation.GetSavedText());
            Console.WriteLine($"Completed in {watch.Elapsed.TotalSeconds} seconds");
            return this.m_profile.LastSaveSucceeded ? Result.Success : Result.Failed;
        }
    }
}
