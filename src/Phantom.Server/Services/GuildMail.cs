using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;

namespace Phantom.Server.Services;

internal static partial class GuildService
{
    private static readonly TimeSpan MailCooldown = TimeSpan.FromHours(24);

    private const int LegacyGuildMailSender = 99;
    private const int DefaultProfileIcon = 30100;

    private static int ResolveMailIcon(User? sender)
    {
        var icons = GameData.Instance?.UserIconTable;
        if (sender is not null && icons?.ContainsKey(sender.ProfileIconId) == true)
            return sender.ProfileIconId;
        if (icons is { Count: > 0 } && !icons.ContainsKey(DefaultProfileIcon))
            return icons.Keys.Min();
        return DefaultProfileIcon;
    }

    internal static NetUserMailData WithValidMailSender(GameContext db, NetUserMailData mail)
    {
        if (mail.Type is not (8 or 9 or 10))
            return mail;

        var icons = GameData.Instance?.UserIconTable;
        if (mail.Sender != LegacyGuildMailSender &&
            (mail.Sender == DefaultProfileIcon || icons?.ContainsKey(mail.Sender) == true))
            return mail;

        // Older messages only saved the sender's display name.
        var candidates = db.Users.Where(user => user.Nickname == mail.Nickname)
            .Select(user => user.ID).Take(2).ToArray();
        var sender = candidates.Length == 1 ? JsonDb.GetUser(candidates[0]) : null;
        var response = mail.Clone();
        response.Sender = ResolveMailIcon(sender);
        return response;
    }

    public static GuildResult<DateTime> SendMail(long number, ulong actor, string title, string content)
    {
        if (string.IsNullOrWhiteSpace(title) || !ValidText(title, 8))
            return Fail<DateTime>(400, "invalid_title");
        if (string.IsNullOrWhiteSpace(content) || !ValidText(content, 30))
            return Fail<DateTime>(400, "invalid_content");

        var pending = new List<(User User, NetUserMailData Mail)>();
        return Change<DateTime>((db, guilds) =>
        {
            var guild = ByNumber(guilds, number);
            if (ManagementError(guild, actor) is { } error)
                return Fail<DateTime>(403, error);
            var member = guild!.Members[actor];
            string senderName = db.Users.Find(actor)?.Nickname ?? "";
            int senderIcon = ResolveMailIcon(JsonDb.GetUser(actor));
            var now = DateTime.UtcNow;
            if (member.MailSentAt is { } previous && now - previous < MailCooldown)
                return new(409, previous, "cooldown");

            foreach (var userId in guild.Members.Keys)
            {
                var recipient = JsonDb.GetUser(userId);
                if (recipient is null)
                    continue;

                int mailId;
                do
                {
                    mailId = User.GenerateMsn();
                } while (recipient.MailDatas.ContainsKey(mailId));

                pending.Add((recipient, new()
                {
                    Msn = mailId,
                    Sender = senderIcon,
                    Nickname = senderName,
                    Title = new() { IsPlain = true, Str = title },
                    Text = new() { IsPlain = true, Str = content },
                    CreatedAt = now.Ticks,
                    State = 0,
                    Type = member.Role == GuildRole.Leader ? 8 : 9,
                    Period = 30
                }));
            }

            guild.Members[actor] = member with { MailSentAt = now };
            return Ok(now);
        }, db =>
        {
            var added = new List<(User User, long MailId, BadgeModel? Badge, long PreviousBadgeSeq)>();
            try
            {
                foreach (var (recipient, mail) in pending)
                {
                    recipient.MailDatas.Add(mail.Msn, mail);
                    var previousSeq = recipient.LastBadgeSeq;
                    var badge = recipient.AddBadge(BadgeContents.Mailbox, mail.Msn.ToString());
                    added.Add((recipient, mail.Msn, badge, previousSeq));
                }
                JsonDb.SaveGuildState(db);
            }
            catch
            {
                foreach (var (recipient, mailId, badge, previousSeq) in added)
                {
                    recipient.MailDatas.Remove(mailId);
                    if (badge is not null)
                        recipient.Badges.Remove(badge);
                    recipient.LastBadgeSeq = previousSeq;
                }
                throw;
            }
        });
    }
}
