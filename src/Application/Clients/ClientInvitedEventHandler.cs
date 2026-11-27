using Application.Abstractions;
using Application.Clients.Abstractions;
using Domain;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Application.Clients;

public sealed class ClientInvitedEventHandler : INotificationHandler<ClientInvitedEvent>
{
    private readonly IClientInvitationLinkFactory _clientInvitationLinkFactory;
    private readonly IClientInvitationEmailScheduler _clientInvitationEmailScheduler;
    private readonly ICurrentTenant _currentTenant;
    private readonly ILogger<ClientInvitedEventHandler> _logger;

    public ClientInvitedEventHandler(
        IClientInvitationLinkFactory clientInvitationLinkFactory,
        IClientInvitationEmailScheduler clientInvitationEmailScheduler,
        ICurrentTenant currentTenant,
        ILogger<ClientInvitedEventHandler> logger)
    {
        _clientInvitationLinkFactory = clientInvitationLinkFactory;
        _clientInvitationEmailScheduler = clientInvitationEmailScheduler;
        _currentTenant = currentTenant;
        _logger = logger;
    }

    public Task Handle(ClientInvitedEvent notification, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_currentTenant.Slug))
        {
            _logger.LogError(
                "Cannot enqueue client invitation email for client {ClientId}: tenant slug is not resolved.",
                notification.ClientId);
            return Task.CompletedTask;
        }

        string inviteLink = _clientInvitationLinkFactory.CreateAcceptInvitationLink(notification.InviteToken);

        try
        {
            _clientInvitationEmailScheduler.Enqueue(
                new ClientInvitationEmailJobArgs(
                    notification.ClientId,
                    notification.ClientUserId,
                    _currentTenant.Slug,
                    notification.RecipientEmail,
                    notification.ContactName,
                    inviteLink,
                    _currentTenant.Settings?.BrandColour,
                    _currentTenant.Settings?.LogoUrl));
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to enqueue client invitation email for client {ClientId} and user {ClientUserId}.",
                notification.ClientId,
                notification.ClientUserId);
        }

        return Task.CompletedTask;
    }
}
