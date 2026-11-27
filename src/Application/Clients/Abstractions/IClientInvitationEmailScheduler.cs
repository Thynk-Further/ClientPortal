namespace Application.Clients.Abstractions;

public interface IClientInvitationEmailScheduler
{
    void Enqueue(ClientInvitationEmailJobArgs args);
}
