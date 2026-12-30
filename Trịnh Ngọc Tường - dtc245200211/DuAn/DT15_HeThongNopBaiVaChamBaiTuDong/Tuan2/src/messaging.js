const amqp = require('amqplib');
const { setTimeout: delay } = require('node:timers/promises');
const JOBS = 'dt15.grading.jobs.v1';
const RESULTS = 'dt15.grading.results.v1';
const DEAD = 'dt15.grading.dead.v1';
const EVENTS = 'dt15.events.v1';
const SINKS = ['audit','notification'];
async function queues(channel) {
  await channel.assertQueue(DEAD, { durable: true });
  for (const name of [JOBS, RESULTS]) await channel.assertQueue(name, {
    durable: true, arguments: { 'x-dead-letter-exchange': '', 'x-dead-letter-routing-key': DEAD }
  });
  await channel.prefetch(1);
  await channel.assertExchange(EVENTS, 'fanout', { durable: true });
  for (const sink of SINKS) {
    const queue = `dt15.events.${sink}.v1`;
    await channel.assertQueue(queue, { durable: true, arguments: { 'x-dead-letter-exchange': '', 'x-dead-letter-routing-key': DEAD } });
    await channel.bindQueue(queue, EVENTS, '');
  }
}
function publishEvent(channel, event) {
  return new Promise((resolve,reject) => channel.publish(EVENTS,'',Buffer.from(JSON.stringify(event)),
    { persistent:true, contentType:'application/json' }, error => error ? reject(error) : resolve()));
}
function publish(channel, queue, value, headers = {}) {
  return new Promise((resolve, reject) => {
    channel.sendToQueue(queue, Buffer.from(JSON.stringify(value)), {
      persistent: true, contentType: 'application/json', headers
    }, error => error ? reject(error) : resolve());
  });
}
// Một vòng đời kết nối duy nhất; close/error khởi động lại cả channel/consumer.
function supervise(url, setup) {
  const state = { connected: false, stopping: false, connection: null };
  state.done = (async () => {
    while (!state.stopping) {
      let connection;
      try {
        connection = await amqp.connect(url, { timeout: 5000 });
        state.connection = connection;
        connection.on('error', error => console.warn('[AMQP]', error.message));
        const closed = new Promise(resolve => connection.once('close', resolve));
        const channel = await connection.createConfirmChannel();
        channel.on('error', error => console.warn('[AMQP channel]', error.message));
        channel.once('close', () => { if (!state.stopping) connection.close().catch(() => {}); });
        await queues(channel);
        const cleanup = await setup(channel);
        state.connected = true;
        await closed;
        state.connected = false;
        await cleanup?.();
      } catch (error) {
        state.connected = false;
        console.warn('[AMQP reconnect]', error.message);
      } finally {
        state.connected = false;
        if (connection) await connection.close().catch(() => {});
      }
      if (!state.stopping) await delay(2000);
    }
  })();
  state.stop = async () => {
    state.stopping = true;
    await state.connection?.close().catch(() => {});
    await state.done;
  };
  return state;
}
async function dispatchOutbox(pool, channel) {
  const client = await pool.connect();
  try {
    await client.query('BEGIN');
    const rows = (await client.query('SELECT id,submission_id FROM outbox WHERE published_at IS NULL ORDER BY id LIMIT 20 FOR UPDATE SKIP LOCKED')).rows;
    for (const row of rows) {
      await publish(channel, JOBS, { version: 1, submission_id: row.submission_id });
      await client.query('UPDATE outbox SET published_at=CURRENT_TIMESTAMP WHERE id=$1', [row.id]);
    }
    await client.query('COMMIT');
    return rows.length;
  } catch (error) { await client.query('ROLLBACK'); throw error; }
  finally { client.release(); }
}
module.exports = { JOBS, RESULTS, DEAD, EVENTS, SINKS, queues, publish, publishEvent, supervise, dispatchOutbox };
