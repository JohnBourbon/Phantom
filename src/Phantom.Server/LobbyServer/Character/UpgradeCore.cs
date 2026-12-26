using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/coreupgrade")]
public class CoreUpgrade : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqCharacterCoreUpgrade>();
        var user = GetUser();
        ResCharacterCoreUpgrade response;
        lock (user)
            response = Upgrade(user, request);
        await WriteDataAsync(response);
    }

    private static ResCharacterCoreUpgrade Upgrade(User user, ReqCharacterCoreUpgrade request)
    {
        ResCharacterCoreUpgrade response = new();
        if (request.Count is <= 0 or > 7 || user.GetCharacterBySerialNumber(request.Csn) is not { } character)
            return response;

        var data = GameData.Instance;
        if (!data.CharacterTable.TryGetValue(character.Tid, out var current) ||
            !data.GradeCoreTable.TryGetValue(current.GradeCoreId, out var currentGrade))
            return response;

        var target = data.CharacterTable.Values.FirstOrDefault(record =>
            record.NameCode == current.NameCode && record.GradeCoreId == current.GradeCoreId + request.Count);
        if (target is null || !data.GradeCoreTable.TryGetValue(target.GradeCoreId, out var targetGrade) ||
            targetGrade.Core - currentGrade.Core != request.Count)
            return response;

        var body = user.Items.FirstOrDefault(item => item.Isn == request.Isn);
        if (body is null || body.Count < request.Count || !data.CharacterTable.Values.Any(record =>
            record.NameCode == current.NameCode && record.PieceId > 0 && record.PieceId == body.ItemType))
            return response;

        user.RemoveItemBySerialNumber(body.Isn, request.Count);
        character.Grade += request.Count;
        character.Tid = target.Id;
        response.Character = new()
        {
            Csn = character.Csn,
            CostumeId = character.CostumeId,
            Grade = character.Grade,
            Lv = character.Level,
            Skill1Lv = character.Skill1Lvl,
            Skill2Lv = character.Skill2Lvl,
            Tid = character.Tid,
            UltiSkillLv = character.UltimateLevel
        };
        response.Items.Add(NetUtils.ToNet(body));
        user.AddTrigger(Trigger.CharacterCore, request.Count);
        user.AddTrigger(Trigger.CharacterGradeUpCount, request.Count);
        JsonDb.Save();
        return response;
    }
}
