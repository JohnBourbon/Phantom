using Phantom.Server.Commands.Core;
using Phantom.Server.Models.Admin;

namespace Phantom.Server.Utils;

public static class HandleResultExtensions
{
    public static RunCmdResponse ToRunCmdResponse(this HandleResult result)
    {
        return new RunCmdResponse
        {
            ok = result.Result,
            error = result.Message ?? (result.Result ? "" : "Unknown error")
        };
    }
}
