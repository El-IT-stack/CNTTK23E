const { config, database } = require('./config');
const { Store, UUID } = require('./store');
const { createApp } = require('./app');
const { supervise, dispatchOutbox, publishEvent, RESULTS } = require('./messaging');
const { setTimeout: delay } = require('node:timers/promises');
const cfg = config();
const pool = database(cfg.databaseUrl);
const store = new Store(pool);
const broker = supervise(cfg.rabbitUrl, async channel => {
  let busy = false;
  const timer = setInterval(async () => {
    if (busy) return;
    busy = true;
    try { await dispatchOutbox(pool, channel); }
    catch (error) { console.warn('[Outbox]', error.message); }
    finally { busy = false; }
  }, 500);
  await channel.consume(RESULTS, async msg => {
    if (!msg) return;
    let result;
    try {
      result = JSON.parse(msg.content.toString('utf8'));
      if (!UUID.test(result.submission_id) || !Array.isArray(result.details) || !Number.isFinite(result.total_score) || result.total_score < 0 ||
        !['ACCEPTED', 'PARTIALLY_ACCEPTED', 'WRONG_ANSWER', 'SYSTEM_ERROR'].includes(result.verdict) ||
        result.details.some(d => !UUID.test(d.testcase_id) || typeof d.actual_output !== 'string' || !Number.isInteger(d.execution_time_ms) || d.execution_time_ms < 0)) throw new Error('Invalid result contract');
    } catch (error) { console.error('[Dead result]', error.message); channel.nack(msg, false, false); return; }
    try {
      await store.saveResult(result);
      // Fanout: hai queue độc lập đều nhận cùng sự kiện, khác với chia việc jobs.
      await publishEvent(channel, { version:1, event_id:result.submission_id, submission_id:result.submission_id,
        type:'SubmissionGraded', verdict:result.verdict, total_score:result.total_score });
      // DB là nguồn sự thật. Lỗi push không được hoàn tác điểm đã ghi.
      try {
        const response = await fetch(`${cfg.realtimeUrl}/internal/events`, {
          method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Internal-Key': cfg.internalKey },
          body: JSON.stringify({ submissionId: result.submission_id, status: result.verdict === 'SYSTEM_ERROR' ? 'ERROR' : 'COMPLETED', updatedAt: new Date().toISOString() }),
          signal: AbortSignal.timeout(3000)
        });
        if (!response.ok) throw new Error(`SignalR relay HTTP ${response.status}`);
      } catch (error) { console.warn('[Push missed; recover via REST]', error.message); }
      channel.ack(msg);
    } catch (error) {
      console.error('[Result persistence]', error.message);
      await delay(1000);
      if (broker.connected) channel.nack(msg, false, true);
    }
  }, { noAck: false });
  return () => clearInterval(timer);
});
const server = createApp({ store, config: cfg, broker }).listen(cfg.port, () => console.log(`DT15 API http://localhost:${cfg.port}`));
async function stop() {
  server.close();
  server.closeAllConnections();
  await broker.stop();
  await pool.end();
}
process.once('SIGTERM', stop);
process.once('SIGINT', stop);
