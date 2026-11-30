using System;
using System.IO;
using System.Linq;

namespace CoreExtensions.IO
{
	/// <summary>
	/// Path helpers that give the paths of Windows games the same meaning on every system.
	/// <para>
	/// Launchers, endscripts and games name files with backslashes and do not care about letter case. On Windows
	/// these do nothing beyond <see cref="Path.Combine(string[])"/>. Elsewhere backslashes become directory
	/// separators, and each part of a path that does not exist as written is matched to an existing file or folder
	/// that differs only in case.
	/// </para>
	/// </summary>
	public static class PathX
	{
		private static readonly bool _isWindows = OperatingSystem.IsWindows();

		/// <summary>
		/// Turns backslashes into the directory separator of this system. Does nothing on Windows.
		/// </summary>
		/// <param name="path">Path to normalize; can be null.</param>
		/// <returns>Normalized path.</returns>
		public static string Normalize(string path)
		{
			if (_isWindows || String.IsNullOrEmpty(path)) return path;
			return path.Replace('\\', Path.DirectorySeparatorChar);
		}

		/// <summary>
		/// Combines paths like <see cref="Path.Combine(string[])"/>, then resolves the result like Windows would:
		/// see <see cref="PathX"/>.
		/// </summary>
		/// <param name="paths">Parts of the path.</param>
		/// <returns>Combined path.</returns>
		public static string Combine(params string[] paths)
		{
			if (_isWindows) return Path.Combine(paths);

			var normalized = new string[paths.Length];
			for (int i = 0; i < paths.Length; ++i) normalized[i] = Normalize(paths[i]);

			return Resolve(Path.Combine(normalized));
		}

		/// <summary>
		/// Finds the existing file or folder a path refers to when letter case is ignored. Parts that do not exist,
		/// or that match more than one entry, are kept as written. Does nothing on Windows.
		/// </summary>
		/// <param name="path">Path to resolve; can be null.</param>
		/// <returns>Resolved path.</returns>
		public static string Resolve(string path)
		{
			if (_isWindows || String.IsNullOrEmpty(path)) return path;

			path = Normalize(path);
			if (File.Exists(path) || Directory.Exists(path)) return path;

			var separator = Path.DirectorySeparatorChar;
			var root = Path.GetPathRoot(path) ?? String.Empty;
			var parts = path.Substring(root.Length).Split(separator, StringSplitOptions.RemoveEmptyEntries);

			var current = root;
			var ancestorsExist = true;

			foreach (var part in parts)
			{

				var next = current.Length == 0 ? part : Path.Combine(current, part);

				if (ancestorsExist && part != "." && part != ".." && !File.Exists(next) && !Directory.Exists(next))
				{

					var directory = current.Length == 0 ? "." : current;
					string[] matches;

					try
					{

						matches = Directory.EnumerateFileSystemEntries(directory)
							.Where(_ => String.Equals(Path.GetFileName(_), part, StringComparison.OrdinalIgnoreCase))
							.Take(2)
							.ToArray();

					}
					catch (Exception e) when (e is IOException or UnauthorizedAccessException)
					{

						matches = Array.Empty<string>();

					}

					if (matches.Length == 1) next = current.Length == 0 ? Path.GetFileName(matches[0]) : Path.Combine(current, Path.GetFileName(matches[0]));
					else ancestorsExist = false;

				}

				current = next;

			}

			if (path.EndsWith(separator) && !current.EndsWith(separator)) current += separator;

			return current;
		}
	}
}
