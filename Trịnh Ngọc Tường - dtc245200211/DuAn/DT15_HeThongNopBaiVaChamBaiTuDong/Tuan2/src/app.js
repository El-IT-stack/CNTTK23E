const express = require('express');
const jwt = require('jsonwebtoken');
const bcrypt = require('bcryptjs');
const path = require('node:path');
const { createProxyMiddleware } = require('http-proxy-middleware');
const { graphqlHandler } = require('./graphql');
const assignments = require('./assignments');
function createApp({ store, config, broker }) {
  const app = express();
  app.disable('x-powered-by');
  app.use(express.json({ limit: '80kb' }));
  app.use((req, res, next) => { res.set('Cache-Control', 'no-store'); next(); });
  const route = fn => (req, res, next) => Promise.resolve(fn(req, res)).catch(next);
  function auth(req, res, next) {
    try {
      const token = req.headers.authorization?.match(/^Bearer (.+)$/)?.[1];
      const user = jwt.verify(token || '', config.jwtSecret, { algorithms: ['HS256'], issuer: 'dt15', audience: 'dt15-client' });
      if (!user.id || !['TEACHER', 'STUDENT'].includes(user.role)) throw new Error('Invalid identity');
      req.user = user;
      next();
    } catch { res.status(401).json({ code: 'UNAUTHORIZED', message: 'Đăng nhập để tiếp tục' }); }
  }
  app.get('/api/health', route(async (req, res) => {
    let db = false;
    try { await store.pool.query('SELECT 1'); db = true; } catch {}
    res.status(db && broker.connected ? 200 : 503).json({ status: db && broker.connected ? 'UP' : 'DEGRADED', components: { database: db, rabbitmq: broker.connected } });
  }));
  app.post('/api/auth/login', route(async (req, res) => {
    const { username, password } = req.body;
    if (typeof username !== 'string' || typeof password !== 'string') return res.status(400).json({ code: 'INVALID_LOGIN', message: 'Cần username và password' });
    const row = (await store.pool.query('SELECT * FROM users WHERE username=$1', [username.trim().toLowerCase()])).rows[0];
    if (!row || !await bcrypt.compare(password, row.password_hash)) return res.status(401).json({ code: 'INVALID_LOGIN', message: 'Sai tài khoản hoặc mật khẩu' });
    const { password_hash, ...user } = row;
    const token = jwt.sign({ id: user.id, role: user.role }, config.jwtSecret, { expiresIn: '2h', issuer: 'dt15', audience: 'dt15-client' });
    res.json({ user, token });
  }));
  app.use('/api', auth);
  app.get('/api/assignments', route(async (req, res) => res.json(await store.assignments())));
  app.post('/api/assignments', route(async (req, res) => {
    const row = await assignments.create(store, req.user, req.body);
    res.status(201).location(`/api/assignments/${row.id}`).json(row);
  }));
  app.post('/api/assignments/:id/testcases',route(async (req,res) => {
    const row = await assignments.addTestcase(store,req.user,req.params.id,req.body);
    res.status(201).location(`/api/assignments/${req.params.id}`).json(row);
  }));
  app.put('/api/assignments/:id', route(async (req, res) => res.json(await assignments.update(store, req.user, req.params.id, req.body, false))));
  app.patch('/api/assignments/:id', route(async (req, res) => res.json(await assignments.update(store, req.user, req.params.id, req.body, true))));
  app.delete('/api/assignments/:id', route(async (req, res) => {
    await assignments.remove(store, req.user, req.params.id);
    res.sendStatus(204);
  }));
  app.get('/api/events', route(async (req, res) => {
    const rows = await store.pool.query(`SELECT e.event_id,e.sink,e.submission_id,e.payload,e.received_at FROM activity_events e
      JOIN submissions s ON s.id=e.submission_id ${req.user.role === 'TEACHER' ? '' : 'WHERE s.user_id=$1'}
      ORDER BY e.received_at DESC LIMIT 100`, req.user.role === 'TEACHER' ? [] : [req.user.id]);
    res.json({ events: rows.rows });
  }));
  app.get('/api/assignments/:id', route(async (req, res) => {
    const item = await store.assignment(req.params.id);
    if (!item) return res.status(404).json({ code: 'NOT_FOUND', message: 'Không tìm thấy bài tập' });
    const tests = await store.pool.query('SELECT input_data,expected_output FROM testcases WHERE assignment_id=$1 AND is_hidden=false ORDER BY id', [item.id]);
    res.json({ ...item, public_testcases: tests.rows });
  }));
  app.post('/api/assignments/:id/submissions', route(async (req, res) => {
    if (req.user.role !== 'STUDENT') return res.status(403).json({ code: 'FORBIDDEN', message: 'Chỉ sinh viên được nộp bài' });
    if (!req.is('application/json')) return res.status(415).json({ code: 'JSON_REQUIRED', message: 'Content-Type phải là application/json' });
    const { language, source_code } = req.body;
    if (!['PYTHON', 'JAVASCRIPT'].includes(language) || typeof source_code !== 'string' || !source_code.trim() || Buffer.byteLength(source_code,'utf8') > 60000) {
      return res.status(400).json({ code: 'INVALID_SUBMISSION', message: 'Cần mã nguồn (tối đa 60.000 byte UTF-8), language PYTHON hoặc JAVASCRIPT' });
    }
    const assignment = await store.assignment(req.params.id);
    if (!assignment) return res.status(404).json({ code: 'NOT_FOUND', message: 'Không tìm thấy bài tập' });
    const submission = await store.createSubmission(assignment, req.user, language, source_code);
    // 202 có nghĩa DB và outbox đã COMMIT; broker có thể tạm tắt.
    res.status(202).location(submission.statusUrl).json({ submission });
  }));
  app.get('/api/submissions', route(async (req, res) => res.json({ submissions: await store.submissions(req.user) })));
  app.get('/api/submissions/:id', route(async (req, res) => {
    const row = await store.submission(req.params.id, req.user);
    if (!row) return res.status(404).json({ code: 'NOT_FOUND', message: 'Không tìm thấy bài nộp' });
    // Không trả đầu vào/đáp án của testcase ẩn.
    res.json({ submission: row });
  }));
  app.post('/graphql', auth, graphqlHandler(store));
  // Hub hỏi API để kiểm tra chủ bài nộp; không dùng student_code do client tự khai.
  app.get('/internal/submissions/:id/access', auth, route(async (req, res) => {
    if (req.headers['x-internal-key'] !== config.internalKey) return res.sendStatus(403);
    const row = await store.submission(req.params.id, req.user);
    res.sendStatus(row ? 204 : 404);
  }));
  app.get('/internal/teacher/access',auth,(req,res) => res.sendStatus(req.headers['x-internal-key'] === config.internalKey && req.user.role === 'TEACHER' ? 204 : 403));
  app.use(createProxyMiddleware({ pathFilter: '/hubs', target: config.realtimeUrl, changeOrigin: true, ws: true }));
  app.get('/vendor/signalr.js', (req, res) => res.sendFile(require.resolve('@microsoft/signalr/dist/browser/signalr.min.js')));
  app.use(express.static(path.join(__dirname, '../frontend')));
  app.use((req, res) => res.status(404).json({ code: 'NOT_FOUND', message: 'Không có endpoint này' }));
  app.use((error, req, res, next) => {
    if (res.headersSent) return next(error);
    const status = error.status && [400,403,404,409].includes(error.status) ? error.status : error.type === 'entity.parse.failed' ? 400 : error.type === 'entity.too.large' ? 413 : 500;
    if (status === 500) console.error(error);
    res.status(status).json({ code: status === 500 ? 'INTERNAL_ERROR' : error.code || 'INVALID_BODY', message: status === 500 ? 'Không thể xử lý yêu cầu' : error.status ? error.message : 'Body JSON không hợp lệ hoặc quá lớn' });
  });
  return app;
}
module.exports = { createApp };
