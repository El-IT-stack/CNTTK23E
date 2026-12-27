const { config, database } = require('./config');
const { supervise, SINKS } = require('./messaging');
const { UUID } = require('./store');
const cfg = config(), pool = database(cfg.databaseUrl);
const broker = supervise(cfg.rabbitUrl, async channel => {
  for (const sink of SINKS) await channel.consume(`dt15.events.${sink}.v1`, async msg => {
    if (!msg) return;
    let event;
    try {
      event = JSON.parse(msg.content.toString('utf8'));
      if (event.version !== 1 || !UUID.test(event.event_id) || !UUID.test(event.submission_id) || event.type !== 'SubmissionGraded') throw new Error('Invalid event contract');
    } catch (e) { console.error('[Invalid event]',e.message); channel.nack(msg,false,false); return; }
    try {
      await pool.query('INSERT INTO activity_events(event_id,sink,submission_id,payload) VALUES($1,$2,$3,$4) ON CONFLICT(event_id,sink) DO NOTHING',
        [event.event_id,sink,event.submission_id,JSON.stringify(event)]);
      channel.ack(msg);
      console.log(JSON.stringify({ sink,eventId:event.event_id,submissionId:event.submission_id }));
    } catch (e) {
      console.error('[Event storage]',e.message);
      await new Promise(resolve => setTimeout(resolve,1000));
      if (broker.connected) channel.nack(msg,false,true);
    }
  }, { noAck:false });
});
async function stop() { await broker.stop(); await pool.end(); }
process.once('SIGINT',stop); process.once('SIGTERM',stop);
