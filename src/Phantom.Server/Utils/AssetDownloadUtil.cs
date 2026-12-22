using DnsClient;
using System.Net;

namespace Phantom.Server.Utils;

public class AssetDownloadUtil
{
    public static readonly HttpClient AssetDownloader = new(new HttpClientHandler() { AutomaticDecompression = DecompressionMethods.All });

    // Per-file locks so concurrent requests for the same asset don't race: the game
    // requests many catalogs in parallel, and without this a request could be served a
    // half-written cache file while another request is still downloading it, producing
    // a truncated/corrupt asset ("Failed to load / Repair Resources" on the client).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> DownloadLocks = new();

    private static string? CloudIp;

    // After the CDN could not be reached (no internet), do not try again for a while: the game
    // waits for every answer, so without this each missing file would cost a full timeout.
    private static readonly TimeSpan OfflineRetry = TimeSpan.FromSeconds(20);
    private static long OfflineUntil;

    /// <summary>latest-*.txt changes on the CDN under the same name; everything else is immutable.</summary>
    private static bool IsVersionList(string path)
    {
        string name = Path.GetFileName(path);
        return name.StartsWith("latest-", StringComparison.Ordinal) && name.EndsWith(".txt", StringComparison.Ordinal);
    }

    private static async Task<HttpResponseMessage?> SendToCdnAsync(string path, string? range, CancellationToken cancellationToken)
    {
        if (Environment.TickCount64 < Interlocked.Read(ref OfflineUntil)) return null;
        using CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        connect.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            CloudIp ??= await GetIpAsync("cloud.nikke-kr.com");
            using HttpRequestMessage request = new(HttpMethod.Get, "https://" + CloudIp + "/" + path);
            request.Headers.TryAddWithoutValidation("host", "cloud.nikke-kr.com");
            if (range != null) request.Headers.TryAddWithoutValidation("Range", range);
            return await AssetDownloader.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, connect.Token);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            CloudIp = null;
            Interlocked.Exchange(ref OfflineUntil, Environment.TickCount64 + (long)OfflineRetry.TotalMilliseconds);
            Console.WriteLine("The NIKKE CDN is not reachable, using local files only: " + ex.Message);
            return null;
        }
    }
    public static async Task<string?> DownloadOrGetFileAsync(string url, CancellationToken cancellationToken)
    {
        string rawUrl = url.Replace("https://cloud.nikke-kr.com/", "").TrimStart('/');
        string targetFile = Program.GetCachePathForPath(rawUrl);
        string? targetDir = Path.GetDirectoryName(targetFile);
        if (targetDir == null)
        {
            Console.WriteLine($"ERROR: Directory name cannot be null for request " + url + ", file path is " + targetFile);
            return null;
        }
        Directory.CreateDirectory(targetDir);

        // Fast path: file already fully cached.
        bool refresh = IsVersionList(rawUrl);
        if (!refresh && File.Exists(targetFile))
            return targetFile;

        SemaphoreSlim gate = DownloadLocks.GetOrAdd(targetFile, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            // Another request may have finished the download while we waited.
            if (!refresh && File.Exists(targetFile))
                return targetFile;

            Logging.WriteLine("Game is requesting " + targetFile);
            using HttpResponseMessage? response = await SendToCdnAsync(rawUrl, null, cancellationToken);
            if (response == null)
                return File.Exists(targetFile) ? targetFile : null;
            if (response.StatusCode == HttpStatusCode.OK)
            {
                // Download to a temp file first, then atomically move into place so the
                // cache path only ever exists once the file is complete.
                string tempFile = targetFile + "." + Guid.NewGuid().ToString("N") + ".part";
                try
                {
                    using (FileStream fss = new(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        await response.Content.CopyToAsync(fss, cancellationToken);
                    }
                    File.Move(tempFile, targetFile, overwrite: true);
                }
                catch (Exception ex)
                {
                    if (File.Exists(tempFile)) { try { File.Delete(tempFile); } catch { } }
                    // The connection dropped half way: keep whatever complete copy there was.
                    if (ex is HttpRequestException or IOException && !cancellationToken.IsCancellationRequested)
                    {
                        Console.WriteLine("Failed to download " + url + ": " + ex.Message);
                        return File.Exists(targetFile) ? targetFile : null;
                    }
                    throw;
                }
            }
            else
            {
                Console.WriteLine("Failed to download " + url + " with status code " + response.StatusCode);
                return File.Exists(targetFile) ? targetFile : null;
            }
        }
        finally
        {
            gate.Release();
        }

        return targetFile;
    }

    public static async Task HandleReq(HttpContext context, string all)
    {
        string path = (context.Request.Path.Value ?? "").TrimStart('/');
        string range = context.Request.Headers.Range.ToString();
        if (range.Length > 0 && !File.Exists(Program.GetCachePathForPath(path)))
        {
            // Pieces of the big resource files: pass them through instead of downloading it all first.
            await PassThroughAsync(context, path, range);
            return;
        }

        string? targetFile = await DownloadOrGetFileAsync(path, CancellationToken.None);

        if (targetFile != null)
        {
            string? contentType = null;
            if (targetFile.EndsWith("mp4"))
                contentType = "video/mp4";

            await Results.Stream(new FileStream(targetFile, FileMode.Open, FileAccess.Read, FileShare.Read), contentType: contentType, enableRangeProcessing: true).ExecuteAsync(context);
        }
        else
            context.Response.StatusCode = 404;
    }

    private static async Task PassThroughAsync(HttpContext context, string path, string range)
    {
        using HttpResponseMessage? response = await SendToCdnAsync(path, range, context.RequestAborted);
        if (response == null)
        {
            context.Response.StatusCode = 404;
            return;
        }
        context.Response.StatusCode = (int)response.StatusCode;
        context.Response.ContentLength = response.Content.Headers.ContentLength;
        if (response.Content.Headers.ContentRange is { } contentRange)
            context.Response.Headers.ContentRange = contentRange.ToString();
        if (response.Content.Headers.ContentType is { } contentType)
            context.Response.ContentType = contentType.ToString();
        await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }

    public static async Task<string> GetIpAsync(string query)
    {
        // DnsClient asks the DNS servers directly, so the hosts entries that point the game here do not apply.
        LookupClient lookup = new(new LookupClientOptions { Timeout = TimeSpan.FromSeconds(3), Retries = 1 });
        IDnsQueryResponse result = await lookup.QueryAsync(query, QueryType.A);

        DnsClient.Protocol.ARecord? record = result.Answers.ARecords().FirstOrDefault();
        IPAddress ip = record?.Address ?? throw new Exception($"Failed to find IP address of {query}, check your internet connection.");

        return ip.ToString();
    }
}
