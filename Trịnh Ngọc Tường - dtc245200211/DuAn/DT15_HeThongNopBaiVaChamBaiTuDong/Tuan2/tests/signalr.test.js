const { test } = require('node:test');
const assert = require('node:assert/strict');
const { spawn } = require('node:child_process');
const path = require('node:path');
const net = require('node:net');
const signalR = require('@microsoft/signalr');
const { fixture, cfg } = require('./helpers');
const { studentId, teacherId, assignmentId } = require('../scripts/seed');
async function freePort() {
  const s = net.createServer(); await new Promise(resolve => s.listen(0, '127.0.0.1', resolve));
  const port = s.address().port; await new Promise(resolve => s.close(resolve)); return port;
}
test('real SignalR hub checks ownership and pushes only to the subscribed group', { timeout: 20000 }, async t => {
  const f = await fixture(); t.after(f.close);
  const user = { id: studentId, role: 'STUDENT' };
  const sub = await f.store.createSubmission(await f.store.assignment(assignmentId(1)), user, 'PYTHON', 'print(5)');
  const port = await freePort();
  const base = `http://127.0.0.1:${port}`;
  const child = spawn('dotnet', [path.join(__dirname, '../realtime/bin/Debug/net10.0/Realtime.dll'), '--urls', base], {
    windowsHide: true, env: { ...process.env, INTERNAL_KEY: cfg.internalKey, API_URL: f.url }, stdio: ['ignore', 'pipe', 'pipe']
  });
  t.after(() => child.kill());
  let logs = ''; child.stdout.on('data', b => logs += b); child.stderr.on('data', b => logs += b);
  let started = false;
  for (let i = 0; i < 60; i++) {
    try { if ((await fetch(base + '/health')).ok) { started = true; break; } } catch {}
    if (child.exitCode !== null) break;
    await new Promise(resolve => setTimeout(resolve, 150));
  }
  assert.ok(started, `Build realtime project before tests. ${logs}`);
  const connection = token => new signalR.HubConnectionBuilder().withUrl(base + '/hubs/submissions', { accessTokenFactory: () => token }).configureLogging(signalR.LogLevel.None).build();
  const own = connection(f.token(user));
  const foreign = connection(f.token({ id: '33333333-3333-4333-8333-333333333333', role: 'STUDENT' }));
  const idle = connection(f.token(user));
  t.after(async () => { await Promise.all([own.stop(), foreign.stop(), idle.stop()]); });
  await Promise.all([own.start(), foreign.start(), idle.start()]);
  t.diagnostic('SignalR connections established');
  await assert.rejects(foreign.invoke('WatchSubmission', sub.id));
  await own.invoke('WatchSubmission', sub.id);
  const pong = new Promise(resolve => own.on('Pong',resolve));
  await own.invoke('Ping','DT15'); assert.equal((await pong).text,'DT15');
  await assert.rejects(own.invoke('AnnounceMaintenance','Bảo trì'));
  const lecturer=connection(f.token({id:teacherId,role:'TEACHER'}));
  t.after(()=>lecturer.stop()); await lecturer.start();
  const notice=new Promise(resolve=>idle.on('MaintenanceAnnouncement',resolve));
  await lecturer.invoke('AnnounceMaintenance','Thông báo thử');
  assert.equal((await notice).text,'Thông báo thử'); await lecturer.stop();
  t.diagnostic('Ownership and group subscription verified');
  let unrelatedEvents = 0; idle.on('SubmissionStatusChanged', () => unrelatedEvents++);
  const event = new Promise(resolve => own.on('SubmissionStatusChanged', resolve));
  const payload = { submissionId: sub.id, status: 'COMPLETED', updatedAt: new Date().toISOString() };
  assert.equal((await fetch(base + '/internal/events', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) })).status, 403);
  const response = await fetch(base + '/internal/events', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Internal-Key': cfg.internalKey }, body: JSON.stringify(payload) });
  assert.equal(response.status, 204);
  const received = await Promise.race([event, new Promise((_, reject) => { const timer = setTimeout(() => reject(new Error('No group event')), 3000); timer.unref(); })]);
  assert.equal(received.submissionId, sub.id);
  t.diagnostic('Group event received');
  await new Promise(resolve => setTimeout(resolve, 100)); assert.equal(unrelatedEvents, 0);
  await own.stop(); await own.start(); await own.invoke('WatchSubmission', sub.id);
  // Một connection mới phải join lại; trạng thái bền được lấy từ REST.
  assert.equal((await f.call(`/api/submissions/${sub.id}`, { user })).status, 200);
  await Promise.all([own.stop(), foreign.stop(), idle.stop()]);
  t.diagnostic('SignalR clients stopped');
});
