using Application.Clients;
using Application.Clients.Abstractions;
using Hangfire;

namespace Api.BackgroundJobs;

public sealed class HangfireClientInvitationEmailScheduler : IClientInvitationEmailScheduler
{
    private readonly IBackgroundJobClient _backgroundJobClient;

    public HangfireClientInvitationEmailScheduler(IBackgroundJobClient backgroundJobClient)
    {
        _backgroundJobClient = backgroundJobClient;
    }

    public void Enqueue(ClientInvitationEmailJobArgs args)
    {
        _backgroundJobClient.Enqueue<SendClientInvitationEmailJob>(
            job => job.RunAsync(args, CancellationToken.None));
    }
}
