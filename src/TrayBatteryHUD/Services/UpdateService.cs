using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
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

    private static readonly HttpClient DirectHttp = CreateClient(useProxy: false);
    private static readonly HttpClient ProxyHttp = CreateClient(useProxy: true);

    private static HttpClient CreateClient(bool useProxy)
    {
        var handler = new HttpClientHandler { UseProxy = useProxy };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TrayBatteryHUD/1.1");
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
        // Сначала пробуем прямое соединение (обход мёртвых локальных прокси вроде 127.0.0.1:8889), затем системный прокси
        HttpClient[] clients = [DirectHttp, ProxyHttp];
        UpdateCheckResult lastError = new(UpdateCheckStatus.Error, ErrorMessage: "Нет ответа от GitHub.");

        foreach (var client in clients)
        {
            ct.ThrowIfCancellationRequested();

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
            using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            reqCts.CancelAfter(TimeSpan.FromSeconds(10));

            using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var resp = await client.SendAsync(req, reqCts.Token);
            if (!resp.IsSuccessStatusCode)
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: $"GitHub API: {(int)resp.StatusCode}");

            string json = await resp.Content.ReadAsStringAsync(reqCts.Token);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string? rawTag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(rawTag))
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: "Не найден тег релиза.");

            string cleanTag = rawTag.Trim().TrimStart('v', 'V');
            if (!Version.TryParse(cleanTag, out var latest))
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: $"Некорректная версия: {rawTag}");

            var normalizedLatest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
            if (normalizedLatest <= CurrentVersion)
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate);

            string? setupUrl = null;
            string? fallbackExeUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string? name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                    string? url = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url)) continue;
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

                    if (name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                    {
                        setupUrl = url;
                        break;
                    }
                    fallbackExeUrl ??= url;
                }
            }

            string downloadUrl = setupUrl ?? fallbackExeUrl
                ?? $"https://github.com/PoInT8137/TrayBatteryHUD/releases/download/{rawTag.Trim()}/TrayBatteryHUD-Setup-{normalizedLatest}.exe";

            string notes = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? string.Empty) : string.Empty;
            return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, new UpdateInfo(normalizedLatest, downloadUrl, notes));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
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
            using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            reqCts.CancelAfter(TimeSpan.FromSeconds(10));

            using var resp = await client.GetAsync(LatestReleaseWebUrl, HttpCompletionOption.ResponseHeadersRead, reqCts.Token);
            if (!resp.IsSuccessStatusCode || resp.RequestMessage?.RequestUri == null)
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: $"GitHub вернул {(int)resp.StatusCode}");

            string path = resp.RequestMessage.RequestUri.AbsolutePath.TrimEnd('/');
            int idx = path.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: "Не удалось определить тег релиза.");

            string rawTag = path[(idx + 5)..].Trim();
            string cleanTag = rawTag.TrimStart('v', 'V');
            if (!Version.TryParse(cleanTag, out var latest))
                return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: $"Некорректная версия: {rawTag}");

            var normalizedLatest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
            if (normalizedLatest <= CurrentVersion)
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate);

            string downloadUrl = $"https://github.com/PoInT8137/TrayBatteryHUD/releases/download/{rawTag}/TrayBatteryHUD-Setup-{normalizedLatest}.exe";
            return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, new UpdateInfo(normalizedLatest, downloadUrl, string.Empty));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: ex.Message);
        }
    }

    public static async Task<(bool Success, string? ErrorMessage)> DownloadAndInstallAsync(
        UpdateInfo info,
        Action? beforeLaunchInstaller = null,
        CancellationToken ct = default)
    {
        string unique = Guid.NewGuid().ToString("N")[..8];
        string partFile = Path.Combine(Path.GetTempPath(), $"TrayBatteryHUD-Setup-{info.LatestVersion}-{unique}.part");
        string finalInstaller = Path.Combine(Path.GetTempPath(), $"TrayBatteryHUD-Setup-{info.LatestVersion}-{unique}.exe");
        string? lastError = null;

        foreach (var client in new[] { DirectHttp, ProxyHttp })
        {
            try
            {
                using var dlCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                dlCts.CancelAfter(TimeSpan.FromMinutes(3));

                using var resp = await client.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, dlCts.Token);
                resp.EnsureSuccessStatusCode();
                long? expectedLen = resp.Content.Headers.ContentLength;

                // Явный блок гарантирует закрытие FileStream ДО проверки и запуска Process.Start
                {
                    await using var fs = new FileStream(partFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                    await resp.Content.CopyToAsync(fs, dlCts.Token);
                    await fs.FlushAsync(dlCts.Token);
                }

                var fi = new FileInfo(partFile);
                if (!fi.Exists || fi.Length < 1024 || (expectedLen.HasValue && fi.Length != expectedLen.Value))
                {
                    throw new IOException("Загруженный файл установщика неполный.");
                }

                // Проверяем PE-заголовок MZ, чтобы не запустить HTML-страницу ошибки/прокси
                byte[] header = new byte[2];
                using (var checkFs = new FileStream(partFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (checkFs.Read(header, 0, 2) < 2 || header[0] != 0x4D || header[1] != 0x5A)
                        throw new InvalidDataException("Скачанный файл не является корректным установщиком (.exe).");
                }

                File.Move(partFile, finalInstaller, overwrite: true);

                // Освобождаем AppMutex до старта установщика, чтобы Inno Setup не прерывался
                beforeLaunchInstaller?.Invoke();

                Process.Start(new ProcessStartInfo
                {
                    FileName = finalInstaller,
                    Arguments = "/SILENT /CLOSEAPPLICATIONS",
                    UseShellExecute = true
                });

                return (true, null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                TryDelete(partFile);
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                LogService.Write($"Update download/launch failed: {ex.Message}");
                TryDelete(partFile);
            }
        }

        return (false, lastError ?? "Не удалось скачать или запустить установщик.");
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
