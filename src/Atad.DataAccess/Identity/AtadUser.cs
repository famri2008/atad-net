using Microsoft.AspNetCore.Identity;

namespace Atad.DataAccess.Identity;

/// <summary>
/// Application account. No personal names are stored: an account is identified by a username code,
/// a military rank and a position title (requirement carried over from the reference build).
/// </summary>
public class AtadUser : IdentityUser<int>
{
    public string? Rank { get; set; }
    public string? Position { get; set; }
    public string RoleCode { get; set; } = "VIEWER";
    public int? HomeUnitId { get; set; }
    public bool Active { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
}
