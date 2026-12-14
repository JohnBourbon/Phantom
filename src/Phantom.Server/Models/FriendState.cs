namespace Phantom.Server.Models;

public sealed class FriendState
{
    public List<FriendRelationship> Relationships { get; set; } = [];
    public List<FriendBlock> Blocks { get; set; } = [];
    public List<FriendGift> Gifts { get; set; } = [];

    public FriendState Copy() => new()
    {
        Relationships = [.. Relationships],
        Blocks = [.. Blocks],
        Gifts = [.. Gifts]
    };
}

public sealed record FriendRelationship(ulong Sender, ulong Recipient, DateTime RequestedAt, DateTime? AcceptedAt)
{
    public bool Includes(ulong userId) => Sender == userId || Recipient == userId;
    public ulong Other(ulong userId) => Sender == userId ? Recipient : Sender;
}

public sealed record FriendBlock(ulong Owner, ulong Target);

public sealed record FriendGift(ulong Sender, ulong Recipient, DateTime SentDay, DateTime? ClaimedDay = null,
    bool Revoked = false);
