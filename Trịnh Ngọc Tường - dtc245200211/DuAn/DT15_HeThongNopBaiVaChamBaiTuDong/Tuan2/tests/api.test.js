const { test } = require('node:test');
const assert = require('node:assert/strict');
const { randomUUID } = require('node:crypto');
const { fixture } = require('./helpers');
const { studentId, teacherId, assignmentId } = require('../scripts/seed');
const student = { id: studentId, role: 'STUDENT' };
const teacher = { id: teacherId, role: 'TEACHER' };
const submissionBody = { language: 'PYTHON', source_code: 'print(5)' };
test('REST validates credentials, identity, content type, data and resource IDs', async t => {
  const f = await fixture(); t.after(f.close);
  assert.equal((await f.call('/api/assignments')).status, 401);
  assert.equal((await f.call('/api/auth/login', { method: 'POST', body: { username: 'tuongdtc', password: 'wrong' } })).status, 401);
  const login = await f.call('/api/auth/login', { method: 'POST', body: { username: 'tuongdtc', password: '123' } });
  assert.equal(login.status, 200); assert.ok(login.data.token); assert.equal(login.data.user.password_hash, undefined);
  const endpoint = `/api/assignments/${assignmentId(1)}/submissions`;
  assert.equal((await f.call(endpoint, { user: teacher, method: 'POST', body: submissionBody })).status, 403);
  assert.equal((await f.call(endpoint, { user: student, method: 'POST', body: {} })).status, 400);
  assert.equal((await f.call(endpoint, { user: student, method: 'POST' })).status, 415);
  assert.equal((await f.call('/api/assignments/not-a-uuid', { user: student })).status, 404);
  assert.equal((await f.call(`/api/assignments/${randomUUID()}/submissions`, { user: student, method: 'POST', body: submissionBody })).status, 404);
  const malformed = await fetch(f.url + endpoint, { method: 'POST', headers: { Authorization: `Bearer ${f.token(student)}`, 'Content-Type': 'application/json' }, body: '{' });
  assert.equal(malformed.status, 400);
});
test('202 commits a submission and outbox even while broker is offline; owner-only reads; hidden test data stays private', async t => {
  const f = await fixture(); t.after(f.close);
  const created = await f.call(`/api/assignments/${assignmentId(1)}/submissions`, { user: student, method: 'POST', body: { ...submissionBody, student_code: 'IMPERSONATE' } });
  assert.equal(created.status, 202); assert.equal(created.location, created.data.submission.statusUrl);
  const read = await f.call(created.location, { user: student });
  assert.equal(read.status, 200); assert.equal(read.data.submission.user_id, studentId);
  assert.equal((await f.pool.query('SELECT * FROM outbox')).rows.length, 1);
  assert.equal((await f.call(created.location, { user: { id: randomUUID(), role: 'STUDENT' } })).status, 404);
  assert.equal((await f.call(created.location, { user: teacher })).status, 200);
  const detail = await f.call(`/api/assignments/${assignmentId(1)}`, { user: student });
  assert.equal(detail.data.public_testcases.length, 2);
  assert.equal((await f.call('/api/health')).status, 503);
});
test('result redelivery is idempotent and preserves a completed grade', async t => {
  const f = await fixture(); t.after(f.close);
  const sub = await f.store.createSubmission(await f.store.assignment(assignmentId(1)), student, 'PYTHON', 'print(5)');
  const job = await f.store.job(sub.id);
  assert.equal(job.submission_id, sub.id);
  const result = { submission_id: sub.id, verdict: 'ACCEPTED', total_score: 10, details: job.testcases.map(tc => ({ testcase_id: tc.id, status: 'PASSED', actual_output: tc.expected, execution_time_ms: 1 })) };
  await f.store.saveResult(result); await f.store.saveResult(result);
  assert.equal((await f.store.submission(sub.id, student)).details.length, 3);
  await f.store.saveResult({ ...result, total_score: 0, verdict: 'SYSTEM_ERROR', details: [] });
  assert.equal(Number((await f.store.submission(sub.id, student)).total_score), 10);
});
test('GraphQL selection, aliases, variables, computed counts and validation use the same REST data', async t => {
  const f = await fixture(); t.after(f.close);
  await f.store.createSubmission(await f.store.assignment(assignmentId(1)), student, 'PYTHON', 'print(5)');
  const graph = body => f.call('/graphql', { user: student, method: 'POST', body });
  const compact = await graph({ query: '{ assignments { id title } }' });
  assert.equal(compact.status, 200); assert.equal(compact.data.data.assignments.length, 6);
  assert.deepEqual(Object.keys(compact.data.data.assignments[0]), ['id', 'title']);
  const detail = await graph({ query: 'query Q($id:ID!){ item:assignment(id:$id){ title submissionCount } }', variables: { id: assignmentId(1) }, operationName: 'Q' });
  assert.equal(detail.data.data.item.submissionCount, 1);
  for (const query of ['', '{ assignments { score } }', '{ assignments {', 'query A{assignments{id}} query B{assignments{title}}']) {
    const bad = await graph({ query }); assert.equal(bad.status, 400); assert.ok(bad.data.errors.length);
  }
  assert.equal((await graph({ query: 'query Q($id:ID!){assignment(id:$id){id}}', variables: {} })).status, 400);
  const large = await graph({ query: '{' + Array.from({ length: 100 }, (_, i) => `a${i}:assignments{id title}`).join(' ') + '}' });
  assert.equal(large.status, 400);
});
