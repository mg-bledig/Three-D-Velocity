using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Updater
{
	internal static class Program
	{
		private static readonly string[] Products = {
			"tdv.exe", "TDVServer.exe", "Updater.exe", "BPCSharedComponent.dll"
		};

		private static readonly string[] Required = {
			"tdv.exe.config", "TDVServer.exe.config", "Updater.exe.config", "BPCSharedComponent.dll.config",
			"nvdaControllerClient32.dll", "nvdaControllerClient64.dll", "NVorbis.dll", "SharpDX.dll",
			"SharpDX.DirectInput.dll", "SharpDX.Mathematics.dll", "SharpDX.XAudio2.dll",
			"LICENSE", "changelog.md", "docs/documentation.htm", "s/menumove.wav", "s/tdvl.ogg",
			"s/n/mainmenu_1.wav", "s/n/save_failed.wav", "s/alarm3.wav", "tracks/track1.trk", "maps/map1.tdv"
		};

		private static int Main(string[] args)
		{
			var work = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
			int pid;
			Guid token;
			if (args.Length != 4 || !int.TryParse(args[0], out pid) || pid <= 0
				|| (args[1] != "tdv.exe" && args[1] != "TDVServer.exe")
				|| !ReleaseVersion.IsNewer(args[2]) || !Regex.IsMatch(args[3], @"\A[a-f0-9]{64}\z")
				|| !work.Name.StartsWith(".tdv-update-", StringComparison.Ordinal)
				|| !Guid.TryParseExact(work.Name.Substring(".tdv-update-".Length), "N", out token)
				|| work.Parent == null || (work.Attributes & FileAttributes.ReparsePoint) != 0) {
				Console.Error.WriteLine("Start an update from Three-D Velocity or its dedicated server.");
				return 1;
			}

			string root = work.Parent.FullName;
			string program = Path.Combine(root, args[1]);
			try {
				using (var parent = Process.GetProcessById(pid)) {
					if (!parent.WaitForExit(15000)) {
						Console.Error.WriteLine("The application is still running. No files were changed.");
						return 1;
					}
				}
			} catch (ArgumentException) { /* Parent already exited. */ }

			Action restart = () => {
				var info = new ProcessStartInfo(program) { WorkingDirectory = root, UseShellExecute = false };
				info.EnvironmentVariables["TDV_UPDATE_RESTART"] = token.ToString("N");
				using (var child = Process.Start(info)) {
					if (child == null)
						throw new IOException("Could not restart " + args[1]);
				}
			};

			try {
				// The client and server share the same installation. Only one may replace it.
				using (new FileStream(Path.Combine(root, ".tdv-update.lock"), FileMode.CreateNew,
					FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
					Install(root, work.FullName, args[2], args[3], restart);
				return 0;
			} catch (Exception e) {
				Console.Error.WriteLine("Update failed: " + e.Message);
				if (e is AggregateException) {
					Console.Error.WriteLine("Recovery files retained in " + work.FullName);
					return 2;
				}
				try { restart(); }
				catch (Exception failure) { Console.Error.WriteLine(failure.Message); }
				return 1;
			}
		}

		private static bool Allowed(string name)
		{
			if (Array.IndexOf(Products, name) >= 0 || Array.IndexOf(Required, name) >= 0)
				return true;
			// Only game assets, never a profile, server settings, arbitrary binaries or nested archives.
			return Regex.IsMatch(name, @"\A(s/(?:[\w -]+/)*[\w .'-]+\.(wav|ogg)|tracks/[\w -]+\.trk|maps/[\w -]+\.tdv)\z");
		}

		private static List<string> Stage(string zip, string folder, string number, string digest)
		{
			var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			long expanded = 0;
			byte[] buffer = new byte[81920];
			using (var source = File.OpenRead(zip))
			using (var sha = SHA256.Create()) {
				if (BitConverter.ToString(sha.ComputeHash(source)).Replace("-", "").ToLowerInvariant() != digest)
					throw new InvalidDataException("The downloaded package changed.");
				source.Position = 0;
				using (var archive = new ZipArchive(source, ZipArchiveMode.Read)) {
					foreach (var entry in archive.Entries) {
						string name = entry.FullName;
						if (!Allowed(name) || !files.Add(name) || entry.Length <= 0
							|| entry.Length > 2147483648L - expanded || files.Count > 10000)
							throw new InvalidDataException("Unexpected ZIP entry: " + name);
						expanded += entry.Length;
						string path = Path.Combine(folder, name);
						Directory.CreateDirectory(Path.GetDirectoryName(path));
						using (var input = entry.Open())
						using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) {
							int read;
							while ((read = input.Read(buffer, 0, buffer.Length)) != 0) {
								if (output.Position + read > entry.Length)
									throw new InvalidDataException("Oversized file: " + name);
								output.Write(buffer, 0, read);
							}
							if (output.Position != entry.Length)
								throw new InvalidDataException("Incomplete file: " + name);
						}
					}
				}
			}
			foreach (string name in Required)
				if (!files.Contains(name))
					throw new InvalidDataException("Missing file: " + name);
			foreach (string name in Products) {
				if (!files.Contains(name))
					throw new InvalidDataException("Missing release binary: " + name);
				var assembly = AssemblyName.GetAssemblyName(Path.Combine(folder, name));
				if (assembly.Name != Path.GetFileNameWithoutExtension(name) || assembly.Version != new Version(number + ".0"))
					throw new InvalidDataException("Wrong or missing release binary: " + name);
			}
			return new List<string>(files);
		}

		internal static void Install(string root, string work, string number, string digest, Action restart)
		{
			string zip = Path.Combine(work, "package.zip");
			string staged = Path.Combine(work, "staged");
			string backup = Path.Combine(work, "backup");
			var undo = new Stack<Action>();
			bool keepBackup = false;
			try {
				var files = Stage(zip, staged, number, digest);
				if (AssemblyName.GetAssemblyName(Path.Combine(root, "tdv.exe")).Version >= new Version(number + ".0"))
					throw new InvalidDataException("The installed game is already up to date.");
				foreach (string name in files) {
					string target = Path.Combine(root, name);
					string saved = Path.Combine(backup, name);
					string next = Path.Combine(staged, name);
					string parent = root;
					foreach (string component in name.Split('/')) {
						parent = Path.Combine(parent, component);
						if ((Directory.Exists(parent) || File.Exists(parent))
							&& (File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
							throw new IOException("Cannot update a linked path: " + name);
					}
					Directory.CreateDirectory(Path.GetDirectoryName(target));
					if (File.Exists(target)) {
						Directory.CreateDirectory(Path.GetDirectoryName(saved));
						File.Replace(next, target, saved);
						undo.Push(() => File.Replace(saved, target, null));
					} else {
						File.Move(next, target);
						undo.Push(() => File.Delete(target));
					}
				}
				restart();
			} catch (Exception failure) {
				var errors = new List<Exception> { failure };
				while (undo.Count > 0) {
					try { undo.Pop()(); }
					catch (Exception e) { errors.Add(e); }
				}
				if (errors.Count > 1) {
					keepBackup = true;
					throw new AggregateException("Could not restore every previous file.", errors);
				}
				throw;
			} finally {
				// Never treat a failed temporary-file cleanup as a failed launch.
				try {
					File.Delete(zip);
					if (Directory.Exists(staged)) Directory.Delete(staged, true);
					if (!keepBackup && Directory.Exists(backup)) Directory.Delete(backup, true);
				} catch (Exception e) { Console.Error.WriteLine(e.Message); }
			}
		}
	}
}
