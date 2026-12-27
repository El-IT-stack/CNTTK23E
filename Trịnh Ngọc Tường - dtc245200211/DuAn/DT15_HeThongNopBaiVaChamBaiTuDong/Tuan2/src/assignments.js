const { randomUUID } = require('node:crypto');
const { UUID } = require('./store');
function fault(status, code, message) { return Object.assign(new Error(message), { status, code }); }
function teacher(user) { if (user?.role !== 'TEACHER') throw fault(403, 'FORBIDDEN', 'Chỉ giảng viên được sửa đề bài'); }
function validate(data, partial = false) {
  const fields = ['week_no', 'title', 'description', 'time_limit_ms', 'is_open'];
  if (!data || Array.isArray(data) || typeof data !== 'object' || Object.keys(data).some(k => !fields.includes(k))) throw fault(400, 'INVALID_ASSIGNMENT', 'Trường dữ liệu không hợp lệ');
  const valid = {
    week_no: x => Number.isInteger(x) && x > 0 && x <= 52,
    title: x => typeof x === 'string' && x.trim().length > 0 && x.length <= 200,
    description: x => typeof x === 'string' && x.trim().length > 0 && x.length <= 10000,
    time_limit_ms: x => Number.isInteger(x) && x >= 100 && x <= 5000,
    is_open: x => typeof x === 'boolean'
  };
  if (!Object.keys(data).length || fields.some(k => (!partial || k in data) && !valid[k](data[k]))) throw fault(400, 'INVALID_ASSIGNMENT', 'Thiếu hoặc sai dữ liệu đề bài');
  return data;
}
async function create(store, user, data) {
  teacher(user); validate(data);
  try {
    return (await store.pool.query('INSERT INTO assignments(id,week_no,title,description,time_limit_ms,is_open) VALUES($1,$2,$3,$4,$5,$6) RETURNING *', [randomUUID(), data.week_no, data.title.trim(), data.description, data.time_limit_ms, data.is_open])).rows[0];
  } catch (e) { if (e.code === '23505') throw fault(409, 'CONFLICT', 'Tuần này đã có đề bài'); throw e; }
}
async function update(store, user, id, data, partial) {
  teacher(user); validate(data, partial);
  if (!UUID.test(id)) throw fault(404, 'NOT_FOUND', 'Không tìm thấy đề bài');
  const fields = Object.keys(data);
  try {
    // Tên cột đã được kiểm tra allowlist ở validate.
    const row = (await store.pool.query(`UPDATE assignments SET ${fields.map((k, i) => `${k}=$${i + 1}`).join(',')} WHERE id=$${fields.length + 1} RETURNING *`, [...fields.map(k => data[k]), id])).rows[0];
    if (!row) throw fault(404, 'NOT_FOUND', 'Không tìm thấy đề bài');
    return row;
  } catch (e) { if (e.code === '23505') throw fault(409, 'CONFLICT', 'Tuần này đã có đề bài'); throw e; }
}
async function remove(store, user, id) {
  teacher(user);
  if (!UUID.test(id)) throw fault(404, 'NOT_FOUND', 'Không tìm thấy đề bài');
  const client = await store.pool.connect();
  try {
    await client.query('BEGIN');
    const existing = (await client.query('SELECT id FROM assignments WHERE id=$1 FOR UPDATE', [id])).rows[0];
    if (!existing) throw fault(404, 'NOT_FOUND', 'Không tìm thấy đề bài');
    if ((await client.query('SELECT id FROM submissions WHERE assignment_id=$1 LIMIT 1', [id])).rows.length) throw fault(409, 'CONFLICT', 'Đề bài đã có bài nộp; chỉ có thể đóng nhận bài');
    await client.query('DELETE FROM testcases WHERE assignment_id=$1', [id]);
    await client.query('DELETE FROM assignments WHERE id=$1', [id]);
    await client.query('COMMIT');
  } catch (e) { await client.query('ROLLBACK'); if (e.code === '23503') throw fault(409, 'CONFLICT', 'Đề bài đang được sử dụng'); throw e; }
  finally { client.release(); }
}
async function addTestcase(store,user,id,data) {
  teacher(user);
  if (!UUID.test(id)) throw fault(404,'NOT_FOUND','Không tìm thấy đề bài');
  if (typeof data.input_data !== 'string' || data.input_data.length > 8000 || typeof data.expected_output !== 'string' || data.expected_output.length > 8000 ||
      !Number.isFinite(data.score_weight) || data.score_weight <= 0 || data.score_weight > 100 || typeof data.is_hidden !== 'boolean') throw fault(400,'INVALID_TESTCASE','Sai dữ liệu testcase');
  const client = await store.pool.connect();
  try {
    await client.query('BEGIN');
    const existing = (await client.query('SELECT id FROM assignments WHERE id=$1 FOR UPDATE',[id])).rows[0];
    if (!existing) throw fault(404,'NOT_FOUND','Không tìm thấy đề bài');
    if ((await client.query('SELECT id FROM submissions WHERE assignment_id=$1 LIMIT 1',[id])).rows.length) throw fault(409,'CONFLICT','Đề đã có bài nộp; không thay đổi bộ test');
    const count = (await client.query('SELECT COUNT(*) AS count FROM testcases WHERE assignment_id=$1',[id])).rows[0];
    if (Number(count.count) >= 20) throw fault(409,'CONFLICT','Tối đa 20 testcase');
    const row = (await client.query('INSERT INTO testcases VALUES($1,$2,$3,$4,$5,$6) RETURNING *',[randomUUID(),id,data.input_data,data.expected_output,data.score_weight,data.is_hidden])).rows[0];
    await client.query('COMMIT'); return row;
  } catch (e) { await client.query('ROLLBACK'); throw e; } finally { client.release(); }
}
module.exports = { create, update, remove, addTestcase, fault };
