using Microsoft.AspNetCore.Identity;

namespace FamilyTree.Infrastructure.Identity;

public class AppUser : IdentityUser<Guid>
{
    public const int DisplayNameMaxLength = 60;

    public string DisplayName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<RefreshToken> RefreshTokens { get; set; } = [];
}
