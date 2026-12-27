// Chạy sau docker compose up --build -d và docker pull hai runtime.
const assert = require('node:assert/strict');
const signalR = require('@microsoft/signalr');
const base = process.env.TEST_BASE_URL || 'http://127.0.0.1:5080';
async function main() {
  let response = await fetch(base + '/api/auth/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ username: 'tuongdtc', password: '123' }) });
  assert.equal(response.status, 200);
  const { token } = await response.json();
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
  const hub = new signalR.HubConnectionBuilder().withUrl(base + '/hubs/submissions', { accessTokenFactory: () => token }).build();
  try {
    await hub.start();
    const assignments = await (await fetch(base + '/api/assignments', { headers })).json();
    assert.equal(assignments.length, 6);
    response = await fetch(base + `/api/assignments/${assignments[0].id}/submissions`, { method: 'POST', headers, body: JSON.stringify({ language: 'PYTHON', source_code: 'import sys\na,b=map(int,sys.stdin.read().split())\nprint(a+b)' }) });
    assert.equal(response.status, 202);
    const { submission } = await response.json();
    let events = 0; hub.on('SubmissionStatusChanged', data => { if (data.submissionId === submission.id) events++; });
    await hub.invoke('WatchSubmission', submission.id);
    let result;
    for (let i = 0; i < 60; i++) {
      result = (await (await fetch(base + submission.statusUrl, { headers })).json()).submission;
      if (['COMPLETED', 'ERROR'].includes(result.status)) break;
      await new Promise(resolve => setTimeout(resolve, 1000));
    }
    assert.equal(result.verdict, 'ACCEPTED'); assert.equal(Number(result.total_score), 10); assert.equal(result.details.length, 3);
    assert.ok(events >= 1, 'Expected a real SignalR event through the API proxy');
    response = await fetch(base + '/graphql', { method: 'POST', headers, body: JSON.stringify({ query: `{ assignment(id:"${assignments[0].id}"){ title submissionCount } }` }) });
    const graph = await response.json(); assert.ok(graph.data.assignment.submissionCount >= 1);
    const js = await fetch(base + `/api/assignments/${assignments[0].id}/submissions`, { method: 'POST', headers, body: JSON.stringify({ language: 'JAVASCRIPT', source_code: "const fs=require('fs');const [a,b]=fs.readFileSync(0,'utf8').trim().split(/\\s+/).map(Number);console.log(a+b)" }) });
    assert.equal(js.status, 202);
    const javascript = (await js.json()).submission;
    let jsResult;
    for (let i = 0; i < 60; i++) {
      jsResult = (await (await fetch(base + javascript.statusUrl, { headers })).json()).submission;
      if (['COMPLETED', 'ERROR'].includes(jsResult.status)) break;
      await new Promise(resolve => setTimeout(resolve, 1000));
    }
    assert.equal(jsResult.verdict, 'ACCEPTED'); assert.equal(Number(jsResult.total_score), 10);
    let sinks=[];
    for(let i=0;i<30;i++) {
      const data=await (await fetch(base+'/api/events',{headers})).json();
      sinks=data.events.filter(e=>e.submission_id===javascript.id).map(e=>e.sink).sort();
      if(sinks.length===2) break;
      await new Promise(resolve=>setTimeout(resolve,500));
    }
    assert.deepEqual(sinks,['audit','notification']);
    const nested=await (await fetch(base+'/graphql',{method:'POST',headers,body:JSON.stringify({query:`{assignment(id:"${assignments[0].id}"){submissionCount submissions(limit:5){id status totalScore}}}`})})).json();
    assert.ok(nested.data.assignment.submissions.length>0);
    console.log(JSON.stringify({ passed: true, python: { submissionId: submission.id, verdict: result.verdict, score: result.total_score }, javascript: { submissionId: javascript.id, verdict: jsResult.verdict, score: jsResult.total_score }, signalREvents: events, fanoutSinks:sinks, nestedGraphQL:true }, null, 2));
  } finally { await hub.stop(); }
}
main().catch(error => { console.error(error); process.exitCode = 1; });
