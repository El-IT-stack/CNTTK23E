// Chỉ thao tác cụm Compose dt15-tuan2 trong thư mục này.
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const path = require('node:path');
const base = process.env.TEST_BASE_URL || 'http://127.0.0.1:5080';
const cwd = path.join(__dirname, '..');
function compose(...args) { return execFileSync('docker', ['compose', ...args], { cwd, windowsHide: true, encoding: 'utf8' }).trim(); }
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
async function main() {
  const log = [];
  const login = await (await fetch(base + '/api/auth/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ username: 'tuongdtc', password: '123' }) })).json();
  const headers = { Authorization: `Bearer ${login.token}`, 'Content-Type': 'application/json' };
  async function submit(source = 'import sys\na,b=map(int,sys.stdin.read().split())\nprint(a+b)') {
    const r = await fetch(base + '/api/assignments/a0000000-0000-4000-8000-000000000001/submissions', { method: 'POST', headers, body: JSON.stringify({ language: 'PYTHON', source_code: source }) });
    assert.equal(r.status, 202); return (await r.json()).submission;
  }
  async function read(sub) { return (await (await fetch(base + sub.statusUrl, { headers })).json()).submission; }
  async function complete(sub, verdict = 'ACCEPTED') {
    for (let i = 0; i < 90; i++) {
      const s = await read(sub);
      if (['COMPLETED', 'ERROR'].includes(s.status)) { assert.equal(s.verdict, verdict); return s; }
      await sleep(1000);
    }
    throw new Error(`Timed out ${sub.id}`);
  }
  try {
    compose('stop', 'worker');
    const waiting = await submit(); await sleep(1500);
    assert.equal((await read(waiting)).status, 'PENDING');
    compose('start', 'worker'); await complete(waiting);
    log.push({ case: 'worker-offline', passed: true, id: waiting.id });

    compose('stop', 'rabbitmq');
    const buffered = await submit(); await sleep(1000);
    assert.equal((await read(buffered)).status, 'PENDING');
    const health = await fetch(base + '/api/health'); assert.equal(health.status, 503);
    compose('start', 'rabbitmq'); await complete(buffered);
    log.push({ case: 'broker-offline-outbox-reconnect', passed: true, id: buffered.id });

    compose('up', '-d', '--no-deps', '--scale', 'worker=3', 'worker');
    const jobs = await Promise.all(Array.from({ length: 6 }, () => submit()));
    await Promise.all(jobs.map(s => complete(s)));
    const counts = compose('exec', '-T', 'postgres', 'psql', '-U', 'autograder', '-d', 'autograder', '-tAc',
      `SELECT COUNT(*) FROM submission_details WHERE submission_id IN (${jobs.map(s => `'${s.id}'`).join(',')})`);
    assert.equal(Number(counts), 18);
    log.push({ case: 'three-workers-six-jobs-no-duplicate-details', passed: true, ids: jobs.map(s => s.id), detailCount: Number(counts) });

    compose('up', '-d', '--no-deps', '--scale', 'worker=1', 'worker');
    const interrupted = await submit('import sys,time\ntime.sleep(1.2)\na,b=map(int,sys.stdin.read().split())\nprint(a+b)');
    let delivered = false;
    // Management UI thống kê theo chu kỳ nên có thể lỡ công việc ngắn.
    // Log được ghi ngay sau consume, trước lời gọi gRPC và trước ACK.
    for (let i = 0; i < 20; i++) {
      const logs = compose('logs', '--no-color', '--tail', '5', 'worker');
      if (logs.includes(interrupted.id)) { delivered = true; break; }
      await sleep(50);
    }
    assert.ok(delivered, 'Expected worker to receive the grading job before killing it');
    compose('kill', '-s', 'SIGKILL', 'worker');
    compose('start', 'worker'); await complete(interrupted);
    const workerLogs = compose('logs', '--no-color', 'worker');
    assert.ok(workerLogs.split('\n').some(line => line.includes(interrupted.id) && line.includes('"redelivered":true')), 'Expected explicit redelivered:true for the interrupted submission');
    log.push({ case: 'worker-crash-before-ack-redelivery', passed: true, id: interrupted.id });

    const timeout = await submit('while True: pass');
    const result = await complete(timeout, 'WRONG_ANSWER');
    assert.ok(result.details.every(d => d.status === 'TIME_LIMIT_EXCEEDED'));
    log.push({ case: 'sandbox-time-limit', passed: true, id: timeout.id });
    console.log(JSON.stringify(log, null, 2));
  } finally {
    compose('start', 'rabbitmq');
    compose('up', '-d', '--no-deps', '--scale', 'worker=1', 'worker');
  }
}
main().catch(error => { console.error(error); process.exitCode = 1; });
