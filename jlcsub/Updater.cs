using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class JlcSubSxr
{
    const string ReleasesApi =
        "https://api.github.com/repos/XingChen99999/cnc-order-helper/releases?per_page=100";
    const string AssetPrefix = "JLCSub-Core-v";
    const long MaxAssetBytes = 100L * 1024L * 1024L;

    sealed class ReleaseAsset
    {
        public Version Version;
        public string VersionText;
        public string Url;
        public string Sha256;
    }

    [STAThread]
    static int Main(string[] args)
    {
        string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        Version installed = GetNewestLocalVersion(folder);

        if (args.Any(a => string.Equals(a, "--check-updates-only",
            StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                ReleaseAsset latest = GetLatestRelease();
                MessageBox.Show(latest.Version > installed
                        ? "Update available: SXR " + latest.VersionText
                        : "JLCSub SXR is up to date: " + installed,
                    "JLCSub SXR", MessageBoxButtons.OK,
                    latest.Version > installed ? MessageBoxIcon.Information : MessageBoxIcon.None);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "JLCSub SXR update check",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }

        try
        {
            ReleaseAsset latest = GetLatestRelease();
            if (latest.Version > installed)
            {
                string downloaded = DownloadAndVerify(folder, latest);
                installed = latest.Version;
                Log("Updated application payload to SXR " + latest.VersionText + ".");
            }
        }
        catch (Exception ex)
        {
            Log("Update check failed; using installed copy. " + ex.Message);
        }

        string app = GetPayloadPath(folder, installed);
        if (!File.Exists(app))
        {
            MessageBox.Show(
                "The JLCSub SXR application file is missing:\r\n" + app +
                "\r\n\r\nReinstall it from the JLCSub SXR GitHub Release package.",
                "JLCSub SXR", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }

        try
        {
            var start = new ProcessStartInfo
            {
                FileName = app,
                WorkingDirectory = folder,
                UseShellExecute = true,
                Arguments = JoinArguments(args.Where(a => !string.Equals(
                    a, "--check-updates-only", StringComparison.OrdinalIgnoreCase)))
            };
            Process.Start(start);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "JLCSub SXR could not start:\r\n" + ex.Message,
                "JLCSub SXR", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 3;
        }
    }

    static ReleaseAsset GetLatestRelease()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var request = (HttpWebRequest)WebRequest.Create(ReleasesApi);
        request.Method = "GET";
        request.Accept = "application/vnd.github+json";
        request.UserAgent = "JLCSub-SXR-Updater";
        request.Timeout = 15000;
        request.ReadWriteTimeout = 15000;

        string json;
        using (var response = (HttpWebResponse)request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream()))
            json = reader.ReadToEnd();

        var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        var releases = serializer.DeserializeObject(json) as ArrayList;
        if (releases == null)
            throw new InvalidDataException("GitHub returned an invalid release list.");

        ReleaseAsset best = null;
        foreach (object item in releases)
        {
            var release = item as Dictionary<string, object>;
            if (release == null || IsTrue(release, "draft") || IsTrue(release, "prerelease"))
                continue;

            string tag = GetString(release, "tag_name");
            if (!tag.StartsWith("sxr-v", StringComparison.OrdinalIgnoreCase))
                continue;

            Version version;
            string versionText = tag.Substring(5);
            if (!Version.TryParse(versionText, out version))
                continue;

            var assets = release.ContainsKey("assets") ? release["assets"] as ArrayList : null;
            if (assets == null)
                continue;

            string expectedName = AssetPrefix + versionText + ".exe";
            foreach (object assetItem in assets)
            {
                var asset = assetItem as Dictionary<string, object>;
                if (asset == null || !string.Equals(GetString(asset, "name"),
                    expectedName, StringComparison.OrdinalIgnoreCase))
                    continue;

                string digest = GetString(asset, "digest");
                if (!digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(
                        "The GitHub Release asset has no SHA-256 digest.");

                string url = GetString(asset, "browser_download_url");
                if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The GitHub Release download URL is invalid.");

                var candidate = new ReleaseAsset
                {
                    Version = version,
                    VersionText = versionText,
                    Url = url,
                    Sha256 = digest.Substring("sha256:".Length)
                };
                if (best == null || candidate.Version > best.Version)
                    best = candidate;
            }
        }

        if (best == null)
            throw new InvalidOperationException("No published JLCSub SXR Release was found.");
        return best;
    }

    static string DownloadAndVerify(string folder, ReleaseAsset release)
    {
        var request = (HttpWebRequest)WebRequest.Create(release.Url);
        request.Method = "GET";
        request.UserAgent = "JLCSub-SXR-Updater";
        request.Timeout = 30000;
        request.ReadWriteTimeout = 30000;

        byte[] bytes;
        using (var response = (HttpWebResponse)request.GetResponse())
        using (var input = response.GetResponseStream())
        using (var output = new MemoryStream())
        {
            byte[] buffer = new byte[81920];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > MaxAssetBytes)
                    throw new InvalidDataException("The update file is larger than expected.");
                output.Write(buffer, 0, read);
            }
            bytes = output.ToArray();
        }

        using (var sha = SHA256.Create())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(bytes))
                .Replace("-", "").ToLowerInvariant();
            if (!string.Equals(actual, release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The update file failed its SHA-256 check.");
        }

        string destination = GetPayloadPath(folder, release.Version);
        string temporary = destination + ".download";
        File.WriteAllBytes(temporary, bytes);
        if (File.Exists(destination))
            File.Delete(temporary);
        else
            File.Move(temporary, destination);
        return destination;
    }

    static Version GetNewestLocalVersion(string folder)
    {
        Version newest = new Version(0, 0, 0);
        foreach (string path in Directory.GetFiles(folder, AssetPrefix + "*.exe"))
        {
            string name = Path.GetFileName(path);
            string text = name.Substring(AssetPrefix.Length, name.Length - AssetPrefix.Length - 4);
            Version parsed;
            if (Version.TryParse(text, out parsed) && parsed > newest)
                newest = parsed;
        }
        return newest;
    }

    static string GetPayloadPath(string folder, Version version)
    {
        return Path.Combine(folder, AssetPrefix + version.ToString(3) + ".exe");
    }

    static bool IsTrue(Dictionary<string, object> value, string key)
    {
        return value.ContainsKey(key) && value[key] is bool && (bool)value[key];
    }

    static string GetString(Dictionary<string, object> value, string key)
    {
        return value.ContainsKey(key) ? Convert.ToString(value[key], CultureInfo.InvariantCulture) : "";
    }

    static string JoinArguments(IEnumerable<string> args)
    {
        return string.Join(" ", args.Select(QuoteArgument).ToArray());
    }

    static string QuoteArgument(string value)
    {
        if (value.Length == 0) return "\"\"";
        if (!value.Any(char.IsWhiteSpace) && !value.Contains("\"")) return value;
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char ch in value)
        {
            if (ch == '\\')
            {
                slashes++;
                continue;
            }
            if (ch == '"')
            {
                result.Append('\\', slashes * 2 + 1).Append('"');
                slashes = 0;
                continue;
            }
            result.Append('\\', slashes).Append(ch);
            slashes = 0;
        }
        result.Append('\\', slashes * 2).Append('"');
        return result.ToString();
    }

    static void Log(string message)
    {
        try
        {
            string folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "JLCSub", "SXR");
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "updater.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
                " " + message + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
    }
}
