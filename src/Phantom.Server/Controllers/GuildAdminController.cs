using Microsoft.AspNetCore.Mvc;
using Phantom.Server.Models;
using Phantom.Server.Services;

namespace Phantom.Server.Controllers;

// This API is for server operators. Actor IDs let an operator exercise a flow
// with multiple accounts until a player-facing client is available.
[ApiController]
[Route("adminapi/guilds")]
public sealed class GuildAdminController : ControllerBase
{
    public sealed record CreateBody(ulong ActorId, string Name, GuildAdmission Admission);
    public sealed record ApplicationReviewBody(ulong ActorId, bool? Accept);
    public sealed record RoleBody(ulong ActorId, GuildRole Role);
    public sealed record AdmissionBody(ulong ActorId, GuildAdmission Admission);

    [HttpGet]
    public IActionResult Search([FromQuery] string? query) =>
        CheckAuth() ? Ok(GuildService.Search(query)) : Unauthorized();

    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id, [FromQuery] ulong viewerId) =>
        Run(() => GuildService.Get(id, viewerId));

    [HttpPost]
    public IActionResult Create(CreateBody body) =>
        Run(() => GuildService.Create(body.ActorId, body.Name, body.Admission));

    [HttpPost("{id:guid}/join/{actorId}")]
    public IActionResult Join(Guid id, ulong actorId) =>
        Run(() => GuildService.Join(id, actorId));

    [HttpDelete("{id:guid}/applications/{actorId}")]
    public IActionResult Cancel(Guid id, ulong actorId) =>
        Run(() => GuildService.Cancel(id, actorId));

    [HttpPut("{id:guid}/applications/{applicantId}")]
    public IActionResult Review(Guid id, ulong applicantId, ApplicationReviewBody body) =>
        Run(() => body.Accept is bool accept
            ? GuildService.Review(id, body.ActorId, applicantId, accept)
            : new GuildResult<string>(400, Error: "accept_required"));

    [HttpDelete("{id:guid}/membership/{actorId}")]
    public IActionResult Leave(Guid id, ulong actorId) =>
        Run(() => GuildService.Leave(id, actorId));

    [HttpDelete("{id:guid}/members/{targetId}")]
    public IActionResult RemoveMember(Guid id, ulong targetId, [FromQuery] ulong actorId) =>
        Run(() => GuildService.RemoveMember(id, actorId, targetId));

    [HttpPut("{id:guid}/members/{targetId}/role")]
    public IActionResult SetRole(Guid id, ulong targetId, RoleBody body) =>
        Run(() => GuildService.SetRole(id, body.ActorId, targetId, body.Role));

    [HttpPut("{id:guid}/admission")]
    public IActionResult SetAdmission(Guid id, AdmissionBody body) =>
        Run(() => GuildService.SetAdmission(id, body.ActorId, body.Admission));

    private bool CheckAuth() => AdminApiController.CheckAuth(HttpContext);

    private IActionResult Run<T>(Func<GuildResult<T>> action)
    {
        if (!CheckAuth())
            return Unauthorized();

        var result = action();
        return result.Error is null
            ? StatusCode(result.Status, result.Value)
            : StatusCode(result.Status, new { error = result.Error });
    }
}
