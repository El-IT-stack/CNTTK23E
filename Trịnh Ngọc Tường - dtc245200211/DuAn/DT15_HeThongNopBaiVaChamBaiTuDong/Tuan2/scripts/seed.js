const fs = require('node:fs');
const path = require('node:path');
const bcrypt = require('bcryptjs');
const { database } = require('../src/config');
const teacherId = '11111111-1111-4111-8111-111111111111';
const studentId = '22222222-2222-4222-8222-222222222222';
const assignmentId = n => `a0000000-0000-4000-8000-${String(n).padStart(12, '0')}`;
const topics = [
  ['Tổng quan hệ phân tán và MEP', 'Phân tích ranh giới tiến trình và năm mô hình thông điệp.'],
  ['RESTful API', 'HTTP, tài nguyên, URI, DTO, stateless, status code và tính lũy đẳng.'],
  ['Giao tiếp thời gian thực với SignalR', 'Push, polling, streaming; Hub, Group; kết nối lại và đọc lại REST.'],
  ['REST và GraphQL', 'Schema SDL, query, mutation, resolver; over-fetching, under-fetching, N+1.'],
  ['Giao tiếp nội bộ với gRPC', 'RPC, stub, HTTP/2, Protobuf, bốn kiểu gọi, deadline và hủy.'],
  ['Hàng đợi RabbitMQ và Worker', 'Producer, queue, consumer, ACK/NACK, durable, persistent, prefetch.']
];
// Bài nộp mã nguồn ở mốc này dùng cùng bài tính tổng để kiểm chứng đường đi
// phân tán. Không tuyên bố chấm tự động được chất lượng kiến trúc 6 chủ đề.
async function seed(pool) {
  const hash = await bcrypt.hash('123', 10);
  for (const [id, username, name, code, role] of [
    [teacherId, 'giangvien', 'Giảng viên demo', 'GV001', 'TEACHER'],
    [studentId, 'tuongdtc', 'Trịnh Ngọc Tường', 'DTC245200211', 'STUDENT']
  ]) await pool.query(`INSERT INTO users VALUES($1,$2,$3,$4,$5,$6) ON CONFLICT(username) DO NOTHING`, [id, username, name, code, role, hash]);
  for (let i = 0; i < topics.length; i++) {
    await pool.query(`INSERT INTO assignments(id,week_no,title,description,time_limit_ms) VALUES($1,$2,$3,$4,2000) ON CONFLICT(id) DO NOTHING`,
      [assignmentId(i + 1), i + 1, `Bài ${i + 1}: ${topics[i][0]}`, `${topics[i][1]}\nBộ chấm minh họa: đọc hai số nguyên, in tổng; ví dụ 2 3 → 5.`]);
    for (const [index, input, expected, hidden] of [[1, '2 3', '5', false], [2, '-2 7', '5', false], [3, '0 0', '0', true]]) {
      await pool.query(`INSERT INTO testcases VALUES($1,$2,$3,$4,$5,$6) ON CONFLICT(id) DO NOTHING`,
        [`b0000000-0000-4000-8000-${String((i + 1) * 10 + index).padStart(12, '0')}`, assignmentId(i + 1), input, expected, index === 3 ? 4 : 3, hidden]);
    }
  }
}
if (require.main === module) {
  const pool = database(process.env.DATABASE_URL);
  (async () => {
    const exists = await pool.query("SELECT to_regclass('public.users') AS name");
    if (!exists.rows[0].name) await pool.query(fs.readFileSync(path.join(__dirname, '../src/schema.sql'), 'utf8'));
    await pool.query(fs.readFileSync(path.join(__dirname, '../src/migration-v2.sql'), 'utf8'));
    await seed(pool);
    console.log('Schema ready; demo users: tuongdtc / 123, giangvien / 123');
  })().catch(error => { console.error(error.message); process.exitCode = 1; }).finally(() => pool.end());
}
module.exports = { seed, teacherId, studentId, assignmentId };
