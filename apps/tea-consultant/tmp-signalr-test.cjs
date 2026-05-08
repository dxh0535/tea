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

  const loginResp = await fetch('http://localhost:5188/api/auth/login', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ role: 'member', phone: '18615351311', password: '635241' })
  });
  const login = await loginResp.json();
  const memberId = login.user?.id || login.User?.Id;

  const applyResp = await fetch('http://localhost:5188/api/sessions/apply', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ memberId })
  });
  console.log('APPLY_STATUS:' + applyResp.status);

  setTimeout(() => {
    console.log('TIMEOUT');
    process.exit(2);
  }, 15000);
})();
