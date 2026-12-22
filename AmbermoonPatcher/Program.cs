using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;

// Arguments: <downloaded package> <installation directory>
//
// Newer game versions extract the patcher of the new version from the downloaded package and start it
// (with admin rights only if the installation directory is not writable). So this patcher also updates the
// installed patcher. Game versions up to 1.17.1 start the installed patcher instead.

const int MaxWaitSeconds = 60;
bool windows = OperatingSystem.IsWindows();
string gameFileName = windows ? "Ambermoon.net.exe" : "Ambermoon.net";
string patcherFileName = windows ? "AmbermoonPatcher.exe" : "AmbermoonPatcher";
var pathComparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
StreamWriter? log = null;
string? logPath = null;
string installDirectory = "";

Console.WriteLine("*** Ambermoon.net Patcher ***");
Console.WriteLine();

if (args.Length < 2 || !File.Exists(args[0]) || !Directory.Exists(args[1]))
{
	Console.WriteLine("Usage: AmbermoonPatcher <downloaded package> <installation directory>");
	Console.WriteLine("The patcher is started by Ambermoon.net when a new version was downloaded.");
	WaitForKey();
	return 1;
}

string packagePath = Path.GetFullPath(args[0]);
installDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[1]));
OpenLog();
Log($"Package: {packagePath}");
Log($"Installation path: {installDirectory}");
Log("");
Log("Waiting for Ambermoon.net to close ...");

var waitTime = Stopwatch.StartNew();

while (IsGameRunning())
{
	if (waitTime.Elapsed.TotalSeconds >= MaxWaitSeconds)
	{
		Log("Unable to update Ambermoon.net as it is still running.");
		Log("Please close all instances of Ambermoon.net and try again.");
		WaitForKey();
		return 1;
	}

	Thread.Sleep(500);
}

Log("Extracting downloaded files ...");
DeleteLeftovers();

// First all files are extracted next to their targets (as .new files). Only if this worked for all of them,
// the files are replaced. This way a broken download or a full disk never leaves a broken installation.
List<(string Source, string Target)> files;

try
{
	files = ExtractPackage();
}
catch (Exception ex)
{
	DeleteLeftovers();
	return Fail("Unable to extract the downloaded files. Please download the update yourself.", ex);
}

var game = files.FirstOrDefault(file => string.Equals(Path.GetFileName(file.Target), gameFileName, pathComparison));

if (game.Target == null)
{
	DeleteLeftovers();
	return Fail("The downloaded package does not contain the game. Please report that to Pyrdacor (trobt@web.de).");
}

try
{
	ReplaceFile(game.Source, game.Target);
}
catch (Exception ex)
{
	DeleteLeftovers();
	return Fail("Unable to replace the game executable. Please download the update yourself.", ex);
}

// The other files (patcher, documentation, etc) are not essential.
foreach (var file in files)
{
	if (file.Target == game.Target)
		continue;

	try
	{
		ReplaceFile(file.Source, file.Target);
	}
	catch (Exception ex)
	{
		Log($"Unable to replace \"{file.Target}\": {ex.Message}");
		TryDelete(file.Source);
	}
}

TryDelete(packagePath);
Log("The update was installed.");
StartGame();
log?.Dispose();

return 0;

int Fail(string message, Exception? exception = null)
{
	Log(message);

	if (exception != null)
		Log(exception.ToString());

	if (logPath != null)
		Log($"Log file: {logPath}");

	WaitForKey();
	// The old game still works if it wasn't replaced.
	StartGame();
	log?.Dispose();

	return 1;
}

void WaitForKey()
{
	// without a console (e.g. started from a desktop file on Linux) this returns immediately
	Console.Write("Close with enter.");
	Console.ReadLine();
}

void OpenLog()
{
	// next to the game so it is easy to find, also on Linux without a visible console
	foreach (var directory in new[] { installDirectory, Path.GetTempPath() })
	{
		try
		{
			string path = Path.Combine(directory, "AmbermoonPatcher.log");
			log = new StreamWriter(path, false) { AutoFlush = true };
			logPath = path;
			return;
		}
		catch
		{
			// try the next directory
		}
	}
}

void Log(string message)
{
	Console.WriteLine(message);

	try
	{
		log?.WriteLine(message);
	}
	catch
	{
		// the console output is enough
	}
}

bool IsGameRunning()
{
	foreach (var process in Process.GetProcessesByName("Ambermoon.net"))
	{
		using (process)
		{
			try
			{
				// instances from other directories don't block the update
				string? path = process.MainModule?.FileName;

				if (path == null || string.Equals(Path.GetDirectoryName(path), installDirectory, pathComparison))
					return true;
			}
			catch
			{
				return true; // unknown path (e.g. no access), so it might be the game
			}
		}
	}

	return false;
}

List<(string Source, string Target)> ExtractPackage()
{
	var extractedFiles = new List<(string Source, string Target)>();

	try
	{
		using var stream = File.OpenRead(packagePath);

		if (packagePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
		{
			using var zip = new ZipArchive(stream);

			foreach (var entry in zip.Entries)
			{
				if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
					continue; // directory

				string? target = GetTargetPath(entry.FullName);

				if (target == null)
					continue;

				string source = target + ".new";
				Directory.CreateDirectory(Path.GetDirectoryName(target)!);
				entry.ExtractToFile(source, true);
				extractedFiles.Add((source, target));
			}
		}
		else
		{
			using var gzip = new GZipStream(stream, CompressionMode.Decompress);
			using var tar = new TarReader(gzip);
			TarEntry? entry;

			while ((entry = tar.GetNextEntry()) != null)
			{
				if (entry.EntryType != TarEntryType.RegularFile && entry.EntryType != TarEntryType.V7RegularFile)
					continue;

				string? target = GetTargetPath(entry.Name);

				if (target == null)
					continue;

				string source = target + ".new";
				Directory.CreateDirectory(Path.GetDirectoryName(target)!);
				entry.ExtractToFile(source, true);
				extractedFiles.Add((source, target));
			}
		}
	}
	catch
	{
		foreach (var file in extractedFiles)
			TryDelete(file.Source);

		throw;
	}

	return extractedFiles;
}

string? GetTargetPath(string entryName)
{
	string name = entryName.Replace('\\', '/');

	while (name.StartsWith("./"))
		name = name[2..];

	if (OperatingSystem.IsMacOS())
	{
		// only the executable inside the app bundle is replaced
		return Path.GetFileName(name) == gameFileName ? Path.Combine(installDirectory, gameFileName) : null;
	}

	// the icons are only used by the Linux install script
	if (name.Length == 0 || name.StartsWith("icons/"))
		return null;

	string target = Path.GetFullPath(Path.Combine(installDirectory, name));

	// entries must not leave the installation directory
	if (!target.StartsWith(installDirectory + Path.DirectorySeparatorChar, pathComparison))
		return null;

	return target;
}

void ReplaceFile(string source, string target)
{
	try
	{
		File.Move(source, target, true);
	}
	catch (Exception ex) when (windows && File.Exists(target) && ex is IOException or UnauthorizedAccessException)
	{
		// A running executable (e.g. this patcher if it was started from the installation directory)
		// can't be overwritten on Windows but it can be renamed. The .old file is deleted next time.
		File.Move(target, target + ".old", true);
		File.Move(source, target);
	}

	if (!windows)
	{
		string fileName = Path.GetFileName(target);

		// The packages might be created on Windows, so the executables might lack the executable flag.
		if (fileName == gameFileName || fileName == patcherFileName || fileName.EndsWith(".sh"))
			File.SetUnixFileMode(target, File.GetUnixFileMode(target) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
	}
}

void DeleteLeftovers()
{
	try
	{
		foreach (var file in Directory.EnumerateFiles(installDirectory, "*.new", SearchOption.AllDirectories))
			TryDelete(file);

		foreach (var file in Directory.EnumerateFiles(installDirectory, "*.old", SearchOption.TopDirectoryOnly))
			TryDelete(file);
	}
	catch
	{
		// not important
	}
}

static void TryDelete(string path)
{
	try
	{
		File.Delete(path);
	}
	catch
	{
		// not important
	}
}

void StartGame()
{
	string gamePath = Path.Combine(installDirectory, gameFileName);

	if (!File.Exists(gamePath))
		return;

	Log("Starting the game ...");

	if (windows && Environment.IsPrivilegedProcess)
	{
		// The patcher runs with admin rights but the game should not. The explorer starts it as the logged in user.
		try
		{
			Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { gamePath }, UseShellExecute = false });
			return;
		}
		catch (Exception ex)
		{
			Log($"Unable to start the game by the explorer: {ex.Message}");
		}
	}

	try
	{
		Process.Start(new ProcessStartInfo(gamePath) { WorkingDirectory = installDirectory, UseShellExecute = false });
	}
	catch (Exception ex)
	{
		Log($"Failed to start Ambermoon.net. Please do so yourself. ({ex.Message})");
	}
}
