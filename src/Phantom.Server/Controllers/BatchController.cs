using Phantom.Server.Utils;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using System.Collections.ObjectModel;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using static System.Collections.Specialized.BitVector32;

namespace Phantom.Server.Controllers;

/// <summary>
/// Implementation of the game's request batching.
/// Forwards batch requests to the same server which isn't ideal
/// </summary>
public class BatchController : ControllerBase
{
    private readonly IHttpClientFactory _httpClientFactory;

    private readonly int _httpPort;

    public BatchController(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        // Same value Program.cs binds the loopback HTTP listener to.
        _httpPort = configuration.GetValue<int?>("HttpPort") ?? 80;
    }
    /// <summary>
    /// Parses request body using MultipartMemoryStreamProvider, constructs
    /// an HTTP request to send back to this server, sends it, parses response headers,
    /// writes headers and response bodies to memory stream, writes back to client using
    /// MultipartResult helper
    /// </summary>
    /// <returns></returns>

    [HttpPost]
    [Consumes("multipart/mixed")]
    [Route("/$batch")]
    public async Task<IActionResult> Post()
    {
        Logging.WriteLine($"[BATCH] request ct={Request.ContentType} length={Request.ContentLength}");
        using StreamContent content = new(Request.Body);

        // hack to get MultipartMemoryStreamProvider to work
        content.Headers.Remove("Content-Type");
        content.Headers.TryAddWithoutValidation("Content-Type", Request.ContentType);

        MultipartResult result = new();

        MultipartMemoryStreamProvider? multipart = null;
        try
        {
            multipart = await content.ReadAsMultipartAsync();
        }
        catch (Exception ex)
        {
            Logging.Warn($"[BATCH] parse failed: {ex}");
            // The batch body could not be read (e.g. its encrypted payload was corrupted
            // in transit by AnimeGamesProxy on Android, so the AEAD MAC fails to verify and
            // DecryptOrReturnContentAsync yields an empty body). Return a client-parseable
            // fallback multipart so the game treats the sync as "no batched results" and
            // retries each request individually (those succeed) instead of throwing.
            var fb = TryBatchFallback();
            if (fb != null) return fb;
            return result;
        }

        foreach (var item in multipart.Contents)
        {
            var ms = new MemoryStream(); // stream is cleaned up later
            try
            {
                await ExecutePartRequest(await item.ReadAsByteArrayAsync(), ms);
            }
            catch (Exception ex)
            {
                Logging.Warn($"[BATCH] sub-request failed: {ex.Message}");
                continue;
            }

            result.Add(new MultipartContent()
            {
                ContentId = item.Headers.NonValidated["Content-ID"].ToString(),
                ContentType = "application/http",
                Stream = ms
            });
        }

        if (result.Count == 0)
        {
            var fb = TryBatchFallback();
            if (fb != null) return fb;
        }

        return result;
    }

    /// <summary>
    /// When the batch cannot be decrypted/parsed (Android AGP corruption), serve the raw
    /// bytes of batchfallback.bin (if present) with the content type from batchfallback.ct,
    /// so the exact multipart framing the client accepts can be tuned without a rebuild.
    /// </summary>
    private static RawResult? TryBatchFallback()
    {
        string binPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "batchfallback.bin");
        if (!System.IO.File.Exists(binPath)) return null;
        byte[] body = System.IO.File.ReadAllBytes(binPath);
        string ctPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "batchfallback.ct");
        string ct = System.IO.File.Exists(ctPath)
            ? System.IO.File.ReadAllText(ctPath).Trim()
            : "multipart/mixed; boundary=batchresponse";
        return new RawResult(body, ct);
    }

    public class RawResult(byte[] body, string contentType) : IActionResult
    {
        private readonly byte[] _body = body;
        private readonly string _contentType = contentType;

        public async Task ExecuteResultAsync(ActionContext context)
        {
            context.HttpContext.Response.StatusCode = 200;
            context.HttpContext.Response.ContentType = _contentType;
            context.HttpContext.Response.ContentLength = _body.Length;
            await context.HttpContext.Response.Body.WriteAsync(_body);
        }
    }

    private string? GetBoundary(string? contentType)
    {
        if (string.IsNullOrEmpty(contentType)) return null;

        var boundaryMatch = Regex.Match(contentType, @"boundary=(.+)");
        return boundaryMatch.Success ? boundaryMatch.Groups[1].Value : null;
    }
    private static (string key, string value) GetHeader(string line)
    {
        string[] pieces = line.Split([':'], 2);

        return (pieces[0].Trim(), pieces[1].Trim());
    }
    private async Task ExecutePartRequest(byte[] bytes, MemoryStream responseStream)
    {
        int line = 0;
        string bodyStartStr = Encoding.UTF8.GetString(bytes);

        string method = "POST";
        string url = "";
        string httpVer;
        string authToken = "";
        List<NameValueHeaderValue> headers = [];

        int currentByte = 0;

        foreach (string item in bodyStartStr.Split("\r\n"))
        {
            if (line == 0)
            {
                string[] parts = item.Split(" ");
                method = parts[0];
                url = parts[1];
                httpVer = parts[2];
            }
            else if (item == null || string.IsNullOrEmpty(item))
            {
                currentByte += 2;
                break;
            }
            else
            {
                (string key, string value) = GetHeader(item);
                headers.Add(new NameValueHeaderValue(key, value));

                if (key == "Authorization")
                {
                    authToken = value;
                }
            }
            currentByte += 2 + item.Length;
            line++;
        }
        byte[] body;
        if (currentByte == bytes.Length)
        {
            // empty body
            body = [];
        }
        else
        {
            body = [.. bytes.Skip(currentByte)];
        }

        var client = _httpClientFactory.CreateClient("Internal");
        // Batch sub-requests go to Phantom's own loopback HTTP listener (HttpPort, default 80).
        // A hardcoded port could hit another program (Steam uses 127.0.0.1:8080).
        var baseUrl = $"http://127.0.0.1:{_httpPort}";

        var request = new HttpRequestMessage(
            new HttpMethod(method),
            $"{baseUrl}{url}");
        foreach(var item in headers)
        {
            if (item.Name == "Authorization")
            {
                request.Headers.TryAddWithoutValidation(item.Name, item.Value);
            }
        }
        ByteArrayContent content = new(body);
        content.Headers.TryAddWithoutValidation("Accept", "application/octet-stream+protobuf");
        content.Headers.TryAddWithoutValidation("Content-Type", "application/octet-stream+protobuf");
        request.Content = content;

        var rsp = await client.SendAsync(request);
        if (!rsp.IsSuccessStatusCode)
            Logging.Warn($"[BATCH] {method} {url} -> {(int)rsp.StatusCode}");

        var contentType = rsp.Content.Headers.ContentType;
        var contentLen = rsp.Content.Headers.ContentLength;

        responseStream.Write(Encoding.UTF8.GetBytes($"HTTP/1.1 {(int)rsp.StatusCode} {rsp.StatusCode}\r\n" +
            $"Content-Type: {contentType}\r\n" +
        $"Content-Length: {contentLen}\r\n\r\n"));

        await rsp.Content.CopyToAsync(responseStream);

        responseStream.Position = 0;
    }

    public class MultipartContent
    {
        public string ContentId { get; set; }
        public string ContentType { get; set; }

        public Stream Stream { get; set; }
    }

    public class MultipartResult : Collection<MultipartContent>, IActionResult
    {
        private readonly System.Net.Http.MultipartContent content;

        public MultipartResult()
        {
            content = new System.Net.Http.MultipartContent("mixed", Guid.NewGuid().ToString());
        }

        public async Task ExecuteResultAsync(ActionContext context)
        {
            foreach (var item in this)
            {
                if (item.Stream != null)
                {
                    var content = new StreamContent(item.Stream);

                    if (item.ContentType != null)
                    {
                        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(item.ContentType);
                    }
                    if (!string.IsNullOrEmpty(item.ContentId))
                        content.Headers.TryAddWithoutValidation("Content-ID", item.ContentId);

                    this.content.Add(content);
                }
            }

            context.HttpContext.Response.ContentLength = content.Headers.ContentLength;
            context.HttpContext.Response.ContentType = content.Headers.ContentType.ToString();

            await content.CopyToAsync(context.HttpContext.Response.Body);
        }
    }
}




