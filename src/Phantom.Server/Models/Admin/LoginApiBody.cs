using System.ComponentModel.DataAnnotations;

namespace Phantom.Server.Models.Admin;

public class LoginApiBody
{
    [Required]
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    /// <summary>
    /// Optional MD5 of the password (what the server stores). Phantom GM Tools remembers only this
    /// hash, so it can open the admin session with the same account used to play.
    /// </summary>
    public string? PasswordHash { get; set; }
}