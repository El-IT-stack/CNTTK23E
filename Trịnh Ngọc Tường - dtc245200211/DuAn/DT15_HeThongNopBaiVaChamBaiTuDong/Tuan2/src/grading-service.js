const grpc = require('@grpc/grpc-js');
function rpcError(code, message) { return Object.assign(new Error(message), { code }); }
async function gradeRequest(run, req, signal, progress = async () => {}) {
  if (!req.submission_id || !['PYTHON', 'JAVASCRIPT'].includes(req.language) || !req.source_code?.trim() ||
    Buffer.byteLength(req.source_code,'utf8') > 60000 || !req.testcases?.length || req.testcases.length > 20 || req.time_limit_ms < 100 || req.time_limit_ms > 5000 ||
    req.testcases.some(t => !t.id || !Number.isFinite(t.weight) || t.weight < 0)) {
    throw rpcError(grpc.status.INVALID_ARGUMENT, 'Invalid grading request');
  }
  const details = [];
  let total = 0;
  for (const tc of req.testcases) {
    if (signal.aborted) throw rpcError(grpc.status.CANCELLED, 'Cancelled');
    let result;
    try { result = await run(req, tc, signal); }
    catch { throw rpcError(grpc.status.UNAVAILABLE, 'Grading runtime unavailable'); }
    if (signal.aborted) throw rpcError(grpc.status.CANCELLED, 'Cancelled');
    const passed = result.status === 'SUCCESS' && result.output.trim() === tc.expected.trim();
    if (passed) total += tc.weight;
    const detail = { testcase_id: tc.id, status: passed ? 'PASSED' : result.status === 'SUCCESS' ? 'FAILED' : result.status,
      actual_output: Buffer.from(result.output,'utf8').subarray(0,4096).toString('utf8'), execution_time_ms: result.elapsedMs };
    details.push(detail);
    await progress({ submission_id: req.submission_id, completed: details.length, total: req.testcases.length, testcase: detail });
  }
  const passed = details.filter(d => d.status === 'PASSED').length;
  return { submission_id: req.submission_id, verdict: passed === details.length ? 'ACCEPTED' : passed ? 'PARTIALLY_ACCEPTED' : 'WRONG_ANSWER', total_score: total, details };
}
function write(call, value) {
  if (call.cancelled) return Promise.reject(rpcError(grpc.status.CANCELLED, 'Cancelled'));
  if (call.write(value)) return Promise.resolve();
  return new Promise((resolve, reject) => {
    const clear = () => { call.off('drain', ready); call.off('cancelled', cancel); call.off('error', fail); };
    const ready = () => { clear(); resolve(); };
    const cancel = () => { clear(); reject(rpcError(grpc.status.CANCELLED, 'Cancelled')); };
    const fail = e => { clear(); reject(e); };
    call.once('drain', ready); call.once('cancelled', cancel); call.once('error', fail);
  });
}
function createGrader(GradingService, run) {
  const server = new grpc.Server({ 'grpc.max_receive_message_length': 2 * 1024 * 1024 });
  const controller = call => { const c = new AbortController(); call.on('cancelled', () => c.abort()); return c; };
  const error = e => ({ code: e.code || grpc.status.INTERNAL, message: e.code ? e.message : 'Grading failed' });
  function consume(call,process,complete,fail) {
    let chain=Promise.resolve(), count=0, failed=false;
    const reject=e=>{if(!failed){failed=true;fail(error(e));}};
    call.on('error',reject);
    call.on('data',req=>{
      if(++count>20) return reject(rpcError(grpc.status.RESOURCE_EXHAUSTED,'At most 20 jobs per stream'));
      call.pause();
      chain=chain.then(()=>failed||call.cancelled ? undefined : process(req)).then(()=>{if(!failed)call.resume();}).catch(reject);
    });
    // Half-close kết thúc chiều request; đợi việc đang chạy trước khi gửi status.
    call.on('end',()=>{chain.then(()=>{if(!failed&&!call.cancelled)complete();}).catch(reject);});
  }
  server.addService(GradingService.service, {
    gradeSubmission: async (call, callback) => {
      const c = controller(call);
      try { const result = await gradeRequest(run, call.request, c.signal); if (!c.signal.aborted) callback(null, result); }
      catch (e) { if (!c.signal.aborted) callback(error(e)); }
    },
    gradeSubmissionProgress: async call => {
      const c = controller(call);
      try { await gradeRequest(run, call.request, c.signal, value => write(call, value)); if (!c.signal.aborted) call.end(); }
      catch (e) { if (!c.signal.aborted) call.emit('error',error(e)); }
    },
    gradeBatch: (call, callback) => {
      const c = controller(call), results = [];
      consume(call,async req=>results.push(await gradeRequest(run,req,c.signal)),
        ()=>callback(null,{results}),e=>{if(!c.signal.aborted)callback(e);});
    },
    gradeSession: call => {
      const c = controller(call);
      consume(call,async req=>{
        await write(call,await gradeRequest(run,req,c.signal));
      },()=>call.end(),e=>{if(!c.signal.aborted)call.emit('error',e);});
    }
  });
  return server;
}
module.exports = { createGrader };
