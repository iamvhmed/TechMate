using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CleanerMate.Services
{
    public enum UpdateCheckStatus
    {
        UpToDate = 0,
        UpdateAvailable = 1,
        Error = 2
    }

    public sealed record UpdateCheckResult(
        UpdateCheckStatus Status,
        string CurrentVersionText,
        string LatestVersionText,
        string ReleaseUrl,
        string? ErrorMessage = null);

    /// <summary>
    /// Queries GitHub Releases ("releases/latest") with an 8-second timeout to check
    /// whether a newer semantic version of Cleaner Mate is available.
    /// Never throws unhandled exceptions on offline, DNS, or API rate-limit failures.
    /// </summary>
    public sealed class UpdateCheckService : IDisposable
    {
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/iamvhmed/CleanerMate/releases/latest";
        public const string FallbackReleasesPageUrl = "https://github.com/iamvhmed/CleanerMate/releases/latest";
        public const string IssuesPageUrl = "https://github.com/iamvhmed/CleanerMate/issues";

        private readonly HttpClient _httpClient;
        private readonly bool _ownsClient;

        public UpdateCheckService(HttpMessageHandler? customHandler = null)
        {
            if (customHandler != null)
            {
                _httpClient = new HttpClient(customHandler, disposeHandler: false);
                _ownsClient = true;
            }
            else
            {
                _httpClient = new HttpClient();
                _ownsClient = true;
            }

            _httpClient.Timeout = TimeSpan.FromSeconds(8);
            string verText = FormatSemanticVersion(GetCurrentAppVersion());
            _httpClient.DefaultRequestHeaders.UserAgent.Clear();
            _httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CleanerMate", verText));
            _httpClient.DefaultRequestHeaders.Accept.Clear();
            _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        }

        public static Version GetCurrentAppVersion()
        {
            Version? asmVer = Assembly.GetExecutingAssembly().GetName().Version;
            if (asmVer == null)
            {
                return new Version(2, 3, 0);
            }

            return NormalizeToThreePartVersion(asmVer);
        }

        public static string FormatSemanticVersion(Version version)
        {
            Version norm = NormalizeToThreePartVersion(version);
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}.{1}.{2}",
                norm.Major,
                norm.Minor,
                norm.Build);
        }

        public static bool TryParseSemanticVersion(string? tagOrVersion, out Version version)
        {
            version = new Version(0, 0, 0);
            if (string.IsNullOrWhiteSpace(tagOrVersion))
            {
                return false;
            }

            string cleaned = tagOrVersion.Trim();
            if (cleaned.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = cleaned.Substring(1).Trim();
            }

            int suffixIdx = cleaned.IndexOfAny(new[] { '-', '+' });
            if (suffixIdx > 0)
            {
                cleaned = cleaned.Substring(0, suffixIdx).Trim();
            }

            string[] parts = cleaned.Split('.', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                cleaned = $"{parts[0]}.{parts[1]}.0";
            }

            if (!Version.TryParse(cleaned, out Version? parsed) || parsed == null)
            {
                return false;
            }

            version = NormalizeToThreePartVersion(parsed);
            return true;
        }

        public static UpdateCheckResult EvaluateReleaseJson(string jsonPayload, Version currentVersion)
        {
            Version normCurrent = NormalizeToThreePartVersion(currentVersion);
            string currentText = FormatSemanticVersion(normCurrent);

            if (string.IsNullOrWhiteSpace(jsonPayload))
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.Error,
                    currentText,
                    currentText,
                    FallbackReleasesPageUrl,
                    "Empty API response.");
            }

            try
            {
                using JsonDocument doc = JsonDocument.Parse(jsonPayload);
                JsonElement root = doc.RootElement;

                string? tagName = root.TryGetProperty("tag_name", out JsonElement tagEl) && tagEl.ValueKind == JsonValueKind.String
                    ? tagEl.GetString()
                    : null;

                string? htmlUrl = root.TryGetProperty("html_url", out JsonElement urlEl) && urlEl.ValueKind == JsonValueKind.String
                    ? urlEl.GetString()
                    : null;

                if (!TryParseSemanticVersion(tagName, out Version latestVer))
                {
                    return new UpdateCheckResult(
                        UpdateCheckStatus.Error,
                        currentText,
                        currentText,
                        FallbackReleasesPageUrl,
                        "Unrecognized release tag.");
                }

                string safeUrl = IsValidGitHubHttpsUrl(htmlUrl) ? htmlUrl! : FallbackReleasesPageUrl;
                string latestText = FormatSemanticVersion(latestVer);

                if (latestVer > normCurrent)
                {
                    return new UpdateCheckResult(
                        UpdateCheckStatus.UpdateAvailable,
                        currentText,
                        latestText,
                        safeUrl);
                }

                return new UpdateCheckResult(
                    UpdateCheckStatus.UpToDate,
                    currentText,
                    latestText,
                    safeUrl);
            }
            catch (JsonException ex)
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.Error,
                    currentText,
                    currentText,
                    FallbackReleasesPageUrl,
                    ex.Message);
            }
        }

        public async Task<UpdateCheckResult> CheckForUpdatesAsync(
            Version? currentVersionOverride = null,
            CancellationToken cancellationToken = default)
        {
            Version current = NormalizeToThreePartVersion(currentVersionOverride ?? GetCurrentAppVersion());
            string currentText = FormatSemanticVersion(current);

            try
            {
                using HttpResponseMessage response = await _httpClient
                    .GetAsync(LatestReleaseApiUrl, HttpCompletionOption.ResponseContentRead, cancellationToken)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    return new UpdateCheckResult(
                        UpdateCheckStatus.Error,
                        currentText,
                        currentText,
                        FallbackReleasesPageUrl,
                        $"HTTP {(int)response.StatusCode}");
                }

                string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return EvaluateReleaseJson(json, current);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or JsonException)
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.Error,
                    currentText,
                    currentText,
                    FallbackReleasesPageUrl,
                    ex.Message);
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.Error,
                    currentText,
                    currentText,
                    FallbackReleasesPageUrl,
                    ex.Message);
            }
        }

        private static Version NormalizeToThreePartVersion(Version v)
        {
            int major = Math.Max(0, v.Major);
            int minor = Math.Max(0, v.Minor);
            int build = v.Build >= 0 ? v.Build : 0;
            return new Version(major, minor, build);
        }

        private static bool IsValidGitHubHttpsUrl(string? candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return false;
            }

            return Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri) &&
                   string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                   (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                    uri.Host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase));
        }

        public void Dispose()
        {
            if (_ownsClient)
            {
                _httpClient.Dispose();
            }
        }
    }
}
