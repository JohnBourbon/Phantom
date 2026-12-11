using Phantom.Server.Utils;
using Microsoft.AspNetCore.Mvc;

namespace Phantom.Server.Models.Admin;

public class ServerConfiguration
{
    [BindProperty]
    public LogType LogType { get; set; }
}
