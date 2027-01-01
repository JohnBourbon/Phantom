using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/upgrade")]
public class DoLimitBreak : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqCharacterUpgrade>();
        var user = GetUser();
        ResCharacterUpgrade response;
        lock (user)
            response = Upgrade(user, request);

        await WriteDataAsync(response);
    }

    private static ResCharacterUpgrade Upgrade(User user, ReqCharacterUpgrade request)
    {
        var response = new ResCharacterUpgrade();
        var data = GameData.Instance;
        var character = user.GetCharacterBySerialNumber(request.Csn);
        if (request.Count <= 0 || character == null ||
            !data.CharacterTable.TryGetValue(character.Tid, out var current) ||
            current.GradeCoreId is 11 or 103 or 201)
            return response;

        var family = data.CharacterTable.Values.Where(record => record.NameCode == current.NameCode).ToArray();
        long targetGrade = (long)current.GradeCoreId + request.Count;
        var next = family.FirstOrDefault(record => record.GradeCoreId == targetGrade);
        if (next == null)
            return response;

        var pieceIds = family.Where(record => record.PieceId > 0).Select(record => record.PieceId).ToHashSet();
        // New clients may omit the item serial. Resolve it from the Nikke's spare body type.
        var bodies = user.Items.Where(item => item.Count > 0 && pieceIds.Contains(item.ItemType))
            .OrderByDescending(item => request.Isn > 0 && item.Isn == request.Isn).ToArray();
        if (bodies.Sum(item => (long)item.Count) < request.Count)
            return response;

        int left = request.Count;
        foreach (var body in bodies)
        {
            if (left == 0)
                break;
            int consumed = Math.Min(left, body.Count);
            body.Count -= consumed;
            response.Items.Add(NetUtils.ToNet(body));
            left -= consumed;
        }

        character.Grade += request.Count;
        character.Tid = next.Id;
        response.Character = new NetUserCharacterDefaultData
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

        user.AddTrigger(Trigger.CharacterGradeUpCount, request.Count);
        if (data.GradeCoreTable.TryGetValue(current.GradeCoreId, out var previousGrade) &&
            data.GradeCoreTable.TryGetValue(next.GradeCoreId, out var nextGrade) &&
            nextGrade.Core > previousGrade.Core)
            user.AddTrigger(Trigger.CharacterCore, nextGrade.Core - previousGrade.Core);
        JsonDb.Save();
        return response;
    }
}
