const $ = id => document.getElementById(id);
let session, hub, selected, refreshing = false, disposed = false;
let editing = null;
const watched = new Set();
function message(text, error = false) { $('message').textContent = text; $('message').className = error ? 'error' : ''; }
async function request(url, options = {}) {
  const response = await fetch(url, { ...options, headers: { 'Content-Type': 'application/json', ...(session ? { Authorization: `Bearer ${session.token}` } : {}), ...options.headers }, signal: AbortSignal.timeout(10000) });
  const data = response.status === 204 ? null : await response.json();
  if (!response.ok) throw new Error(data.message || data.errors?.map(e => e.message).join('; ') || `HTTP ${response.status}`);
  if (data?.errors?.length) throw new Error(data.errors.map(e=>e.message).join('; '));
  return data;
}
async function loadAssignments() {
  const result = await request('/graphql', { method: 'POST', body: JSON.stringify({ query: '{ assignments { id title weekNo submissionCount } }' }) });
  if (result.errors?.length) throw new Error(result.errors.map(e => e.message).join('; '));
  $('assignments').replaceChildren();
  for (const a of result.data.assignments) {
    const button = document.createElement('button');
    button.className = 'assignment';
    button.textContent = a.title;
    const small = document.createElement('small');
    small.textContent = `${a.submissionCount} lượt nộp ${session.user.role === 'TEACHER' ? 'trong lớp' : 'của bạn'}`;
    button.append(small);
    button.onclick = async () => {
      try {
        const detail = await request(`/api/assignments/${a.id}`);
        selected = a.id;
        document.querySelectorAll('.assignment').forEach(b => b.classList.remove('selected'));
        button.classList.add('selected');
        $('assignmentTitle').textContent = a.title;
        $('description').textContent = detail.description;
        $('examples').textContent = detail.public_testcases.map(t => `${t.input_data} → ${t.expected_output}`).join('\n');
        $('submit').disabled = session.user.role !== 'STUDENT';
        if (session.user.role === 'TEACHER') {
          editing=detail.id; $('editWeek').value=detail.week_no; $('editTitle').value=detail.title;
          $('editDescription').value=detail.description; $('editTime').value=detail.time_limit_ms; $('editOpen').value=String(detail.is_open);
        }
      } catch (error) { message(error.message, true); }
    };
    $('assignments').append(button);
  }
}
async function snapshot(id) {
  const data = await request(`/api/submissions/${id}`);
  if (['COMPLETED', 'ERROR'].includes(data.submission.status)) {
    watched.delete(id);
    if (hub?.state === signalR.HubConnectionState.Connected) await hub.invoke('UnwatchSubmission', id).catch(() => {});
  }
  return data;
}
async function watch(id) {
  watched.add(id);
  if (hub?.state === signalR.HubConnectionState.Connected) await hub.invoke('WatchSubmission', id);
  // Đọc SAU khi join: tránh mất sự kiện khi worker chấm xong trước lúc vào nhóm.
  await snapshot(id);
}
async function loadSubmissions() {
  const { submissions } = await request('/api/submissions');
  $('submissions').replaceChildren();
  for (const s of submissions) {
    const row = document.createElement('tr');
    for (const value of [s.id.slice(0, 8), s.status, s.verdict, `${s.total_score}/${s.max_score}`]) {
      const cell = document.createElement('td'); cell.textContent = value; row.append(cell);
    }
    const cell = document.createElement('td'), button = document.createElement('button');
    button.textContent = 'Chi tiết'; button.className = 'secondary';
    button.onclick = async () => {
      try { $('details').textContent = JSON.stringify(await snapshot(s.id), null, 2); $('details').hidden = false; }
      catch (error) { message(error.message, true); }
    };
    cell.append(button); row.append(cell); $('submissions').append(row);
    if (!['COMPLETED', 'ERROR'].includes(s.status)) {
      try { await watch(s.id); } catch (error) { console.warn(error.message); }
    }
  }
}
async function refresh() {
  if (!session || refreshing) return;
  refreshing = true;
  try { await Promise.all([loadAssignments(), loadSubmissions(), loadEvents()]); }
  catch (error) { message(error.message, true); }
  finally { refreshing = false; }
}
async function realtime() {
  disposed = false;
  hub = new signalR.HubConnectionBuilder().withUrl('/hubs/submissions', { accessTokenFactory: () => session?.token || '' }).withAutomaticReconnect().build();
  hub.on('SubmissionStatusChanged', () => refresh());
  hub.on('MaintenanceAnnouncement',data=>message(`Thông báo: ${data.text}`));
  hub.onreconnecting(() => { $('connection').textContent = 'Đang kết nối lại…'; });
  hub.onreconnected(async () => {
    $('connection').textContent = 'SignalR đã kết nối';
    for (const id of [...watched]) await watch(id).catch(error => console.warn(error.message));
    await refresh();
  });
  async function start() {
    if (disposed) return;
    try { await hub.start(); $('connection').textContent = 'SignalR đã kết nối'; await refresh(); }
    catch { $('connection').textContent = 'Đang chờ SignalR…'; if (!disposed) setTimeout(start, 5000); }
  }
  hub.onclose(() => { if (!disposed) void start(); });
  await start();
}
$('loginForm').onsubmit = async event => {
  event.preventDefault();
  try {
    session = await request('/api/auth/login', { method: 'POST', body: JSON.stringify({ username: $('username').value, password: $('password').value }) });
    $('login').hidden = true; $('workspace').hidden = false;
    $('identity').textContent = `${session.user.full_name} · ${session.user.role}`;
    $('teacherPanel').hidden=session.user.role !== 'TEACHER';
    message('Đăng nhập thành công');
    await refresh(); void realtime();
  } catch (error) { message(error.message, true); }
};
$('submissionForm').onsubmit = async event => {
  event.preventDefault();
  if (!selected) return;
  $('submit').disabled = true;
  try {
    const data = await request(`/api/assignments/${selected}/submissions`, { method: 'POST', body: JSON.stringify({ language: $('language').value, source_code: $('source').value }) });
    message(`Đã nhận bài ${data.submission.id}. Bài được lưu và đang chờ chấm.`);
    await watch(data.submission.id).catch(error => console.warn(error.message)); await refresh();
  } catch (error) { message(error.message, true); }
  finally { $('submit').disabled = false; }
};
$('language').onchange = () => {
  $('source').value = $('language').value === 'PYTHON' ? 'import sys\na, b = map(int, sys.stdin.read().split())\nprint(a + b)' : "const fs = require('fs');\nconst [a,b] = fs.readFileSync(0,'utf8').trim().split(/\\s+/).map(Number);\nconsole.log(a+b);";
};
$('refresh').onclick = refresh;
$('logout').onclick = async () => { disposed = true; await hub?.stop(); session = null; watched.clear(); location.reload(); };
// Đối soát thưa để khôi phục cả khi push bị lỡ mà kết nối vẫn còn mở.
setInterval(() => { if (session && watched.size) void refresh(); }, 15000);
document.addEventListener('visibilitychange', () => { if (!document.hidden) void refresh(); });
async function loadEvents() {
  const data=await request('/api/events');
  $('eventList').textContent=data.events.length ? data.events.map(e=>`${e.sink} · ${e.submission_id.slice(0,8)} · ${e.payload.verdict}`).join('\n') : 'Chưa có thông báo.';
}
$('newAssignment').onclick=()=>{editing=null; $('assignmentEditor').reset();};
$('assignmentEditor').onsubmit=async event=>{
  event.preventDefault();
  const input={week_no:Number($('editWeek').value),title:$('editTitle').value,description:$('editDescription').value,time_limit_ms:Number($('editTime').value),is_open:$('editOpen').value==='true'};
  try {
    if(editing) await request(`/api/assignments/${editing}`,{method:'PUT',body:JSON.stringify(input)});
    else {
      const data=await request('/graphql',{method:'POST',body:JSON.stringify({query:'mutation New($input:AssignmentInput!){createAssignment(input:$input){id}}',variables:{input}})});
      editing=data.data.createAssignment.id;
    }
    message('Đã lưu đề bài.'); await refresh();
  } catch(error) { message(error.message,true); }
};
$('toggleAssignment').onclick=async()=>{
  if(!editing) return message('Chọn đề trước.',true);
  try { await request('/graphql',{method:'POST',body:JSON.stringify({query:'mutation Toggle($id:ID!,$open:Boolean!){setAssignmentOpen(id:$id,isOpen:$open){isOpen}}',variables:{id:editing,open:$('editOpen').value!=='true'}})});
    $('editOpen').value=$('editOpen').value==='true'?'false':'true'; message('Đã đổi trạng thái đề bài.'); await refresh();
  } catch(error) { message(error.message,true); }
};
$('deleteAssignment').onclick=async()=>{
  if(!editing) return message('Chọn đề trước.',true);
  if(!confirm('Xóa đề đang chọn nếu chưa có bài nộp?')) return;
  try { await request(`/api/assignments/${editing}`,{method:'DELETE'}); editing=null; $('assignmentEditor').reset(); await refresh(); message('Đã xóa đề bài.'); }
  catch(error) { message(error.message,true); }
};
$('testcaseEditor').onsubmit=async event=>{
  event.preventDefault(); if(!editing) return message('Chọn hoặc lưu đề trước.',true);
  try { await request(`/api/assignments/${editing}/testcases`,{method:'POST',body:JSON.stringify({input_data:$('testInput').value,expected_output:$('testOutput').value,score_weight:Number($('testWeight').value),is_hidden:$('testHidden').value==='true'})}); message('Đã thêm testcase.'); }
  catch(error) { message(error.message,true); }
};
$('announcementForm').onsubmit=async event=>{
  event.preventDefault(); try { await hub.invoke('AnnounceMaintenance',$('announcement').value); }
  catch(error) { message(error.message,true); }
};
