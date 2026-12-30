const fs = require('node:fs');
const path = require('node:path');
const { newDb } = require('pg-mem');
const { Store } = require('../src/store');
const { createApp } = require('../src/app');
const { seed } = require('../scripts/seed');
const jwt = require('jsonwebtoken');
const cfg = { jwtSecret: 'test-secret-longer-than-32-characters', internalKey: 'test-key', realtimeUrl: 'http://127.0.0.1:15102' };
async function fixture() {
  const db = newDb();
  db.public.none(fs.readFileSync(path.join(__dirname, '../src/schema.sql'), 'utf8'));
  const adapter = db.adapters.createPg();
  const pool = new adapter.Pool();
  await seed(pool);
  const store = new Store(pool);
  const app = createApp({ store, config: cfg, broker: { connected: false } });
  const server = app.listen(0, '127.0.0.1');
  await new Promise(resolve => server.once('listening', resolve));
  const url = `http://127.0.0.1:${server.address().port}`;
  const token = user => jwt.sign(user, cfg.jwtSecret, { issuer: 'dt15', audience: 'dt15-client', expiresIn: '1h' });
  async function call(route, { user, body, method = 'GET', headers = {} } = {}) {
    const response = await fetch(url + route, { method, headers: { ...(user ? { Authorization: `Bearer ${token(user)}` } : {}), ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}), ...headers }, body: body === undefined ? undefined : JSON.stringify(body) });
    return { status: response.status, location: response.headers.get('location'), data: response.status === 204 ? null : await response.json() };
  }
  return { db, pool, store, url, call, token, close: async () => { await new Promise(resolve => { server.close(resolve); server.closeAllConnections(); }); await pool.end(); } };
}
module.exports = { fixture, cfg };
