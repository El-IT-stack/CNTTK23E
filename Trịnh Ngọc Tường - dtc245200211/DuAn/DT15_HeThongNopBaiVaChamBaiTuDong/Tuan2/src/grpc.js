const grpc = require('@grpc/grpc-js');
const loader = require('@grpc/proto-loader');
const path = require('node:path');
const definition = loader.loadSync(path.join(__dirname, '../contracts/grading.proto'), {
  keepCase: true, defaults: true, longs: String, enums: String
});
const GradingService = grpc.loadPackageDefinition(definition).dt15.grading.v1.GradingService;
function client(address) { return new GradingService(address, grpc.credentials.createInsecure()); }
function grade(client, job, timeoutMs = 15000, signal) {
  return new Promise((resolve, reject) => {
    let call;
    const cancel = () => call?.cancel();
    if (signal?.aborted) return reject(Object.assign(new Error('Cancelled'), { code: grpc.status.CANCELLED }));
    call = client.gradeSubmission(job, { deadline: new Date(Date.now() + timeoutMs) }, (error, value) => {
      signal?.removeEventListener('abort', cancel);
      error ? reject(error) : resolve(value);
    });
    signal?.addEventListener('abort', cancel, { once: true });
  });
}
function createGrader(run) {
  return require('./grading-service').createGrader(GradingService, run);
}
module.exports = { grpc, client, grade, createGrader, definition };
