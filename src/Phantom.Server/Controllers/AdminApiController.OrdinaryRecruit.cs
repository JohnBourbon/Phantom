using Microsoft.AspNetCore.Mvc;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.Controllers;

public partial class AdminApiController
{
    [HttpGet("users/{id}/ordinary-recruit")]
    public IActionResult GetOrdinaryRecruit(ulong id, [FromQuery] string? lang) =>
        WithOrdinaryRecruitUser(id, lang, user =>
        {
            var config = user.OrdinaryRecruit ?? OrdinaryRecruitRates.Defaults;
            try { return DescribeOrdinaryRecruit(user, config, OrdinaryRecruitRates.BuildPool(config)); }
            catch (ArgumentException error) { return DescribeOrdinaryRecruit(user, config, [], error.Message); }
        });

    [HttpPost("users/{id}/ordinary-recruit/preview")]
    public IActionResult PreviewOrdinaryRecruit(ulong id, [FromBody] OrdinaryRecruitConfig config, [FromQuery] string? lang) =>
        WithOrdinaryRecruitUser(id, lang, user =>
        {
            config = config with { SelectedOnly = true };
            return DescribeOrdinaryRecruit(user, config, OrdinaryRecruitRates.BuildPool(config));
        });

    [HttpPut("users/{id}/ordinary-recruit")]
    public IActionResult SaveOrdinaryRecruit(ulong id, [FromBody] OrdinaryRecruitConfig config, [FromQuery] string? lang) =>
        WithOrdinaryRecruitUser(id, lang, user =>
        {
            config = config with { SelectedOnly = true };
            var response = DescribeOrdinaryRecruit(user, config, OrdinaryRecruitRates.BuildPool(config));
            var previous = user.OrdinaryRecruit;
            user.OrdinaryRecruit = config;
            try { JsonDb.Save(); }
            catch { user.OrdinaryRecruit = previous; throw; }
            return response;
        });

    [HttpPut("users/{id}/ordinary-recruit/presets")]
    public IActionResult SaveOrdinaryRecruitPreset(ulong id, [FromBody] OrdinaryRecruitPresetRequest request) =>
        WithOrdinaryRecruitUser(id, null, user =>
        {
            string name = request.Name?.Trim() ?? "";
            if (name.Length is < 1 or > 60)
                return BadRequest(new { error = "Enter a preset name of 1 to 60 characters." });

            OrdinaryRecruitRates.BuildPool(request.Config);
            var presets = new Dictionary<string, OrdinaryRecruitConfig>(user.OrdinaryRecruitPresets);
            if (!presets.ContainsKey(name) && presets.Count >= 30)
                return BadRequest(new { error = "This account already has 30 presets." });

            presets[name] = request.Config;
            return SaveOrdinaryRecruitPresets(user, presets);
        });

    [HttpDelete("users/{id}/ordinary-recruit/presets")]
    public IActionResult DeleteOrdinaryRecruitPreset(ulong id, [FromQuery] string name) =>
        WithOrdinaryRecruitUser(id, null, user =>
        {
            var presets = new Dictionary<string, OrdinaryRecruitConfig>(user.OrdinaryRecruitPresets);
            presets.Remove(name);
            return SaveOrdinaryRecruitPresets(user, presets);
        });

    private IActionResult WithOrdinaryRecruitUser(ulong id, string? lang, Func<User, IActionResult> action)
    {
        if (!CheckAuth(HttpContext))
            return Unauthorized();
        if (JsonDb.GetUser(id) is not { } user)
            return NotFound(new { error = "Account not found." });
        if (!string.IsNullOrWhiteSpace(lang))
            SetRequestLanguage(lang);

        lock (user)
        {
            try { return action(user); }
            catch (ArgumentException error) { return BadRequest(new { error = error.Message }); }
            catch (InvalidOperationException error) { return StatusCode(503, new { error = error.Message }); }
        }
    }

    private IActionResult DescribeOrdinaryRecruit(User user, OrdinaryRecruitConfig config,
        OrdinaryRecruitRates.Entry[] pool, string? warning = null)
    {
        var effective = pool.ToDictionary(row => row.Character.Id, row => row.Percent);
        var baseline = OrdinaryRecruitRates.Baseline.ToDictionary(row => row.Character.Id, row => row.Percent);
        var candidates = OrdinaryRecruitRates.Candidates.Select(character => new
        {
            id = character.Id,
            name = ResolveCharacterName(character, character.Id),
            rarity = character.OriginalRare.ToString(),
            basePercent = baseline.GetValueOrDefault(character.Id),
            effectivePercent = effective.GetValueOrDefault(character.Id)
        }).OrderBy(row => row.name).ThenBy(row => row.id).ToArray();

        return Ok(new { config, defaults = OrdinaryRecruitRates.Defaults, enabled = user.OrdinaryRecruitEnabled,
            presets = user.OrdinaryRecruitPresets, candidates, warning, supportsSelectedOnly = true });
    }

    private IActionResult SaveOrdinaryRecruitPresets(User user, Dictionary<string, OrdinaryRecruitConfig> presets)
    {
        var previous = user.OrdinaryRecruitPresets;
        user.OrdinaryRecruitPresets = presets;
        try { JsonDb.Save(); }
        catch { user.OrdinaryRecruitPresets = previous; throw; }
        return Ok(new { presets });
    }

    private static string ResolveCharacterName(CharacterRecord? character, int id)
    {
        if (string.IsNullOrWhiteSpace(character?.NameLocalkey))
            return $"Nikke #{id}";

        var key = character.NameLocalkey;
        var name = LocaleNameResolver.Resolve(key, RequestLanguage.Value);
        if (name == key)
            name = LocaleNameResolver.Resolve(key, "en");
        return name == key ? $"Nikke #{id}" : name;
    }
}

public sealed record OrdinaryRecruitPresetRequest(string Name, OrdinaryRecruitConfig Config);
