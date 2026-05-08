import * as signalR from "@microsoft/signalr";

export function isRealtimeConnected(connection) {
  return connection?.state === signalR.HubConnectionState.Connected;
}

export function createMemberRealtimeConnection({
  apiOrigin,
  memberId,
  onDashboardChanged,
  onSignalReceived,
  onChatMessageReceived,
  onChatMessageRead,
  onReconnected
}) {
  const connection = new signalR.HubConnectionBuilder()
    .withUrl(`${apiOrigin}/hubs/realtime`, { withCredentials: false })
    .withAutomaticReconnect()
    .build();

  connection.on("dashboardChanged", async (payload) => {
    if (!payload || payload.memberId === memberId) {
      await onDashboardChanged?.(payload);
    }
  });

  connection.on("signalReceived", async (payload) => {
    await onSignalReceived?.(payload);
  });

  connection.on("chatMessageReceived", async (payload) => {
    await onChatMessageReceived?.(payload);
  });

  connection.on("chatMessageRead", async (payload) => {
    await onChatMessageRead?.(payload);
  });

  connection.onreconnected(async () => {
    await connection.invoke("JoinMember", memberId);
    await onReconnected?.();
  });

  return connection;
}
