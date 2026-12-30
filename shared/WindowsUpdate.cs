using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// Linked into both the Windows game and the dedicated server.
internal sealed class WindowsUpdate
{
	private const string Repository = "mg-bledig/Three-D-Velocity";
	private const string Latest = "https://api.github.com/repos/" + Repository + "/releases/latest";
	private const string RestartKey = "TDV_UPDATE_RESTART";

	[DataContract]
	private sealed class Release
	{
		[DataMember(IsRequired = true)] public string tag_name;
		[DataMember(IsRequired = true)] public bool draft;
		[DataMember(IsRequired = true)] public bool prerelease;
		[DataMember(IsRequired = true)] public string published_at;
		[DataMember(IsRequired = true)] public Asset[] assets;
	}

	[DataContract]
	private sealed class Asset
	{
		[DataMember] public string name;
		[DataMember] public string state;
		[DataMember] public string browser_download_url;
		[DataMember] public long size;
		[DataMember] public string digest;
	}

	private readonly Asset asset;
	internal readonly string Number;

	private WindowsUpdate(string number, Asset asset)
	{
		Number = number;
		this.asset = asset;
	}

	private static HttpWebRequest Request(string url, int timeout)
	{
		var request = (HttpWebRequest)WebRequest.Create(url);
		request.UserAgent = "Three-D-Velocity/" + ReleaseVersion.Number;
		request.Timeout = request.ReadWriteTimeout = timeout;
		return request;
	}

	internal static WindowsUpdate LatestRelease()
	{
		try {
			return Check(Request(Latest, 4000));
		} catch (Exception e) {
			Trace.TraceWarning("Could not contact GitHub: " + e.Message);
			return null;
		}
	}

	internal static WindowsUpdate Check(HttpWebRequest request)
	{
		// The platform DNS lookup may take longer than the HTTP timeout.
		var check = Task.Run(() => {
			try {
				using (var response = (HttpWebResponse)request.GetResponse())
				using (var input = response.GetResponseStream())
				using (var json = new MemoryStream()) {
					if (response.StatusCode != HttpStatusCode.OK || response.ResponseUri != request.RequestUri)
						return null;
					byte[] buffer = new byte[8192];
					int read;
					while ((read = input.Read(buffer, 0, buffer.Length)) != 0) {
						if (json.Length + read > 1024 * 1024)
							return null;
						json.Write(buffer, 0, read);
					}
					json.Position = 0;
					return Parse(json);
				}
			} catch (Exception e) {
				Trace.TraceWarning("Windows release check skipped: " + e.Message);
				return null;
			}
		});
		if (check.Wait(5000))
			return check.Result;
		request.Abort();
		return null;
	}

	private static WindowsUpdate Parse(Stream json)
	{
		var release = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(json);
		DateTimeOffset published;
		if (release == null || release.draft || release.prerelease || release.assets == null
			|| !DateTimeOffset.TryParseExact(release.published_at, "yyyy-MM-dd'T'HH:mm:ssK",
				System.Globalization.CultureInfo.InvariantCulture,
				System.Globalization.DateTimeStyles.None, out published)
			|| !Regex.IsMatch(release.tag_name ?? "", @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z"))
			return null;
		string number = release.tag_name.Substring(1);
		var version = new Version(number);
		if (version.Major > 65534 || version.Minor > 65534 || version.Build > 65534
			|| version.ToString() != number || !ReleaseVersion.IsNewer(number))
			return null;

		string name = "Three-D-Velocity-" + release.tag_name + "-Windows.zip";
		string url = "https://github.com/" + Repository + "/releases/download/" + release.tag_name + "/" + name;
		Asset match = null;
		foreach (var item in release.assets) {
			if (item == null || item.name != name)
				continue;
			if (match != null || item.state != "uploaded" || item.browser_download_url != url
				|| item.size <= 0 || item.size > 1024L * 1024 * 1024
				|| !Regex.IsMatch(item.digest ?? "", @"\Asha256:[a-f0-9]{64}\z"))
				return null;
			match = item;
		}
		return match == null ? null : new WindowsUpdate(number, match);
	}

	internal void Start(string program, Action<int> progress)
	{
		string root = AppDomain.CurrentDomain.BaseDirectory;
		string work = Path.Combine(root, ".tdv-update-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(work);
		try {
			string zip = Path.Combine(work, "package.zip");
			Download(Request(asset.browser_download_url, 30000), zip, progress);
			// Run a copy so that the installed updater can itself be upgraded.
			string helper = Path.Combine(work, "Updater.exe");
			File.Copy(Path.Combine(root, "Updater.exe"), helper);
			var info = new ProcessStartInfo(helper, Process.GetCurrentProcess().Id + " " + program
				+ " " + Number + " " + asset.digest.Substring(7)) {
				WorkingDirectory = root, UseShellExecute = false
			};
			using (var process = Process.Start(info)) {
				if (process == null)
					throw new IOException("Unable to start the installer.");
			}
		} catch {
			try {
				File.Delete(Path.Combine(work, "Updater.exe"));
				File.Delete(Path.Combine(work, "package.zip"));
				Directory.Delete(work);
			} catch (Exception e) { Trace.TraceWarning(e.Message); }
			throw;
		}
	}

	internal void Download(HttpWebRequest request, string destination, Action<int> progress)
	{
		int last = -1;
		using (var deadline = new Timer(_ => request.Abort(), null, TimeSpan.FromMinutes(15), Timeout.InfiniteTimeSpan))
		using (var response = (HttpWebResponse)request.GetResponse())
		using (var stream = response.GetResponseStream())
		using (var file = new FileStream(destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
		using (var hash = SHA256.Create()) {
			if (response.StatusCode != HttpStatusCode.OK || response.ResponseUri.Scheme != request.RequestUri.Scheme)
				throw new InvalidDataException("Unexpected download response.");
			byte[] buffer = new byte[81920];
			int count;
			while ((count = stream.Read(buffer, 0, buffer.Length)) > 0) {
				if (file.Length + count > asset.size)
					throw new InvalidDataException("Update exceeds the published size.");
				file.Write(buffer, 0, count);
				int percent = (int)(100 * file.Length / asset.size);
				if (percent != last) {
					progress(percent);
					last = percent;
				}
			}
			file.Position = 0;
			string digest = BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
			if (file.Length != asset.size || "sha256:" + digest != asset.digest)
				throw new InvalidDataException("The download does not match the published release.");
		}
	}

	// Only the restarted process consumes this marker. Never repeat a failed offer on restart.
	internal static bool AfterRestart()
	{
		string token = Environment.GetEnvironmentVariable(RestartKey);
		Environment.SetEnvironmentVariable(RestartKey, null);
		Guid id;
		if (!Guid.TryParseExact(token, "N", out id))
			return false;
		string work = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".tdv-update-" + id.ToString("N"));
		ThreadPool.QueueUserWorkItem(_ => {
			for (int attempt = 0; attempt < 20; attempt++) {
				try {
					if ((File.GetAttributes(work) & FileAttributes.ReparsePoint) != 0)
						return;
					File.Delete(Path.Combine(work, "Updater.exe"));
					Directory.Delete(work);
					return;
				} catch (IOException) { Thread.Sleep(250); }
				catch (UnauthorizedAccessException) { return; }
			}
		});
		return true;
	}
}
