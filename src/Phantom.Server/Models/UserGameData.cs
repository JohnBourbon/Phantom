using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Phantom.Server.Models;

/// <summary>
/// The whole in-game save of one player (characters, items, progress...), stored as JSON.
/// Replaces the per-user entries of the old db.json.
/// </summary>
public class UserGameData
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public ulong UserId { get; set; }

    public string Data { get; set; } = "";

    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Server-wide values that used to live at the top level of db.json (keys, ranks, active events...).
/// </summary>
public class ServerStateEntry
{
    [Key]
    public string Key { get; set; } = "";

    public string Value { get; set; } = "";

    public DateTime UpdatedAt { get; set; }
}
