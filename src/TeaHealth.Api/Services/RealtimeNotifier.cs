using Microsoft.AspNetCore.SignalR;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class RealtimeNotifier(IHubContext<RealtimeHub> hubContext)
{
    public Task NotifyConsultantQueueChangedAsync(string? sessionId = null, string? memberId = null)
        => hubContext.Clients.Group(RealtimeGroups.Consultants).SendAsync("queueChanged", new
        {
            sessionId,
            memberId
        });

    public Task NotifyConsultantSessionChangedAsync(string? sessionId = null, string? memberId = null)
        => hubContext.Clients.Group(RealtimeGroups.Consultants).SendAsync("sessionChanged", new
        {
            sessionId,
            memberId
        });

    public Task NotifyMemberDashboardChangedAsync(string memberId, string? sessionId = null)
        => hubContext.Clients.Group(RealtimeGroups.Member(memberId)).SendAsync("dashboardChanged", new
        {
            memberId,
            sessionId
        });

    public Task NotifySessionSignalChangedAsync(string sessionId, SignalMessage message)
        => hubContext.Clients.Group(RealtimeGroups.Session(sessionId)).SendAsync("signalReceived", new
        {
            sessionId,
            message
        });

    public Task NotifyChatMessageAsync(string sessionId, SessionChatMessage message)
        => hubContext.Clients.Group(RealtimeGroups.Session(sessionId)).SendAsync("chatMessageReceived", new
        {
            sessionId,
            message
        });

    public Task NotifyChatReadAsync(string sessionId, string readerRole, string readerId, DateTime readAt)
        => hubContext.Clients.Group(RealtimeGroups.Session(sessionId)).SendAsync("chatMessageRead", new
        {
            sessionId,
            readerRole,
            readerId,
            readAt
        });
}
