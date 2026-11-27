namespace Application.Clients.Abstractions;

public sealed record ClientInvitationEmailJobArgs(
    Guid ClientId,
    Guid ClientUserId,
    string TenantSlug,
    string RecipientEmail,
    string ContactName,
    string InviteLink,
    string? BrandColour,
    string? LogoUrl)
{
    public const string TenantSlugMetadataKey = "tenant.slug";
}
