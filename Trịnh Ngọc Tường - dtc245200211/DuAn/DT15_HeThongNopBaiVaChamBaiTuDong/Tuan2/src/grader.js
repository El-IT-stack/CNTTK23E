const { grpc, createGrader } = require('./grpc');
const { runTestcase } = require('./sandbox');
const server = createGrader(runTestcase);
server.bindAsync(process.env.GRPC_LISTEN || '0.0.0.0:5101', grpc.ServerCredentials.createInsecure(), (error, port) => {
  if (error) { console.error(error); process.exitCode = 1; }
  else console.log(`GradingService HTTP/2 listening on ${port}`);
});
process.once('SIGTERM', () => server.forceShutdown());
process.once('SIGINT', () => server.forceShutdown());
