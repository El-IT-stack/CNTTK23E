namespace Tracking.Api.Models;

public static class UserRoles
{
    public const string Sender = "Sender";
    public const string Recipient = "Recipient";
    public const string Manager = "Manager";
    public const string Admin = "Admin";

    public static readonly string[] All = [Sender, Recipient, Manager, Admin];
}
