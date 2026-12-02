// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace WindowGrid
{
    internal sealed class ReleaseInfo
    {
        internal readonly Version Version;
        internal readonly int Size;
        internal readonly string Sha256;

        internal ReleaseInfo(Version version, int size, string sha256)
        {
            Version = version;
            Size = size;
            Sha256 = sha256;
        }
    }

    internal static class PortableUpdateService
    {
        private const string Endpoint = "https://updates.watel.cloud/v1/apps/glidezones/update/";
        private const string ProductId = "glidezones";
        private const string PackageName = "GlideZones-Portable.zip";
        private const string ExecutableName = "GlideZones-Portable.exe";
        private const int PackageLimit = 16 * 1024 * 1024;
        private const int JsonLimit = 32 * 1024;

        internal static ReleaseInfo Check()
        {
            return ParseManifest(RequestJson("latest", false));
        }

        private static ReleaseInfo ParseManifest(Dictionary<string, object> manifest)
        {
            Version version;
            var asset = Field(manifest, "asset") as Dictionary<string, object>;
            string sha = Field(asset, "sha256") as string;
            int size = Integer(asset, "size");
            string versionText = Field(manifest, "latestVersion") as string;
            if (!Equals(Field(manifest, "status"), "ok") ||
                Integer(manifest, "schemaVersion") != 1 ||
                !Equals(Field(manifest, "productId"), ProductId) ||
                !Equals(Field(manifest, "channel"), "free") ||
                !Equals(Field(manifest, "accessMode"), "free") ||
                !Equals(Field(manifest, "draft"), false) ||
                !Equals(Field(manifest, "prerelease"), false) ||
                !Version.TryParse(versionText, out version) || version.Revision < 0 ||
                version.ToString() != versionText ||
                !Equals(Field(manifest, "tagName"), ProductId + "/v" + versionText) ||
                !Equals(Field(asset, "name"), PackageName) ||
                size <= 0 || size > PackageLimit || sha == null || !Rx.IsMatch(sha, @"\A[0-9A-Fa-f]{64}\z"))
                throw new InvalidDataException("Invalid update manifest.");
            return new ReleaseInfo(version, size, sha);
        }

        internal static string Stage(ReleaseInfo release, string candidate)
        {
            var response = RequestJson("download-token", true);
            string token = Field(response, "downloadToken") as string;
            if (!Equals(Field(response, "status"), "ok") ||
                !Equals(Field(response, "productId"), ProductId) ||
                !Equals(Field(response, "tokenType"), "Free-Download") ||
                !Equals(Field(response, "downloadEndpointEnabled"), true) ||
                token == null || !Rx.IsMatch(token, @"\A[A-Za-z0-9_-]{64}\z") ||
                !Equals(Field(response, "downloadUrl"), Endpoint + "download/" + token))
                throw new InvalidDataException("Invalid update download response.");

            using (var package = new MemoryStream(release.Size))
            {
                using (HttpWebResponse download = OpenResponse("download/" + token, false))
                using (Stream stream = download.GetResponseStream())
                {
                    if (download.ContentLength >= 0 && download.ContentLength != release.Size)
                        throw new InvalidDataException("Unexpected update download size.");
                    CopyLimited(stream, package, release.Size);
                }
                package.Position = 0;
                using (SHA256 sha = SHA256.Create())
                {
                    string actual = BitConverter.ToString(sha.ComputeHash(package)).Replace("-", "");
                    if (package.Length != release.Size || !string.Equals(release.Sha256, actual, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The update checksum did not match.");
                }
                package.Position = 0;
                return ExtractExecutable(package, candidate);
            }
        }

        private static string ExtractExecutable(Stream package, string candidate)
        {
            using (var zip = new ZipArchive(package, ZipArchiveMode.Read))
            {
                if (zip.Entries.Count != 1 || zip.Entries[0].FullName != ExecutableName ||
                    zip.Entries[0].Length <= 0 || zip.Entries[0].Length > PackageLimit)
                    throw new InvalidDataException("Unexpected portable ZIP contents.");
                using (Stream source = zip.Entries[0].Open())
                using (var output = new FileStream(candidate, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    CopyLimited(source, output, zip.Entries[0].Length);
                    if (output.Length != zip.Entries[0].Length)
                        throw new InvalidDataException("Incomplete portable executable.");
                    output.Flush(true);
                    output.Position = 0;
                    using (SHA256 sha = SHA256.Create())
                        return BitConverter.ToString(sha.ComputeHash(output)).Replace("-", "");
                }
            }
        }

        private static HttpWebResponse OpenResponse(string route, bool post)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(Endpoint + route);
            request.UserAgent = "GlideZones/" + AppInfo.Version;
            request.AllowAutoRedirect = false;
            request.Timeout = 20000;
            request.ReadWriteTimeout = 20000;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            if (post)
            {
                request.Method = "POST";
                request.ContentType = "application/json";
                request.ContentLength = 2;
                using (Stream body = request.GetRequestStream()) body.Write(new byte[] { 123, 125 }, 0, 2);
            }
            HttpWebResponse response;
            try { response = (HttpWebResponse)request.GetResponse(); }
            catch (WebException ex)
            {
                if (ex.Response != null) ex.Response.Dispose();
                throw;
            }
            if (response.StatusCode == HttpStatusCode.OK) return response;
            response.Dispose();
            throw new InvalidDataException("Unexpected update service response.");
        }

        private static Dictionary<string, object> RequestJson(string route, bool post)
        {
            using (HttpWebResponse response = OpenResponse(route, post))
            using (Stream stream = response.GetResponseStream())
            using (var body = new MemoryStream())
            {
                CopyLimited(stream, body, JsonLimit);
                var parser = new JavaScriptSerializer { MaxJsonLength = JsonLimit, RecursionLimit = 12 };
                return parser.DeserializeObject(Encoding.UTF8.GetString(body.ToArray())) as Dictionary<string, object>;
            }
        }

        private static object Field(Dictionary<string, object> data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key, out value) ? value : null;
        }

        private static int Integer(Dictionary<string, object> data, string key)
        {
            object value = Field(data, key);
            return value is int ? (int)value : 0;
        }

        private static void CopyLimited(Stream source, Stream output, long limit)
        {
            var buffer = new byte[8192];
            int read;
            long total = 0;
            while ((read = source.Read(buffer, 0, buffer.Length)) != 0)
            {
                total += read;
                if (total > limit) throw new InvalidDataException("Update data exceeds its expected size.");
                output.Write(buffer, 0, read);
            }
        }
    }
}
