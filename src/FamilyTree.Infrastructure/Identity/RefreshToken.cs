namespace FamilyTree.Infrastructure.Identity;

/// <summary>
/// A long-lived sign-in, stored hashed. Each use rotates it; reusing a rotated token
/// is treated as theft and revokes every session of the user.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    public AppUser? User { get; set; }

    public bool IsActive(DateTime now) => RevokedAt is null && ExpiresAt > now;
}
