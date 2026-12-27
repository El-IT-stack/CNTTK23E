const { Pool } = require('pg');
function config(env = process.env) {
  for (const name of ['DATABASE_URL', 'RABBITMQ_URL', 'JWT_SECRET', 'INTERNAL_KEY']) {
    if (!env[name]) throw new Error(`Missing configuration: ${name}`);
  }
  if (env.JWT_SECRET.length < 32) throw new Error('JWT_SECRET must contain at least 32 characters');
  return {
    databaseUrl: env.DATABASE_URL, rabbitUrl: env.RABBITMQ_URL,
    jwtSecret: env.JWT_SECRET, internalKey: env.INTERNAL_KEY,
    grpcAddress: env.GRADER_ADDRESS || 'localhost:5101',
    realtimeUrl: env.REALTIME_URL || 'http://localhost:5102',
    port: Number(env.PORT || 5000)
  };
}
function database(url) {
  return new Pool({ connectionString: url, connectionTimeoutMillis: 3000, statement_timeout: 10000 });
}
module.exports = { config, database };
