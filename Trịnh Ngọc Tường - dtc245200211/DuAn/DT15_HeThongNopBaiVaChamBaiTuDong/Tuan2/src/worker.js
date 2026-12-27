const { randomUUID } = require('node:crypto');
const { config, database } = require('./config');
const { Store, UUID } = require('./store');
const { supervise, publish, JOBS, RESULTS } = require('./messaging');
const { client, grade, grpc } = require('./grpc');
const cfg = config();
const pool = database(cfg.databaseUrl);
const store = new Store(pool);
const grading = client(cfg.grpcAddress);
const workerId = `worker-${randomUUID().slice(0, 8)}`;
const shutdown = new AbortController();
const broker = supervise(cfg.rabbitUrl, async channel => {
  await channel.consume(JOBS, async msg => {
    if (!msg) return;
    let jobId;
    try {
      const message = JSON.parse(msg.content.toString('utf8'));
      if (message.version !== 1 || !UUID.test(message.submission_id)) throw new Error('Invalid job contract');
      jobId = message.submission_id;
    } catch (error) { console.error('[Dead job]', error.message); channel.nack(msg, false, false); return; }
    try {
      const job = await store.job(jobId);
      if (!job || ['COMPLETED', 'ERROR'].includes(job.status)) { channel.ack(msg); return; }
      console.log(JSON.stringify({ workerId, submissionId: jobId, redelivered: msg.fields.redelivered }));
      const result = await grade(grading, job, Math.min(120000, job.testcases.length * (job.time_limit_ms + 3000) + 3000), shutdown.signal);
      // Publisher confirm kết quả trước ACK công việc. Có thể giao lại, không hứa exactly-once.
      await publish(channel, RESULTS, result);
      channel.ack(msg);
    } catch (error) {
      if (shutdown.signal.aborted) return; // Đóng connection sẽ trả việc chưa ACK về Ready.
      const attempt = Number(msg.properties.headers?.attempt || 0);
      console.error(JSON.stringify({ workerId, submissionId: jobId, attempt, error: error.message }));
      try {
        if (attempt < 3 && error.code !== grpc.status.INVALID_ARGUMENT) {
          await new Promise(resolve => setTimeout(resolve, 1000 * (attempt + 1)));
          await publish(channel, JOBS, { version: 1, submission_id: jobId }, { attempt: attempt + 1 });
          channel.ack(msg);
        } else {
          await publish(channel, RESULTS, { submission_id: jobId, verdict: 'SYSTEM_ERROR', total_score: 0, details: [] });
          channel.nack(msg, false, false);
        }
      } catch (publishError) {
        console.error('[Retry publish failed]', publishError.message);
        await channel.close().catch(() => {}); // Việc gốc chưa ACK được broker giao lại.
      }
    }
  }, { noAck: false });
});
async function stop() { shutdown.abort(); await broker.stop(); grading.close(); await pool.end(); }
process.once('SIGTERM', stop);
process.once('SIGINT', stop);
