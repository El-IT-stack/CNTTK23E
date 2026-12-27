const assert = require('node:assert/strict');
const { once } = require('node:events');
const { client,grade } = require('../src/grpc');
async function main() {
  const c=client(process.env.GRADER_ADDRESS || 'localhost:5101');
  const options={deadline:new Date(Date.now()+60000)};
  const job={submission_id:'grpc-demo',language:'PYTHON',source_code:'import sys\na,b=map(int,sys.stdin.read().split())\nprint(a+b)',time_limit_ms:2000,
    testcases:[{id:'sample',input:'2 3',expected:'5',weight:10}]};
  try {
    const unary=await grade(c,job); assert.equal(unary.verdict,'ACCEPTED');
    console.log('Unary: ACCEPTED');
    const progress=[]; for await (const p of c.gradeSubmissionProgress(job,options)) progress.push(p);
    assert.equal(progress[0].testcase.status,'PASSED');
    console.log('Server streaming: completed');
    const batch=await new Promise((resolve,reject)=>{
      const call=c.gradeBatch(options,(e,r)=>e?reject(e):resolve(r));
      call.write({...job,submission_id:'batch-1'}); call.write({...job,submission_id:'batch-2'}); call.end();
    });
    assert.equal(batch.results.length,2); assert.ok(batch.results.every(r=>r.verdict==='ACCEPTED'));
    console.log('Client streaming: completed');
    const session=c.gradeSession(options), replies=[]; session.on('data',r=>replies.push(r));
    const first=once(session,'data'); session.write({...job,submission_id:'bidi-1'}); await first;
    console.log('Bidirectional: first reply received before half-close');
    const done=once(session,'end'); session.write({...job,submission_id:'bidi-2'}); session.end(); await done;
    assert.equal(replies.length,2); assert.ok(replies.every(r=>r.verdict==='ACCEPTED'));
    console.log(JSON.stringify({unary:unary.verdict,serverStreaming:progress.length,clientStreaming:batch.results.map(r=>r.verdict),bidirectional:replies.map(r=>r.verdict),replyBeforeHalfClose:true},null,2));
  } finally { c.close(); }
}
main().catch(e=>{console.error(e.message);process.exitCode=1;});
