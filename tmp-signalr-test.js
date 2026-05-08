const signalR = require('@microsoft/signalr');
(async () => {
  const conn = new signalR.HubConnectionBuilder()
    .withUrl('http://localhost:5188/hubs/realtime')
    .withAutomaticReconnect()
    .build();
  conn.on('queueChanged', (payload) => {
    console.log('QUEUE_CHANGED:' + JSON.stringify(payload));
    process.exit(0);
  });
  conn.on('sessionChanged', (payload) => {
    console.log('SESSION_CHANGED:' + JSON.stringify(payload));
  });
  await conn.start();
  await conn.invoke('JoinConsultants');
  console.log('CONNECTED');
  setTimeout(() => {
    console.log('TIMEOUT');
    process.exit(2);
  }, 15000);
})();
