
using Microsoft.AspNetCore.Identity;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Identity.Domain;

public sealed class ApplicationUser : IdentityUser<Guid>, ISoftDeletable
{
    public string DisplayName { get; set; } = string.Empty;

    public Guid? BranchId { get; set; }
    public ICollection<RefreshToken> RefreshTokens { get; set; }
    = new List<RefreshToken>();

    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }

    public string? DeletedBy { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public string? UpdatedBy { get; set; }
}

