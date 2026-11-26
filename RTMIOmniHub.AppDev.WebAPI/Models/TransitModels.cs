namespace RTMIOmniHub.AppDev.WebAPI.Models;

public class UserRecord
{
    public long UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string? MobileNumber { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public int RoleId { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}