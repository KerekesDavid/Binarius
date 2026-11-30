using Binary.Properties;

using CoreExtensions.IO;

using Endscript.Core;
using Endscript.Enums;
using Endscript.Helpers;

using System;
using System.Collections.Generic;

namespace Binary
{
    /// <summary>
    /// The part of <see cref="Utils"/> that does not need a user interface.
    /// </summary>
    internal static partial class Utils
    {
        /// <summary>
        /// Passes the temporary file saving settings on to Endscript, which does the saving.
        /// </summary>
        public static void ApplySaveSettings()
        {
            SafeSave.Enabled = Configurations.Default.SafeSave;
            SafeSave.KeepFiles = Configurations.Default.KeepTempFiles;
            SafeSave.CustomDirectory = Configurations.Default.TempCustomPath;
            SafeSave.Location = Enum.TryParse(Configurations.Default.TempLocation, out eTempLocation location)
                ? location
                : eTempLocation.Game;
        }

        public static void WriteErrorsToLog(IEnumerable<EndError> errors, string filename)
        {
            using var logger = new Logger("EndError.log", $"Endscript : {filename}", true);

            foreach (var error in errors)
            {

                foreach (string line in GetErrorLines(error)) logger.WriteLine(line);

            }

        }

        /// <summary>
        /// Lines that describe an endscript error or warning, as written to EndError.log.
        /// </summary>
        public static string[] GetErrorLines(EndError error) => new[]
        {
            $"File: {error.Filename}, Line: {error.Index}",
            $"Command: [{error.Line}]",
            error.IsWarning ? error.Error : $"Error: {error.Error}",
            String.Empty,
        };

        // "2 errors and 12 warnings have been detected"
        public static string DescribeErrors(IEnumerable<EndError> errors)
        {
            int failed = 0, warned = 0;

            foreach (var error in errors)
            {

                if (error.IsWarning) ++warned;
                else ++failed;

            }

            var parts = new List<string>();

            if (failed > 0) parts.Add($"{failed} error{(failed == 1 ? "" : "s")}");
            if (warned > 0) parts.Add($"{warned} warning{(warned == 1 ? "" : "s")}");

            return $"{String.Join(" and ", parts)} {(failed + warned == 1 ? "has" : "have")} been detected";
        }
    }
}
