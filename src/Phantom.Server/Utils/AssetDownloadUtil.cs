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
    public static async Task<string?> DownloadOrGetFileAsync(string url, CancellationToken cancellationToken)
    {
        string rawUrl = url.Replace("https://cloud.nikke-kr.com/", "");
        string targetFile = Program.GetCachePathForPath(rawUrl);
        string? targetDir = Path.GetDirectoryName(targetFile);
        if (targetDir == null)
        {
            Console.WriteLine($"ERROR: Directory name cannot be null for request " + url + ", file path is " + targetFile);
            return null;
        }
        Directory.CreateDirectory(targetDir);

        // Fast path: file already fully cached.
        if (File.Exists(targetFile))
            return targetFile;

        SemaphoreSlim gate = DownloadLocks.GetOrAdd(targetFile, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            // Another request may have finished the download while we waited.
            if (File.Exists(targetFile))
                return targetFile;

            Logging.WriteLine("Game is requesting " + targetFile);
            CloudIp ??= await GetIpAsync("cloud.nikke-kr.com");

            Uri requestUri = new("https://" + CloudIp + "/" + rawUrl);
            using HttpRequestMessage request = new(HttpMethod.Get, requestUri);
            request.Headers.TryAddWithoutValidation("host", "cloud.nikke-kr.com");
            using HttpResponseMessage response = await AssetDownloader.SendAsync(request, cancellationToken);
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
                catch
                {
                    if (File.Exists(tempFile)) { try { File.Delete(tempFile); } catch { } }
                    throw;
                }
            }
            else
            {
                Console.WriteLine("Failed to download " + url + " with status code " + response.StatusCode);
                return null;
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
        string? targetFile = await DownloadOrGetFileAsync(context.Request.Path.Value ?? "", CancellationToken.None);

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

    public static async Task<string> GetIpAsync(string query)
    {
        LookupClient lookup = new();
        IDnsQueryResponse result = await lookup.QueryAsync(query, QueryType.A);

        DnsClient.Protocol.ARecord? record = result.Answers.ARecords().FirstOrDefault();
        IPAddress ip = record?.Address ?? throw new Exception($"Failed to find IP address of {query}, check your internet connection.");

        return ip.ToString();
    }
}
