using Phantom.Server.LobbyServer;
using Phantom.Server.Utils;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace Phantom.Server.Controllers;

[Route("v1")]
[ApiController]
public class LobbyApiController : ControllerBase
{
    [HttpPost]
    [Route("{**all}", Order = int.MaxValue)]
    [Consumes("application/octet-stream+protobuf")]
    public async Task CatchAll(string all)
    {
        Stopwatch st = Stopwatch.StartNew();
        await LobbyHandler.DispatchSingle(HttpContext);
        st.Stop();

        Logging.WriteLine($"POST {HttpContext.Request.Path.Value}: {HttpContext.Response.StatusCode}", LogType.Info);
    }
}
