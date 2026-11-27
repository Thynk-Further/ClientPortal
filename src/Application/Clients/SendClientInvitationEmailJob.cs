using Application.Clients.Abstractions;
using Application.Notifications.Abstractions;
using Domain;
using Microsoft.Extensions.Logging;

namespace Application.Clients;

public sealed class SendClientInvitationEmailJob
{
    private readonly INotificationService _notificationService;
    private readonly ILogger<SendClientInvitationEmailJob> _logger;

    public SendClientInvitationEmailJob(
        INotificationService notificationService,
        ILogger<SendClientInvitationEmailJob> logger)
    {
        _notificationService = notificationService;
        _logger = logger;
    }

    public async Task RunAsync(ClientInvitationEmailJobArgs args, CancellationToken cancellationToken)
    {
        string subject = "You are invited to your client portal";
        string body =
            $"Hello {args.ContactName},\n\n" +
            "You have been invited to collaborate with a business on ClientPortal.\n" +
            "Use this secure link to set your password and activate your account:\n" +
            $"{args.InviteLink}\n\n" +
            "This link expires in 7 days. If you did not expect this invitation, you can safely ignore this email.";

        // Invitation emails must always send; do not attach userId so preference checks are skipped.
        Dictionary<string, string> metadata = new(StringComparer.Ordinal)
        {
            [ClientInvitationEmailJobArgs.TenantSlugMetadataKey] = args.TenantSlug
        };

        if (!string.IsNullOrWhiteSpace(args.BrandColour))
        {
            metadata["brand.colour"] = args.BrandColour.Trim();
        }

        if (!string.IsNullOrWhiteSpace(args.LogoUrl))
        {
            metadata["brand.logoUrl"] = args.LogoUrl.Trim();
        }

        try
        {
            await _notificationService.SendAsync(
                new NotificationMessage(
                    NotificationChannel.Email,
                    args.RecipientEmail,
                    subject,
                    body,
                    metadata),
                cancellationToken);

            _logger.LogInformation(
                "Queued client invitation email sent for client {ClientId} and user {ClientUserId}.",
                args.ClientId,
                args.ClientUserId);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to send queued client invitation email for client {ClientId} and user {ClientUserId}.",
                args.ClientId,
                args.ClientUserId);
            throw;
        }
    }
}
