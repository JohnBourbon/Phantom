using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Interfaces;
using Phantom.Server.Utils;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Microsoft.AspNetCore.Mvc;

namespace Phantom.Server.LobbyServer.Controllers.System;

/// <summary>
/// Controller for game startup and asset information retrival
/// </summary>
[ApiController]
public class SystemController(IUserService db) : Controller
{
    /// <summary>
    /// Returns latest resource base URL for version number
    /// </summary>
    /// <param name="req"></param>
    /// <returns></returns>
    [Route("/v1/resourcehosts2")]
    [HttpPost]
    public async Task<ActionResult<ResGetResourceHosts2>> GetResourceHosts([FromBodyProtobuf] ReqGetResourceHosts2 req)
    {
        await GameDataUpdate.WaitUntilReadyAsync();
        OfflineResources.OnClientVersion(req.Version);
        return new ResGetResourceHosts2()
        {
            // The resource version check (GetVersionAsync -> latest-*.txt) is fetched over
            // Unity's own TLS stack, which does not trust our CA and which AnimeGamesProxy
            // does not unpin (it only handles okhttp). Report the base over plain HTTP so
            // there's no TLS/cert handshake; nginx still forwards /prdenv to the real CDN.
            BaseUrl = GameConfig.Root.ResourceBaseURL,
            Version = req.Version
        };
    }
    /// <summary>
    /// Retrieves latest static info URL, hash, and keys
    /// </summary>
    /// <param name="req"></param>
    /// <returns></returns>
    [Route("/v1/get-static-data-pack-info-mpk")]
    [HttpPost]
    public async Task<ActionResult<ResStaticDataPackInfoMpk>> GetStaticData([FromBodyProtobuf] ReqStaticDataPackInfoMpk req)
    {
        await GameDataUpdate.WaitUntilReadyAsync();
        StaticData data = GameConfig.Root.StaticDataMpk;

        return new ResStaticDataPackInfoMpk()
        {
            // StaticData is fetched by Unity's own TLS stack, which AnimeGamesProxy does
            // NOT SSL-unpin (it only handles okhttp), so an https:// URL fails the Unity
            // handshake on Android ("StaticData download Fail"). Serve it over plain HTTP
            // instead (no TLS -> no cert problem); the proxy/nginx forwards /prdenv to the
            // CDN just like the ordinary resources, which already download fine over http.
            Url = data.Url,
            Version = data.Version,
            Size = GameData.Instance.MpkSize,
            Sha256Sum = ByteString.CopyFrom(GameData.Instance.MpkHash),
            Salt1 = ByteString.CopyFrom(Convert.FromBase64String(data.Salt1)),
            Salt2 = ByteString.CopyFrom(Convert.FromBase64String(data.Salt2))
        };
    }

    /// <summary>
    /// Checks if game version is compatible with the server version
    /// </summary>
    /// <param name="req">Version Request</param>
    /// <returns>Version validity response</returns>
    [Route("/v1/system/checkversion")]
    [HttpPost]
    public async Task<ActionResult<ResCheckClientVersion>> CheckVersion([FromBodyProtobuf] ReqCheckClientVersion req)
    {
        await GameDataUpdate.OnClientVersionAsync(req.Version);
        ResCheckClientVersion response = new()
        {
            Availability = ResCheckClientVersion.Types.Availability.None
        };

        if (req.Version != GameConfig.Root.TargetVersion)
        {
            Logging.Warn($"Game verion mismatch, game version {req.Version} while server is {GameConfig.Root.TargetVersion}");
            response.Availability = ResCheckClientVersion.Types.Availability.Available;
        }

        else if (GameDataUpdate.HasNewerThan(req.Version))
        {
            // Let the game tell the player to update, as the official server does.
            response.Availability = ResCheckClientVersion.Types.Availability.Available;
        }

        return response;
    }

    /// <summary>
    /// Gets server UTC time and reset hour. Client checks if the system time differs from server time (authenticated)
    /// </summary>
    /// <param name="req">Version Request</param>
    /// <returns>Version validity response</returns>
    [Route("/v1/now")]
    [HttpPost]
    public ActionResult<ResGetNow> GetTime([FromBodyProtobuf] ReqGetNow req)
    {
        User? user = db.GetUser();
        if (user == null) return Problem(type: NetUtils.InvalidSessionErrorType);

        return new ResGetNow()
        {
            Tick = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ResetHour = JsonDb.Instance.ResetHourUtcTime,
            CheatShiftDuration = Duration.FromTimeSpan(TimeSpan.FromSeconds(0))
        };
    }
}
