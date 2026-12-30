const { test } = require('node:test');
const assert = require('node:assert/strict');
const { once } = require('node:events');
const { grpc, client, grade, createGrader, definition } = require('../src/grpc');
const request = { submission_id: 'test', language: 'PYTHON', source_code: 'print(5)', time_limit_ms: 2000,
  testcases: [{ id: 'tc-1', input: '2 3', expected: '5', weight: 10 }] };
async function service(t, runner) {
  const server = createGrader(runner);
  const port = await new Promise((resolve, reject) => server.bindAsync('127.0.0.1:0', grpc.ServerCredentials.createInsecure(), (error, port) => error ? reject(error) : resolve(port)));
  const c = client(`127.0.0.1:${port}`);
  t.after(() => { c.close(); server.forceShutdown(); });
  return c;
}
test('real HTTP/2 + Protobuf RPC returns accepted and wrong-answer verdicts', async t => {
  const c = await service(t, async (job, tc) => ({ status: 'SUCCESS', output: tc.input === '2 3' ? '5' : 'bad', elapsedMs: 1 }));
  assert.equal((await grade(c, request)).total_score, 10);
  assert.equal((await grade(c, { ...request, testcases: [{ ...request.testcases[0], input: '0 0' }] })).verdict, 'WRONG_ANSWER');
  await assert.rejects(grade(c, { ...request, language: 'UNKNOWN' }), { code: grpc.status.INVALID_ARGUMENT });
  assert.ok(Object.values(definition).some(d => d.format === 'Protocol Buffer 3 DescriptorProto'));
});
test('deadline and cancellation propagate to grading service', async t => {
  let cancelled = false;
  const c = await service(t, (job, tc, signal) => new Promise(resolve => {
    signal.addEventListener('abort', () => { cancelled = true; resolve({ status: 'CANCELLED', output: '', elapsedMs: 1 }); }, { once: true });
  }));
  await assert.rejects(grade(c, request, 100), { code: grpc.status.DEADLINE_EXCEEDED });
  await new Promise(resolve => setTimeout(resolve, 50)); assert.equal(cancelled, true);
  const abort = new AbortController();
  const pending = grade(c, request, 5000, abort.signal); setTimeout(() => abort.abort(), 50);
  await assert.rejects(pending, { code: grpc.status.CANCELLED });
});
test('missing runtime is UNAVAILABLE, never a fake grade', async t => {
  const c = await service(t, async () => { throw new Error('Docker unavailable'); });
  await assert.rejects(grade(c, request), { code: grpc.status.UNAVAILABLE });
});
test('server streaming sends per-test progress; client streaming aggregates requests; bidi responds before half-close', {timeout:10000}, async t => {
  const c = await service(t,async () => { await new Promise(resolve=>setTimeout(resolve,30)); return {status:'SUCCESS',output:'5',elapsedMs:30}; });
  const options = {deadline:new Date(Date.now()+5000)};
  const req = {...request,testcases:[request.testcases[0],{...request.testcases[0],id:'tc-2'}]};
  const progress=[];
  for await (const item of c.gradeSubmissionProgress(req,options)) progress.push(item);
  assert.deepEqual(progress.map(p => p.completed),[1,2]);
  assert.equal(progress[1].testcase.status,'PASSED');
  const batch = await new Promise((resolve,reject) => {
    const call=c.gradeBatch(options,(error,value) => error ? reject(error) : resolve(value));
    call.write(request); call.write({...request,submission_id:'batch-2'}); call.end();
  });
  assert.deepEqual(batch.results.map(r=>r.submission_id),['test','batch-2']);
  const session=c.gradeSession(options), replies=[];
  session.on('data',r=>replies.push(r));
  const first=once(session,'data'); session.write(request);
  assert.equal((await first)[0].verdict,'ACCEPTED'); // Chưa gửi end: hai chiều thực sự độc lập.
  const done=once(session,'end'); session.write({...request,submission_id:'bidi-2'}); session.end(); await done;
  assert.equal(replies.length,2); assert.equal(replies[1].submission_id,'bidi-2');
});
test('streaming validates requests and enforces deadline', {timeout:10000}, async t => {
  const c = await service(t,async () => ({status:'SUCCESS',output:'5',elapsedMs:1}));
  await assert.rejects(async () => { for await (const item of c.gradeSubmissionProgress({...request,language:'UNKNOWN'},{deadline:new Date(Date.now()+2000)})) {} },{code:grpc.status.INVALID_ARGUMENT});
  await assert.rejects(new Promise((resolve,reject)=>{
    const call=c.gradeBatch({deadline:new Date(Date.now()+3000)},(e,r)=>e?reject(e):resolve(r));
    call.write({...request,language:'UNKNOWN'}); call.end();
  }),{code:grpc.status.INVALID_ARGUMENT});
  await assert.rejects(new Promise((resolve,reject)=>{
    const call=c.gradeBatch({deadline:new Date(Date.now()+3000)},(e,r)=>e?reject(e):resolve(r));
    for(let i=0;i<21;i++) call.write({...request,submission_id:`limit-${i}`}); call.end();
  }),{code:grpc.status.RESOURCE_EXHAUSTED});
  const slow = await service(t,(job,tc,signal) => new Promise(resolve => signal.addEventListener('abort',()=>resolve({status:'CANCELLED',output:'',elapsedMs:1}),{once:true})));
  await assert.rejects(async () => { for await (const item of slow.gradeSubmissionProgress(request,{deadline:new Date(Date.now()+100)})) {} },{code:grpc.status.DEADLINE_EXCEEDED});
});
