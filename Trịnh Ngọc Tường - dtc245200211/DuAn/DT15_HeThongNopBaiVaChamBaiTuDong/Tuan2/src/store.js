const { randomUUID } = require('node:crypto');
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const publicColumns = 'id,assignment_id,user_id,language,status,verdict,total_score,max_score,created_at,updated_at';
class Store {
  constructor(pool) { this.pool = pool; }
  async assignments() {
    return (await this.pool.query('SELECT id,week_no,title,description,time_limit_ms,is_open FROM assignments ORDER BY week_no')).rows;
  }
  async assignment(id) {
    if (!UUID.test(id)) return null;
    return (await this.pool.query('SELECT * FROM assignments WHERE id=$1', [id])).rows[0];
  }
  async submission(id, user) {
    if (!UUID.test(id)) return null;
    const row = (await this.pool.query(`SELECT ${publicColumns} FROM submissions WHERE id=$1`, [id])).rows[0];
    if (!row || (user.role !== 'TEACHER' && row.user_id !== user.id)) return null;
    row.details = (await this.pool.query('SELECT testcase_id,status,actual_output,execution_time_ms FROM submission_details WHERE submission_id=$1 ORDER BY testcase_id', [id])).rows;
    return row;
  }
  async submissions(user) {
    const where = user.role === 'TEACHER' ? '' : ' WHERE user_id=$1';
    return (await this.pool.query(`SELECT ${publicColumns} FROM submissions${where} ORDER BY created_at DESC LIMIT 100`, user.role === 'TEACHER' ? [] : [user.id])).rows;
  }
  async counts(user) {
    return (await this.pool.query(`SELECT assignment_id,COUNT(*) AS count FROM submissions${user.role === 'TEACHER' ? '' : ' WHERE user_id=$1'} GROUP BY assignment_id`, user.role === 'TEACHER' ? [] : [user.id])).rows;
  }
  // Cùng transaction: không thể lưu bài mà quên lưu công việc cần gửi.
  async createSubmission(assignment, user, language, sourceCode) {
    const client = await this.pool.connect();
    const id = randomUUID();
    try {
      await client.query('BEGIN');
      const current = (await client.query('SELECT is_open FROM assignments WHERE id=$1 FOR SHARE', [assignment.id])).rows[0];
      if (!current) throw Object.assign(new Error('Không tìm thấy đề bài'), { status: 404, code: 'NOT_FOUND' });
      if (!current.is_open) throw Object.assign(new Error('Đề bài đã đóng nhận bài'), { status: 409, code: 'ASSIGNMENT_CLOSED' });
      if (!(await client.query('SELECT id FROM testcases WHERE assignment_id=$1 LIMIT 1',[assignment.id])).rows.length) throw Object.assign(new Error('Đề bài chưa có testcase'),{status:409,code:'NO_TESTCASES'});
      await client.query(`INSERT INTO submissions(id,assignment_id,user_id,language,source_code,max_score)
        VALUES($1,$2,$3,$4,$5,(SELECT COALESCE(SUM(score_weight),0) FROM testcases WHERE assignment_id=$2))`,
      [id, assignment.id, user.id, language, sourceCode]);
      await client.query('INSERT INTO outbox(id,submission_id) VALUES($1,$2)', [randomUUID(), id]);
      await client.query('COMMIT');
      return { id, assignment_id: assignment.id, status: 'PENDING', statusUrl: `/api/submissions/${id}` };
    } catch (error) { await client.query('ROLLBACK'); throw error; }
    finally { client.release(); }
  }
  async job(id) {
    if (!UUID.test(id)) return null;
    const row = (await this.pool.query(`SELECT s.*,a.time_limit_ms FROM submissions s JOIN assignments a ON a.id=s.assignment_id WHERE s.id=$1`, [id])).rows[0];
    if (!row) return null;
    row.submission_id = row.id;
    row.testcases = (await this.pool.query('SELECT id,input_data AS input,expected_output AS expected,score_weight AS weight FROM testcases WHERE assignment_id=$1 ORDER BY id', [row.assignment_id])).rows;
    return row;
  }
  // Khóa hàng và transaction bảo vệ khi RabbitMQ giao lại cùng kết quả.
  async saveResult(result) {
    const client = await this.pool.connect();
    try {
      await client.query('BEGIN');
      const sub = (await client.query('SELECT status FROM submissions WHERE id=$1 FOR UPDATE', [result.submission_id])).rows[0];
      if (!sub) throw new Error('Unknown submission');
      if (!['COMPLETED', 'ERROR'].includes(sub.status)) {
        await client.query(`UPDATE submissions SET status=$1,verdict=$2,total_score=$3,updated_at=CURRENT_TIMESTAMP WHERE id=$4`,
          [result.verdict === 'SYSTEM_ERROR' ? 'ERROR' : 'COMPLETED', result.verdict, result.total_score, result.submission_id]);
        for (const d of result.details) {
          await client.query(`INSERT INTO submission_details(submission_id,testcase_id,status,actual_output,execution_time_ms)
            VALUES($1,$2,$3,$4,$5) ON CONFLICT(submission_id,testcase_id) DO NOTHING`,
          [result.submission_id, d.testcase_id, d.status, d.actual_output, d.execution_time_ms]);
        }
      }
      await client.query('COMMIT');
    } catch (error) { await client.query('ROLLBACK'); throw error; }
    finally { client.release(); }
  }
}
module.exports = { Store, UUID };
