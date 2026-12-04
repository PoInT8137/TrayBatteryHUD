using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace TrayBatteryHUD.Services;

public enum UpdateCheckStatus
{
    UpToDate,
    UpdateAvailable,
    Error
}

public sealed record UpdateInfo(Version LatestVersion, string DownloadUrl, string ReleaseNotes);
public sealed record UpdateCheckResult(UpdateCheckStatus Status, UpdateInfo? Info = null, string? ErrorMessage = null);

public static class UpdateService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/PoInT8137/TrayBatteryHUD/releases/latest";
    private const string LatestReleaseWebUrl = "https://github.com/PoInT8137/TrayBatteryHUD/releases/latest";

    private static readonly HttpClient ProxyHttp = CreateClient(useProxy: true);
    private static readonly HttpClient DirectHttp = CreateClient(useProxy: false);

    private static HttpClient CreateClient(bool useProxy)
    {
        var handler = new HttpClientHandler { UseProxy = useProxy };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TrayBatteryHUD/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? new Version(1, 0, 0) : new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        // Пробуем сначала прямое соединение (если системный прокси мёртв, например 127.0.0.1:8889), затем системный прокси
        HttpClient[] clients = [ProxyHttp, DirectHttp];
        UpdateCheckResult lastError = new(UpdateCheckStatus.Error, ErrorMessage: "Нет ответа от GitHub.");

        foreach (var client in clients)
        {
            var apiResult = await TryCheckViaApiAsync(client, ct);
            if (apiResult.Status != UpdateCheckStatus.Error)
                return apiResult;

            var webResult = await TryCheckViaWebRedirectAsync(client, ct);
            if (webResult.Status != UpdateCheckStatus.Error)
                return webResult;

            lastError = webResult;
        }

        return lastError;
    }

    private static async Task<UpdateCheckResult> TryCheckViaApiAsync(HttpClient client, CancellationToken ct)
    {
        try
        {
            using var resp = await client.GetAsync(LatestReleaseApiUrl, ct);
            if (!resp.IsSuccessStatusCode)
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: $"GitHub API: {(int)resp.StatusCode}");

            string json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string? tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag))
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: "Не найден тег релиза.");

            string cleanTag = tag.Trim().TrimStart('v', 'V');
            if (!Version.TryParse(cleanTag, out var latest))
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: $"Некорректная версия: {tag}");

            var normalizedLatest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
            if (normalizedLatest <= CurrentVersion)
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate);

            string? downloadUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string? name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                    string? url = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(name) &&
                        !string.IsNullOrWhiteSpace(url) &&
                        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = url;
                        break;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(downloadUrl))
                downloadUrl = $"https://github.com/PoInT8137/TrayBatteryHUD/releases/download/v{normalizedLatest}/TrayBatteryHUD-Setup-{normalizedLatest}.exe";

            string notes = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? string.Empty) : string.Empty;
            return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, new UpdateInfo(normalizedLatest, downloadUrl, notes));
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: ex.Message);
        }
    }

    private static async Task<UpdateCheckResult> TryCheckViaWebRedirectAsync(HttpClient client, CancellationToken ct)
    {
        try
        {
            using var resp = await client.GetAsync(LatestReleaseWebUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode || resp.RequestMessage?.RequestUri == null)
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: $"GitHub вернул {(int)resp.StatusCode}");

            string finalUrl = resp.RequestMessage.RequestUri.ToString();
            int idx = finalUrl.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: "Не удалось определить тег релиза.");

            string tag = finalUrl[(idx + 5)..].Trim().TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var latest))
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: $"Некорректная версия: {tag}");

            var normalizedLatest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
            if (normalizedLatest <= CurrentVersion)
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate);

            string downloadUrl = $"https://github.com/PoInT8137/TrayBatteryHUD/releases/download/v{normalizedLatest}/TrayBatteryHUD-Setup-{normalizedLatest}.exe";
            return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, new UpdateInfo(normalizedLatest, downloadUrl, string.Empty));
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: ex.Message);
        }
    }

    public static async Task<bool> DownloadAndInstallAsync(UpdateInfo info, CancellationToken ct = default)
    {
        string tempInstaller = Path.Combine(Path.GetTempPath(), $"TrayBatteryHUD-Setup-{info.LatestVersion}.exe");

        foreach (var client in new[] { ProxyHttp, DirectHttp })
        {
            try
            {
                using var resp = await client.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();
                await using var fs = new FileStream(tempInstaller, FileMode.Create, FileAccess.Write, FileShare.None);
                await resp.Content.CopyToAsync(fs, ct);

                Process.Start(new ProcessStartInfo
                {
                    FileName = tempInstaller,
                    Arguments = "/SILENT /CLOSEAPPLICATIONS",
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                // Пробуем следующий клиент (без прокси)
            }
        }

        return false;
    }
}
