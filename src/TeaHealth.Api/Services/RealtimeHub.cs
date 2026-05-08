using Microsoft.AspNetCore.SignalR;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public static class RealtimeGroups
{
    public const string Consultants = "consultants";

    public static string Member(string memberId) => $"member:{memberId}";
    public static string Session(string sessionId) => $"session:{sessionId}";
}

public sealed class RealtimeHub : Hub
{
    public Task JoinConsultants()
        => Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Consultants);

    public Task LeaveConsultants()
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, RealtimeGroups.Consultants);

    public Task JoinMember(string memberId)
        => Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Member(memberId));

    public Task LeaveMember(string memberId)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, RealtimeGroups.Member(memberId));

    public Task JoinSession(string sessionId)
        => Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Session(sessionId));

    public Task LeaveSession(string sessionId)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, RealtimeGroups.Session(sessionId));

    public async Task SendSignal(string sessionId, SignalDispatchRequest request, TeaService service)
        => await service.AddSignalAsync(sessionId, request);

    public Task SendChatTyping(string sessionId, string senderRole, string senderId, bool typing)
        => Clients.Group(RealtimeGroups.Session(sessionId)).SendAsync("chatTyping", new
        {
            sessionId,
            senderRole,
            senderId,
            typing
        });
}
