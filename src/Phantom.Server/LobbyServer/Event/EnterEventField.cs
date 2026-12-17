namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/eventfield/enter")]
public class EnterEventField : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterEventField req = await ReadData<ReqEnterEventField>();
        User user = GetUser();

        ResEnterEventField response = new()
        {
            Field = new()
        };



        // Retrieve collected objects and completed stages
        if (!user.FieldInfoNew.TryGetValue(req.MapId, out FieldInfoNew? field))
        {
            field = new FieldInfoNew();
            user.FieldInfoNew.Add(req.MapId, field);
        }

        foreach (int stage in field.CompletedStages)
        {
            response.Field.Stages.Add(new NetFieldStageData() { StageId = stage });
        }
        foreach (NetFieldObject obj in field.CompletedObjects)
        {
            if (obj == null) continue;
            if (obj.Type == 1)
                response.Field.Objects.Add(obj);
        }


        // Retrieve camera data
        if (user.MapJson.TryGetValue(req.MapId, out string? mapJson))
        {
            response.Json = mapJson;
        }

        foreach (var obj in field.CompletedObjects.Where(x => x.Type != 1))
            response.NonResettableFieldObjects.Add(new NetNonResettableFieldObject
                { PositionId = obj.PositionId, Type = obj.Type, Json = obj.Json });
        var configured = Phantom.Server.Data.GameData.Instance.EventFieldTable.Values
            .FirstOrDefault(x => x.FieldDesignMap == req.MapId);
        if (configured != null && user.ViewedNoticePopupTableIds.TryGetValue(configured.Id, out var notices))
            response.ViewedEventFieldNoticePopupTableIds.AddRange(notices);
        await WriteDataAsync(response);
    }
}
