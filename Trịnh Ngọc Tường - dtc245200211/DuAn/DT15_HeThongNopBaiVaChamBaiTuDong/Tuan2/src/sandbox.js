const { spawn } = require('node:child_process');
const { randomUUID } = require('node:crypto');
// Chỉ chạy mã sinh viên trong container mới; không fallback chạy trên host.
function runTestcase(job, testcase, signal) {
  if (signal.aborted) return Promise.reject(new Error('Cancelled'));
  const name = `dt15-${randomUUID()}`;
  const source = Buffer.from(job.source_code, 'utf8').toString('base64');
  const runtime = job.language === 'PYTHON'
    ? ['python:3.13-alpine', 'python3', '-I', '-c', "import os,base64;exec(compile(base64.b64decode(os.environ['SOURCE_BASE64']),'<submission>','exec'))"]
    : ['node:22-alpine', 'node', '-e', "eval(Buffer.from(process.env.SOURCE_BASE64,'base64').toString('utf8'))"];
  const args = ['run', '--rm', '--pull', 'never', '--name', name, '-i', '--network', 'none', '--read-only',
    '--memory', '128m', '--memory-swap', '128m', '--cpus', '1', '--pids-limit', '64', '--cap-drop', 'ALL',
    '--security-opt', 'no-new-privileges', '--user', '65534:65534', '--tmpfs', '/tmp:rw,noexec,nosuid,size=16m',
    '--env', `SOURCE_BASE64=${source}`, ...runtime];
  return new Promise((resolve, reject) => {
    const start = Date.now();
    const child = spawn('docker', args, { windowsHide: true, stdio: ['pipe', 'pipe', 'pipe'] });
    let output = '', stderr = '', bytes = 0, status, cleanup;
    function remove() {
      if (!cleanup) cleanup = new Promise(done => {
        const rm = spawn('docker', ['rm', '-f', name], { windowsHide: true, stdio: 'ignore' });
        rm.once('error', done); rm.once('close', done);
      });
      return cleanup;
    }
    function terminate(reason) { status = reason; child.kill(); void remove(); }
    const timer = setTimeout(() => terminate('TIME_LIMIT_EXCEEDED'), job.time_limit_ms);
    const abort = () => terminate('CANCELLED');
    signal.addEventListener('abort', abort, { once: true });
    child.stdout.on('data', data => {
      bytes += data.length;
      if (bytes > 65536) terminate('OUTPUT_LIMIT_EXCEEDED');
      else output += data.toString('utf8');
    });
    child.stderr.on('data', data => { if (stderr.length < 4096) stderr += data.toString('utf8'); });
    child.stdin.on('error', () => {}); // Chương trình có thể kết thúc mà không đọc stdin.
    child.stdin.end(testcase.input + '\n');
    function tidy() { clearTimeout(timer); signal.removeEventListener('abort', abort); }
    child.once('error', error => { tidy(); reject(error); });
    child.once('close', async code => {
      tidy();
      if (cleanup) await cleanup;
      if (code === 125 || code === 127 || signal.aborted) return reject(new Error(stderr || 'Runtime unavailable/cancelled'));
      resolve({ status: status || (code === 0 ? 'SUCCESS' : 'RUNTIME_ERROR'), output: output.slice(0, 65536), elapsedMs: Date.now() - start });
    });
  });
}
module.exports = { runTestcase };
