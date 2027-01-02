using System;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Authentication;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace LumaPair
{
    internal static class UpdateCheck
    {
        const string Releases = "https://github.com/Mentagra/LumaPair/releases/";
        internal const string Tag = Releases + "tag/v";

        static readonly Assembly Build = typeof(UpdateCheck).Assembly;
        static readonly Version Current = Build.GetName().Version;
        static readonly string Label = GetLabel();
        internal static readonly string DisplayVersion = FormatVersion(Label);

        static string GetLabel()
        {
            var label = Build.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            return label == null ? Current.ToString(3) : label.InformationalVersion;
        }

        internal static string FormatVersion(string label)
        {
            return Regex.Replace(label,@"\A([0-9]+\.[0-9]+\.[0-9]+)-rc\.([1-9][0-9]*)\z","$1 RC$2");
        }

        // Compare the original prerelease label even when About displays "RC1".
        internal static bool IsUpdate(Version latest)
        {
            return IsUpdate(latest, Current, Label);
        }

        internal static bool IsUpdate(Version latest, Version installed, string label)
        {
            var numeric = new Version(installed.Major, installed.Minor, installed.Build);
            return latest > numeric || (latest == numeric &&
                label.StartsWith(numeric + "-", StringComparison.Ordinal));
        }

        // A single unauthenticated HEAD. Never follow links from a remote body,
        // download files or open the browser without a second explicit action.
        internal static async Task<Version> Check()
        {
            // Standalone csc builds can inherit pre-4.7 TLS defaults. Scope TLS
            // selection to this request instead of changing the process policy.
            using (var handler = new HttpClientHandler {
                SslProtocols=SslProtocols.Tls12, AllowAutoRedirect=false, UseCookies=false,
                UseDefaultCredentials=false, MaxResponseHeadersLength=32
            })
            using (var client = new HttpClient(handler) { Timeout=TimeSpan.FromSeconds(8) })
            using (var request = new HttpRequestMessage(HttpMethod.Head,Releases + "latest")) {
                request.Headers.UserAgent.ParseAdd("LumaPair");
                using (var response = await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead)
                    .ConfigureAwait(false)) {
                    var location = response.Headers.Location;
                    return Parse((int)response.StatusCode,location == null ? null : location.OriginalString);
                }
            }
        }

        internal static Version Parse(int status, string location)
        {
            if (status != 302 || location == null || !location.StartsWith(Tag,StringComparison.Ordinal) ||
                location.Length > Tag.Length + 17) throw new InvalidDataException();
            string tag = location.Substring(Tag.Length);
            Version version;
            if (!Regex.IsMatch(tag,@"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") ||
                !Version.TryParse(tag,out version) || version.ToString(3) != tag)
                throw new InvalidDataException();
            return version;
        }
    }
}
