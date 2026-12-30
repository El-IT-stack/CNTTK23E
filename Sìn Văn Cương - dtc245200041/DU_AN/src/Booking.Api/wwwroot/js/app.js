const App = (() => {
  const state = {
    token: localStorage.getItem('antam_token') || '',
    user: JSON.parse(localStorage.getItem('antam_user') || 'null'),
    hubUrl: 'http://localhost:5202/hubs/queue',
    hub: null,
    activeTab: 'booking',
    authMode: 'login',
    specialties: [],
    clinics: [],
    doctors: [],
    selectedSpecialty: '',
    selectedDate: '',
    selectedDoctorId: null,
    selectedSlotId: null,
    selectedSlotRange: '',
    slots: [],
    queues: [],
    latestAppointmentId: localStorage.getItem('antam_last_app_id') || '',
    latestAppointment: null
  };

  const todayIso = (offset = 0) => {
    const d = new Date();
    d.setDate(d.getDate() + offset);
    return d.toISOString().slice(0, 10);
  };

  const formatShortDate = (iso) => {
    const [, m, d] = iso.split('-');
    return `${d}/${m}`;
  };

  const nowTime = () => new Date().toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' });

  const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({
    '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
  }[c]));

  const statusMeta = {
    PendingQueue: { label: 'Chờ cấp số', cls: 'badge-warning' },
    Queued: { label: 'Đang chờ khám', cls: 'badge-info' },
    Waiting: { label: 'Đang chờ khám', cls: 'badge-info' },
    CheckedIn: { label: 'Đã tiếp nhận', cls: 'badge-info' },
    Called: { label: 'Đang mời vào', cls: 'badge-warning' },
    Serving: { label: 'Đang phục vụ', cls: 'badge-success' },
    Completed: { label: 'Hoàn thành', cls: 'badge-success' },
    Skipped: { label: 'Bỏ lượt', cls: 'badge-muted' },
    Cancelled: { label: 'Đã hủy', cls: 'badge-danger' }
  };

  const badgeHtml = (st) => {
    const m = statusMeta[st] || { label: st, cls: 'badge-muted' };
    return `<span class="badge ${m.cls}">${esc(m.label)}</span>`;
  };

  function toast(msg, type = 'info') {
    const root = document.getElementById('toast-root');
    const el = document.createElement('div');
    el.className = `toast toast-${type}`;
    el.textContent = msg;
    root.appendChild(el);
    setTimeout(() => el.remove(), 4200);
  }

  async function api(path, options = {}) {
    const headers = { 'Content-Type': 'application/json', ...(options.headers || {}) };
    if (state.token) headers.Authorization = `Bearer ${state.token}`;
    const res = await fetch(path, { ...options, headers });
    if (res.status === 204) return null;
    const text = await res.text();
    let data = null;
    try { data = text ? JSON.parse(text) : null; } catch { data = text; }
    if (!res.ok) throw new Error(data?.message || data?.Message || `Lỗi HTTP ${res.status}`);
    return data;
  }

  async function graphql(query, variables = {}) {
    const res = await api('/graphql', { method: 'POST', body: JSON.stringify({ query, variables }) });
    if (res?.errors?.length) throw new Error(res.errors[0].message);
    return res.data;
  }

  // =========================================================================
  // KHỞI TẠO & SIGNALR THỜI GIAN THỰC (Chương 3)
  // =========================================================================
  async function init() {
    state.selectedDate = todayIso(0);
    renderAuthUi();
    renderDateStrip();

    try {
      const cfg = await api('/api/config');
      if (cfg?.notificationHubUrl) state.hubUrl = cfg.notificationHubUrl;
    } catch { /* fallback default */ }

    await Promise.all([loadCatalog(), loadQueues()]);
    if (state.latestAppointmentId) {
      await fetchLatestAppointment(state.latestAppointmentId);
    }
    await connectSignalR();

    document.getElementById('admin-slot-date').value = todayIso(0);
  }

  function setRealtimeState(mode, text) {
    const dot = document.getElementById('rt-dot');
    const lbl = document.getElementById('rt-text');
    const alert = document.getElementById('rt-alert');
    dot.className = 'w-2 h-2 rounded-full ' + (
      mode === 'ok' ? 'bg-green-600' : mode === 'warn' ? 'bg-amber-500' : 'bg-red-500'
    );
    lbl.textContent = text;
    if (alert) alert.hidden = mode === 'ok';
  }

  async function connectSignalR() {
    if (!window.signalR) {
      setRealtimeState('warn', 'Chế độ REST');
      return;
    }
    if (state.hub) {
      try { await state.hub.stop(); } catch { }
    }

    const hub = new signalR.HubConnectionBuilder()
      .withUrl(state.hubUrl, { accessTokenFactory: () => state.token || '' })
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .build();

    const onEventRefresh = async (evt, msg) => {
      if (msg) toast(msg, 'success');
      if (state.latestAppointmentId) await fetchLatestAppointment(state.latestAppointmentId);
      await loadQueues();
      if (state.activeTab === 'history') await loadHistory();
      if (state.activeTab === 'staff') await loadStaffDashboard();
      if (state.activeTab === 'admin') await loadAdminDashboard();
    };

    hub.on('QueueTicketIssued', (e) => onEventRefresh(e, `Đã cấp số thứ tự ${e.ticketCode || ''}!`));
    hub.on('QueueTurnCalled', (e) => onEventRefresh(e, `Mời lượt số ${e.ticketCode || ''}!`));
    hub.on('NowServingChanged', (e) => onEventRefresh(e, null));
    hub.on('QueuePositionChanged', (e) => onEventRefresh(e, null));
    hub.on('AppointmentCancelled', (e) => onEventRefresh(e, 'Lịch hẹn đã được hủy.'));
    hub.on('QueueUpdated', (e) => onEventRefresh(e, null));

    hub.onreconnecting(() => setRealtimeState('warn', 'Đang kết nối lại...'));
    hub.onreconnected(async () => {
      setRealtimeState('ok', 'Đã kết nối lại');
      await subscribeGroups(hub);
      await refreshCurrentTab();
    });
    hub.onclose(() => setRealtimeState('err', 'Mất kết nối'));

    try {
      await hub.start();
      state.hub = hub;
      setRealtimeState('ok', 'Trực tuyến');
      await subscribeGroups(hub);
    } catch {
      setRealtimeState('warn', 'Chờ Notification.Api');
    }
  }

  async function subscribeGroups(hub = state.hub) {
    if (!hub || hub.state !== 'Connected') return;
    for (const d of state.doctors) {
      try { await hub.invoke('WatchDoctorQueue', d.id); } catch { }
    }
    if (state.token && state.user?.patientId) {
      try { await hub.invoke('WatchMyPatientChannel'); } catch { }
    }
    if (state.token && state.latestAppointmentId) {
      try { await hub.invoke('WatchAppointment', state.latestAppointmentId); } catch { }
    }
  }

  // =========================================================================
  // AUTH & ROLE UI
  // =========================================================================
  function renderAuthUi() {
    const label = document.getElementById('auth-label');
    const logoutBtn = document.getElementById('logout-btn');
    const guestFields = document.getElementById('guest-fields');
    const staffTab = document.getElementById('tab-staff');
    const adminTab = document.getElementById('tab-admin');

    if (state.user) {
      label.textContent = state.user.fullName;
      logoutBtn.hidden = false;
      guestFields.hidden = true;
      const roles = state.user.roles || [];
      staffTab.hidden = !(roles.includes('Doctor') || roles.includes('Staff') || roles.includes('Admin'));
      adminTab.hidden = !roles.includes('Admin');
    } else {
      label.textContent = 'Đăng nhập';
      logoutBtn.hidden = true;
      guestFields.hidden = false;
      staffTab.hidden = true;
      adminTab.hidden = true;
    }
  }

  function openAuthModal() {
    document.getElementById('auth-error').hidden = true;
    document.getElementById('auth-modal').hidden = false;
  }

  function closeAuthModal() {
    document.getElementById('auth-modal').hidden = true;
  }

  function setAuthMode(mode) {
    state.authMode = mode;
    const isReg = mode === 'register';
    document.getElementById('reg-extra').hidden = !isReg;
    document.getElementById('auth-modal-title').textContent = isReg ? 'Đăng ký bệnh nhân' : 'Đăng nhập An Tâm Care';
    document.getElementById('auth-submit-btn').textContent = isReg ? 'Tạo tài khoản' : 'Đăng nhập';
    document.getElementById('auth-tab-login').className = `py-1.5 rounded-md ${!isReg ? 'bg-white text-primary border border-borderline' : 'text-muted'}`;
    document.getElementById('auth-tab-register').className = `py-1.5 rounded-md ${isReg ? 'bg-white text-primary border border-borderline' : 'text-muted'}`;
  }

  function fillDemo(email, password) {
    setAuthMode('login');
    document.getElementById('auth-email').value = email;
    document.getElementById('auth-password').value = password;
  }

  async function submitAuth(e) {
    e.preventDefault();
    const errEl = document.getElementById('auth-error');
    const btn = document.getElementById('auth-submit-btn');
    errEl.hidden = true;
    btn.disabled = true;

    try {
      const email = document.getElementById('auth-email').value.trim();
      const password = document.getElementById('auth-password').value;
      const body = state.authMode === 'register'
        ? {
            fullName: document.getElementById('auth-name').value.trim(),
            phone: document.getElementById('auth-phone').value.trim(),
            email, password
          }
        : { email, password };

      const data = await api(state.authMode === 'register' ? '/auth/register' : '/auth/login', {
        method: 'POST', body: JSON.stringify(body)
      });

      state.token = data.accessToken;
      state.user = data.user;
      localStorage.setItem('antam_token', state.token);
      localStorage.setItem('antam_user', JSON.stringify(state.user));

      renderAuthUi();
      closeAuthModal();
      toast(`Xin chào, ${state.user.fullName}!`, 'success');
      await connectSignalR();
      await refreshCurrentTab();
    } catch (err) {
      errEl.textContent = err.message;
      errEl.hidden = false;
    } finally {
      btn.disabled = false;
    }
  }

  async function logout() {
    state.token = '';
    state.user = null;
    localStorage.removeItem('antam_token');
    localStorage.removeItem('antam_user');
    renderAuthUi();
    switchTab('booking');
    await connectSignalR();
    toast('Đã đăng xuất.');
  }

  // =========================================================================
  // TABS
  // =========================================================================
  function switchTab(tab) {
    state.activeTab = tab;
    document.querySelectorAll('.nav-tab').forEach(b => b.setAttribute('aria-selected', b.dataset.tab === tab ? 'true' : 'false'));
    ['booking', 'queue', 'history', 'staff', 'admin'].forEach(t => {
      document.getElementById(`view-${t}`).hidden = t !== tab;
    });
    refreshCurrentTab();
  }

  async function refreshCurrentTab() {
    if (state.activeTab === 'booking') { await loadCatalog(); if (state.selectedDoctorId) await loadSlots(); }
    if (state.activeTab === 'queue') {
      if (state.latestAppointmentId) await fetchLatestAppointment(state.latestAppointmentId);
      await loadQueues();
    }
    if (state.activeTab === 'history') await loadHistory();
    if (state.activeTab === 'staff') await loadStaffDashboard();
    if (state.activeTab === 'admin') await loadAdminDashboard();
  }

  // =========================================================================
  // TAB 1: ĐẶT LỊCH KHÁM (REST + gRPC)
  // =========================================================================
  async function loadCatalog() {
    try {
      const [specs, clinics, docs] = await Promise.all([
        api('/specialties'), api('/clinics'), api('/doctors')
      ]);
      state.specialties = specs;
      state.clinics = clinics;
      state.doctors = docs;
      if (!state.selectedDoctorId && docs.length) state.selectedDoctorId = docs[0].id;
      renderSpecialties();
      renderDoctors();
      populateAdminSelects();
      if (state.selectedDoctorId && !state.slots.length) await loadSlots();
    } catch (err) {
      document.getElementById('doctor-list').innerHTML =
        `<div class="p-4 rounded-xl bg-danger-bg text-danger-ink text-[13px]">${esc(err.message)} — Kiểm tra kết nối API và MySQL Laragon.</div>`;
    }
  }

  function renderSpecialties() {
    const el = document.getElementById('specialty-chips');
    const all = [{ name: '' }, ...state.specialties];
    el.innerHTML = all.map(s => {
      const active = state.selectedSpecialty === s.name;
      return `<button type="button" onclick="App.selectSpecialty('${esc(s.name)}')" aria-pressed="${active}"
        class="px-3.5 py-2 rounded-lg text-[13px] font-semibold border transition-colors min-h-[40px] ${
          active ? 'bg-primary text-white border-primary' : 'bg-white text-ink border-borderline hover:bg-surface-low'
        }">${s.name ? esc(s.name) : 'Tất cả'}</button>`;
    }).join('');
  }

  function selectSpecialty(name) {
    state.selectedSpecialty = name;
    renderSpecialties();
    renderDoctors();
  }

  function filterDoctors() {
    renderDoctors();
  }

  function renderDateStrip() {
    const labels = ['Hôm nay', 'Ngày mai', 'Ngày kia'];
    const strip = document.getElementById('date-strip');
    document.getElementById('selected-date-label').textContent = formatShortDate(state.selectedDate);
    strip.innerHTML = labels.map((lb, idx) => {
      const iso = todayIso(idx);
      const active = iso === state.selectedDate;
      return `<button type="button" onclick="App.selectDate('${iso}')" aria-pressed="${active}"
        class="flex flex-col items-center py-2 px-2 rounded-lg bg-white transition-colors ${
          active ? 'border-2 border-primary text-primary' : 'border border-borderline text-ink hover:bg-surface-low'
        }">
        <span class="text-[12px] font-medium ${active ? '' : 'text-muted'}">${lb}</span>
        <span class="font-mono text-[13px] font-semibold tabular-nums">${formatShortDate(iso)}</span>
      </button>`;
    }).join('');
  }

  async function selectDate(iso) {
    state.selectedDate = iso;
    state.selectedSlotId = null;
    state.selectedSlotRange = '';
    renderDateStrip();
    await loadSlots();
    updateBookingSummary();
  }

  function renderDoctors() {
    const q = (document.getElementById('doctor-search')?.value || '').trim().toLowerCase();
    const list = state.doctors.filter(d =>
      (!state.selectedSpecialty || d.specialty === state.selectedSpecialty) &&
      (!q || d.fullName.toLowerCase().includes(q) || d.specialty.toLowerCase().includes(q))
    );

    const el = document.getElementById('doctor-list');
    if (!list.length) {
      el.innerHTML = `<div class="p-6 text-center bg-white border border-borderline rounded-xl text-[14px] text-muted">Không tìm thấy bác sĩ phù hợp.</div>`;
      return;
    }

    el.innerHTML = list.map(d => {
      const active = d.id === state.selectedDoctorId;
      const badgeCls = d.availableSlotCount > 3 ? 'badge-success' : 'badge-warning';
      return `<div role="button" tabindex="0" onclick="App.selectDoctor(${d.id})" onkeydown="if(event.key==='Enter'||event.key===' ')App.selectDoctor(${d.id})"
        class="bg-white rounded-xl p-4 flex items-center gap-3.5 cursor-pointer transition-colors ${
          active ? 'border-2 border-primary' : 'border border-borderline hover:bg-surface-low'
        }">
        <img src="${esc(d.avatarUrl || '/images/doctor-1.png')}" alt="${esc(d.fullName)}"
          class="w-14 h-14 rounded-lg object-cover border border-borderline shrink-0">
        <div class="flex-1 min-w-0">
          <div class="flex items-center justify-between gap-2">
            <h3 class="font-headline text-[15px] font-semibold text-ink truncate">${esc(d.fullName)}</h3>
            <span class="badge ${badgeCls}">Còn ${d.availableSlotCount} lượt</span>
          </div>
          <p class="text-[13px] text-muted truncate mt-0.5">${esc(d.specialty)} · ${esc(d.roomCode)}, ${esc(d.floor)}</p>
        </div>
      </div>`;
    }).join('');
    updateBookingSummary();
  }

  async function selectDoctor(id) {
    state.selectedDoctorId = id;
    state.selectedSlotId = null;
    state.selectedSlotRange = '';
    renderDoctors();
    await loadSlots();
    updateBookingSummary();
  }

  async function loadSlots() {
    const grid = document.getElementById('slot-grid');
    if (!state.selectedDoctorId) return;
    grid.innerHTML = `<div class="col-span-3 skeleton h-16 rounded-lg"></div>`;
    try {
      const slots = await api(`/doctors/${state.selectedDoctorId}/slots?date=${state.selectedDate}`);
      state.slots = slots;
      if (!slots.length) {
        grid.innerHTML = `<p class="col-span-3 text-[13px] text-muted py-3 text-center">Chưa có khung giờ cho ngày này.</p>`;
        return;
      }
      grid.innerHTML = slots.map(s => {
        const active = state.selectedSlotId === s.id;
        return `<button type="button" ${s.isBooked ? 'disabled' : `onclick="App.selectSlot(${s.id}, '${esc(s.startTime)}')"`}
          class="py-2.5 px-2 rounded-lg font-mono text-[13px] font-semibold tabular-nums border transition-colors min-h-[42px] ${
            s.isBooked
              ? 'bg-surface-tab text-muted border-borderline opacity-50 line-through cursor-not-allowed'
              : active
                ? 'bg-primary text-white border-primary'
                : 'bg-white text-ink border-borderline hover:bg-surface-low'
          }">${esc(s.startTime)}</button>`;
      }).join('');
    } catch (err) {
      grid.innerHTML = `<p class="col-span-3 text-[13px] text-danger">${esc(err.message)}</p>`;
    }
  }

  function selectSlot(slotId, startTime) {
    state.selectedSlotId = slotId;
    state.selectedSlotRange = startTime;
    loadSlots();
    updateBookingSummary();
  }

  function updateBookingSummary() {
    const doc = state.doctors.find(d => d.id === state.selectedDoctorId);
    const btn = document.getElementById('confirm-booking-btn');
    const txt = document.getElementById('confirm-btn-text');
    document.getElementById('summary-doctor').textContent = doc ? `${doc.fullName} · ${doc.roomCode}` : 'Chưa chọn bác sĩ';
    document.getElementById('summary-time').textContent = state.selectedSlotRange
      ? `${state.selectedSlotRange} · ${formatShortDate(state.selectedDate)}`
      : '—';

    if (doc && state.selectedSlotId) {
      btn.disabled = false;
      txt.textContent = `Xác nhận lịch khám ${state.selectedSlotRange}`;
    } else {
      btn.disabled = true;
      txt.textContent = 'Chọn khung giờ để đặt lịch';
    }
  }

  async function submitBooking() {
    const btn = document.getElementById('confirm-booking-btn');
    const txt = document.getElementById('confirm-btn-text');
    btn.disabled = true;
    txt.textContent = 'Đang gửi yêu cầu...';

    try {
      const payload = {
        doctorId: state.selectedDoctorId,
        slotId: state.selectedSlotId,
        reason: document.getElementById('booking-reason').value.trim(),
        patientName: state.user ? null : document.getElementById('guest-name').value.trim(),
        phoneNumber: state.user ? null : document.getElementById('guest-phone').value.trim()
      };
      const accepted = await api('/appointments', { method: 'POST', body: JSON.stringify(payload) });

      state.latestAppointmentId = accepted.appointmentId;
      state.latestAppointment = accepted.appointment;
      localStorage.setItem('antam_last_app_id', accepted.appointmentId);

      renderBookingResult(accepted.appointment);
      toast('Đã tiếp nhận lịch khám (202 Accepted). Đang cấp số qua RabbitMQ...', 'success');

      if (state.hub && state.hub.state === 'Connected' && state.token) {
        try { await state.hub.invoke('WatchAppointment', accepted.appointmentId); } catch { }
      }

      // Polling nhẹ phòng trường hợp RabbitMQ Worker xử lý xong khi Notification.Api chưa kết nối
      pollTicketAssignment(accepted.appointmentId);

      state.selectedSlotId = null;
      state.selectedSlotRange = '';
      await Promise.all([loadCatalog(), loadSlots(), loadQueues()]);
    } catch (err) {
      toast(err.message, 'error');
    } finally {
      updateBookingSummary();
    }
  }

  async function pollTicketAssignment(appId) {
    for (let i = 0; i < 8; i++) {
      await new Promise(r => setTimeout(r, 1200));
      const a = await fetchLatestAppointment(appId);
      if (a && a.ticketCode) {
        renderBookingResult(a);
        await loadQueues();
        return;
      }
    }
  }

  function renderBookingResult(a) {
    const box = document.getElementById('booking-result');
    box.hidden = false;
    document.getElementById('result-icon').textContent = a.ticketCode ? 'check_circle' : 'hourglass_top';
    document.getElementById('result-title').textContent = a.ticketCode ? 'Cấp số thành công' : 'Đang cấp số thứ tự...';
    document.getElementById('result-ticket').textContent = a.ticketCode || 'PendingQueue';
    document.getElementById('result-detail').textContent =
      `${a.patientName} · ${a.doctorName} (${a.roomCode}) · ${a.timeRange} (${formatShortDate(a.appointmentDate)}).`;
  }

  async function fetchLatestAppointment(id) {
    try {
      const a = await api(`/appointments/${id}`);
      state.latestAppointment = a;
      if (a.ticketCode) renderBookingResult(a);
      renderHeroTicket();
      return a;
    } catch { return null; }
  }

  // =========================================================================
  // TAB 2: HÀNG ĐỢI TRỰC TIẾP
  // =========================================================================
  async function loadQueues() {
    try {
      const queues = await api('/staff/queues');
      state.queues = queues;
      document.getElementById('queue-updated-at').textContent = nowTime();
      document.getElementById('active-rooms-count').textContent = `${queues.length} phòng hoạt động`;
      renderHeroTicket();
      renderLiveRooms();
    } catch (err) {
      document.getElementById('live-rooms-list').innerHTML =
        `<div class="col-span-full p-4 rounded-xl bg-danger-bg text-danger-ink text-[13px]">${esc(err.message)}</div>`;
    }
  }

  function renderHeroTicket() {
    const card = document.getElementById('hero-ticket-card');
    const a = state.latestAppointment;
    if (!a) {
      card.innerHTML = `
        <div class="flex flex-col items-center text-center py-4 gap-2">
          <span class="material-symbols-outlined text-[40px] text-primary" aria-hidden="true">confirmation_number</span>
          <h3 class="font-headline text-[16px] font-bold text-ink">Bạn chưa có phiếu số nào</h3>
          <p class="text-[13px] text-muted max-w-sm">Đặt lịch khám để hệ thống cấp số thứ tự tự động qua RabbitMQ Worker và theo dõi trực tiếp tại đây.</p>
          <button type="button" onclick="App.switchTab('booking')" class="mt-2 px-4 py-2 rounded-lg bg-primary text-white text-[13px] font-semibold hover:bg-primary-hover min-h-[40px]">Đặt lịch ngay</button>
        </div>`;
      return;
    }

    card.innerHTML = `
      <div class="flex items-start justify-between gap-3">
        <div>
          <span class="text-[12px] font-semibold text-muted">Mã số thứ tự</span>
          <p class="font-mono text-[32px] sm:text-[36px] font-bold text-primary leading-tight tabular-nums">${esc(a.ticketCode || 'Đang cấp...')}</p>
        </div>
        <div class="flex flex-col items-end gap-1.5">
          ${badgeHtml(a.status)}
          ${a.queueNumber && a.status !== 'Cancelled' && a.status !== 'Completed'
            ? `<span class="badge bg-rosechip text-roseink font-mono tabular-nums">Còn ${a.turnsAhead} lượt nữa</span>` : ''}
        </div>
      </div>
      <div class="bg-surface-low border border-borderline rounded-lg p-3.5 flex items-start gap-2.5 text-[13px]">
        <span class="material-symbols-outlined text-[20px] text-primary shrink-0" aria-hidden="true">notifications_active</span>
        <p>Vui lòng có mặt trước <strong>${esc(a.roomCode)} · ${esc(a.floor)}</strong>. Khung giờ <span class="font-mono font-semibold">${esc(a.timeRange)}</span> (${formatShortDate(a.appointmentDate)}).</p>
      </div>
      <div class="grid grid-cols-2 gap-4 pt-3 border-t border-borderline text-[13px]">
        <div>
          <span class="text-[12px] text-muted block">Bác sĩ phụ trách</span>
          <span class="font-headline font-semibold text-ink">${esc(a.doctorName)}</span>
          <span class="text-muted block">${esc(a.specialty)}</span>
        </div>
        <div>
          <span class="text-[12px] text-muted block">Thời gian chờ ước tính</span>
          <span class="font-mono font-semibold text-ink tabular-nums">~${a.estimatedWaitMinutes} phút</span>
          <span class="text-muted block">Đang khám số: ${a.currentServingNumber || '—'}</span>
        </div>
      </div>`;
  }

  function renderLiveRooms() {
    const el = document.getElementById('live-rooms-list');
    if (!state.queues.length) {
      el.innerHTML = `<div class="col-span-full p-6 text-center bg-white border border-borderline rounded-xl text-[13px] text-muted">Chưa có phòng khám hoạt động.</div>`;
      return;
    }
    el.innerHTML = state.queues.map(q => `
      <article class="bg-white border border-borderline rounded-xl p-4 flex items-center justify-between gap-3">
        <div class="min-w-0">
          <h3 class="font-headline text-[15px] font-semibold text-ink truncate">${esc(q.roomCode)} · ${esc(q.specialty)}</h3>
          <p class="text-[13px] text-muted truncate mt-0.5">${esc(q.doctorName)} · ${q.totalWaiting} đang chờ</p>
        </div>
        <div class="flex flex-col items-end gap-1 shrink-0">
          <span class="font-mono text-[18px] font-bold text-primary tabular-nums">${esc(q.currentServingCode)}</span>
          <span class="badge ${q.currentServingNumber > 0 ? 'badge-success' : 'badge-muted'}">${q.currentServingNumber > 0 ? 'Đang phục vụ' : 'Chưa gọi'}</span>
        </div>
      </article>`).join('');
  }

  // =========================================================================
  // TAB 3: LỊCH HẸN CỦA TÔI (GraphQL patientOverview)
  // =========================================================================
  async function loadHistory() {
    const el = document.getElementById('history-content');
    if (!state.token || !state.user?.patientId) {
      el.innerHTML = `<div class="bg-white border border-borderline rounded-xl p-6 text-center flex flex-col items-center gap-3">
        <span class="material-symbols-outlined text-[36px] text-primary">lock</span>
        <p class="text-[14px] text-muted">Đăng nhập tài khoản bệnh nhân để xem lịch sử và hủy lịch khám.</p>
        <button type="button" onclick="App.openAuthModal()" class="px-4 py-2 rounded-lg bg-primary text-white text-[13px] font-semibold min-h-[40px]">Đăng nhập ngay</button>
      </div>`;
      return;
    }
    el.innerHTML = `<div class="skeleton h-28 rounded-xl"></div>`;
    try {
      const data = await graphql(`query {
        patientOverview {
          patient { fullName phone email }
          upcomingAppointments {
            id doctorName specialty roomCode appointmentDate timeRange ticketCode status turnsAhead estimatedWaitMinutes
          }
        }
      }`);
      const items = data.patientOverview?.upcomingAppointments || [];
      if (!items.length) {
        el.innerHTML = `<div class="bg-white border border-borderline rounded-xl p-6 text-center text-[14px] text-muted">Bạn chưa có lịch hẹn nào.</div>`;
        return;
      }
      el.innerHTML = items.map(a => `
        <article class="bg-white border border-borderline rounded-xl p-4 flex flex-col sm:flex-row sm:items-center justify-between gap-3">
          <div class="flex flex-col gap-1">
            <div class="flex items-center gap-2 flex-wrap">
              <span class="font-mono text-[16px] font-bold text-primary tabular-nums">${esc(a.ticketCode || 'Chờ cấp số')}</span>
              ${badgeHtml(a.status)}
            </div>
            <p class="font-semibold text-[14px] text-ink">${esc(a.doctorName)} · ${esc(a.specialty)}</p>
            <p class="text-[13px] text-muted">${esc(a.roomCode)} · ${esc(a.timeRange)} (${formatShortDate(a.appointmentDate)})</p>
          </div>
          <div class="flex items-center gap-2">
            <button type="button" onclick="App.trackAppointment('${a.id}')" class="px-3 py-2 rounded-lg border border-borderline text-[13px] font-semibold hover:bg-surface-low min-h-[40px]">Theo dõi</button>
            ${['PendingQueue','Queued','CheckedIn'].includes(a.status)
              ? `<button type="button" onclick="App.cancelAppointment('${a.id}')" class="px-3 py-2 rounded-lg border border-red-200 text-danger text-[13px] font-semibold hover:bg-danger-bg/50 min-h-[40px]">Hủy lịch</button>` : ''}
          </div>
        </article>`).join('');
    } catch (err) {
      el.innerHTML = `<div class="p-4 rounded-xl bg-danger-bg text-danger-ink text-[13px]">${esc(err.message)}</div>`;
    }
  }

  async function trackAppointment(id) {
    state.latestAppointmentId = id;
    localStorage.setItem('antam_last_app_id', id);
    await fetchLatestAppointment(id);
    switchTab('queue');
  }

  async function cancelAppointment(id) {
    if (!confirm('Bạn chắc chắn muốn hủy lịch hẹn này? Khung giờ sẽ được mở lại cho bệnh nhân khác.')) return;
    try {
      await api(`/appointments/${id}`, { method: 'DELETE' });
      toast('Đã hủy lịch hẹn thành công.', 'success');
      await Promise.all([loadHistory(), loadQueues(), loadCatalog()]);
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  // =========================================================================
  // TAB 4: BÁC SĨ / NHÂN VIÊN (GraphQL doctorDashboard)
  // =========================================================================
  async function loadStaffDashboard() {
    const sel = document.getElementById('staff-doctor-select');
    if (!sel.options.length && state.doctors.length) {
      sel.innerHTML = state.doctors.map(d => `<option value="${d.id}">${esc(d.fullName)} (${esc(d.roomCode)})</option>`).join('');
      if (state.user?.doctorId) sel.value = String(state.user.doctorId);
    }
    const doctorId = parseInt(sel.value || state.user?.doctorId || '1', 10);
    const el = document.getElementById('staff-dashboard-content');
    el.innerHTML = `<div class="skeleton h-32 rounded-xl"></div>`;

    try {
      const data = await graphql(`query($did: Int) {
        doctorDashboard(doctorId: $did) {
          doctor { id fullName specialty roomCode }
          queue {
            doctorId currentServingCode servingPatientName servingTicketId totalWaiting
            waitingList { ticketId appointmentId ticketCode patientName timeRange status }
          }
          todayAppointments { id patientName phoneNumber ticketCode timeRange status }
        }
      }`, { did: doctorId });

      const d = data.doctorDashboard;
      const q = d?.queue;
      el.innerHTML = `
        <div class="grid grid-cols-1 sm:grid-cols-3 gap-3">
          <div class="bg-white border-2 border-primary rounded-xl p-4">
            <span class="text-[12px] font-semibold text-muted">Đang phục vụ</span>
            <p class="font-mono text-[28px] font-bold text-primary tabular-nums">${esc(q?.currentServingCode || '—')}</p>
            <p class="text-[13px] text-ink truncate">${esc(q?.servingPatientName || 'Chưa gọi lượt nào')}</p>
            ${q?.servingTicketId ? `<div class="flex gap-2 mt-2">
              <button onclick="App.ticketAction(${doctorId}, '${q.servingTicketId}', 'complete')" class="px-2.5 py-1 rounded bg-success-bg text-success-ink text-[12px] font-semibold">Hoàn thành</button>
              <button onclick="App.ticketAction(${doctorId}, '${q.servingTicketId}', 'skip')" class="px-2.5 py-1 rounded bg-warning-bg text-warning-ink text-[12px] font-semibold">Bỏ lượt</button>
            </div>` : ''}
          </div>
          <div class="bg-white border border-borderline rounded-xl p-4">
            <span class="text-[12px] font-semibold text-muted">Số người đang chờ</span>
            <p class="font-mono text-[28px] font-bold text-ink tabular-nums">${q?.totalWaiting ?? 0}</p>
            <p class="text-[13px] text-muted">${esc(d?.doctor?.roomCode || '')}</p>
          </div>
          <div class="bg-white border border-borderline rounded-xl p-4">
            <span class="text-[12px] font-semibold text-muted">Lịch hẹn hôm nay</span>
            <p class="font-mono text-[28px] font-bold text-ink tabular-nums">${d?.todayAppointments?.length ?? 0}</p>
            <p class="text-[13px] text-muted">${esc(d?.doctor?.specialty || '')}</p>
          </div>
        </div>
        <div class="bg-white border border-borderline rounded-xl overflow-hidden">
          <div class="px-4 py-3 border-b border-borderline font-headline text-[15px] font-semibold">Danh sách chờ khám</div>
          ${!q?.waitingList?.length
            ? `<p class="p-5 text-center text-[13px] text-muted">Hàng đợi hiện trống.</p>`
            : `<div class="divide-y divide-borderline">${q.waitingList.map(w => `
                <div class="px-4 py-3 flex items-center justify-between gap-3 text-[13px]">
                  <div>
                    <span class="font-mono font-bold text-primary mr-2">${esc(w.ticketCode)}</span>
                    <span class="font-semibold text-ink">${esc(w.patientName)}</span>
                    <span class="text-muted ml-2">${esc(w.timeRange)}</span>
                  </div>
                  <div class="flex items-center gap-2">
                    ${badgeHtml(w.status)}
                    ${w.status === 'Waiting' ? `<button onclick="App.ticketAction(${doctorId}, '${w.ticketId}', 'checkin')" class="px-2.5 py-1 rounded border border-borderline text-[12px] font-semibold hover:bg-surface-low">Đã đến</button>` : ''}
                    <button onclick="App.ticketAction(${doctorId}, '${w.ticketId}', 'skip')" class="px-2.5 py-1 rounded border border-amber-200 text-warning-ink text-[12px] font-semibold hover:bg-warning-bg/50">Vắng</button>
                  </div>
                </div>`).join('')}</div>`}
        </div>`;
    } catch (err) {
      el.innerHTML = `<div class="p-4 rounded-xl bg-danger-bg text-danger-ink text-[13px]">${esc(err.message)}</div>`;
    }
  }

  async function callNext() {
    const doctorId = parseInt(document.getElementById('staff-doctor-select').value || '1', 10);
    try {
      const res = await api(`/queues/${doctorId}/call-next`, { method: 'POST' });
      toast(`Đã gọi ${res.ticketCode} — ${res.servingPatientName}`, 'success');
      await Promise.all([loadStaffDashboard(), loadQueues()]);
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  async function ticketAction(doctorId, ticketId, action) {
    try {
      await api(`/queues/${doctorId}/tickets/${ticketId}/${action}`, { method: 'POST' });
      toast('Đã cập nhật trạng thái phiếu khám.', 'success');
      await Promise.all([loadStaffDashboard(), loadQueues()]);
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  // =========================================================================
  // TAB 5: QUẢN TRỊ VIÊN (GraphQL managementDashboard)
  // =========================================================================
  function populateAdminSelects() {
    const dSel = document.getElementById('admin-slot-doctor');
    const sSel = document.getElementById('admin-doc-spec');
    const cSel = document.getElementById('admin-doc-clinic');
    if (dSel) dSel.innerHTML = state.doctors.map(d => `<option value="${d.id}">${esc(d.fullName)}</option>`).join('');
    if (sSel) sSel.innerHTML = state.specialties.map(s => `<option value="${s.specialtyId}">${esc(s.name)}</option>`).join('');
    if (cSel) cSel.innerHTML = state.clinics.map(c => `<option value="${c.clinicId}">${esc(c.clinicName)} (${esc(c.roomCode)})</option>`).join('');
  }

  async function loadAdminDashboard() {
    try {
      const [gql, users] = await Promise.all([
        graphql(`query {
          managementDashboard {
            overview {
              totalAppointmentsToday totalWaiting totalServing totalCompleted totalCancelled
              activeDoctors pendingOutboxMessages failedOutboxMessages
            }
          }
        }`),
        api('/admin/users')
      ]);
      const o = gql.managementDashboard.overview;
      const kpis = [
        ['Lịch hẹn hôm nay', o.totalAppointmentsToday],
        ['Đang chờ', o.totalWaiting],
        ['Đang phục vụ', o.totalServing],
        ['Hoàn thành', o.totalCompleted],
        ['Đã hủy', o.totalCancelled],
        ['Bác sĩ hoạt động', o.activeDoctors],
        ['Outbox chờ gửi', o.pendingOutboxMessages],
        ['Outbox lỗi', o.failedOutboxMessages]
      ];
      document.getElementById('admin-kpis').innerHTML = kpis.map(([k, v]) => `
        <div class="bg-white border border-borderline rounded-xl p-4">
          <span class="text-[12px] font-semibold text-muted">${k}</span>
          <p class="font-mono text-[24px] font-bold text-ink tabular-nums mt-1">${v}</p>
        </div>`).join('');

      document.getElementById('admin-users-tbody').innerHTML = users.map(u => `
        <tr>
          <td class="px-4 py-2.5 font-semibold text-ink">${esc(u.fullName)}</td>
          <td class="px-4 py-2.5 text-muted">${esc(u.email)}</td>
          <td class="px-4 py-2.5"><span class="badge badge-info">${esc(u.roles.join(', '))}</span></td>
          <td class="px-4 py-2.5"><span class="badge ${u.isActive ? 'badge-success' : 'badge-danger'}">${u.isActive ? 'Hoạt động' : 'Đã khóa'}</span></td>
          <td class="px-4 py-2.5 text-right">
            <button onclick="App.toggleUser('${u.userId}', ${!u.isActive})" class="text-[12px] font-semibold text-primary hover:underline">
              ${u.isActive ? 'Khóa' : 'Mở khóa'}
            </button>
          </td>
        </tr>`).join('');
      populateAdminSelects();
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  async function createSlots(e) {
    e.preventDefault();
    try {
      const res = await api('/admin/schedules/slots', {
        method: 'POST',
        body: JSON.stringify({
          doctorId: parseInt(document.getElementById('admin-slot-doctor').value, 10),
          workingDate: document.getElementById('admin-slot-date').value,
          startTime: document.getElementById('admin-slot-start').value,
          endTime: document.getElementById('admin-slot-end').value,
          slotMinutes: parseInt(document.getElementById('admin-slot-minutes').value, 10)
        })
      });
      toast(`Đã tạo thêm ${res.createdSlots} khung giờ khám.`, 'success');
      await loadCatalog();
    } catch (err) { toast(err.message, 'error'); }
  }

  async function createDoctor(e) {
    e.preventDefault();
    try {
      await api('/admin/doctors', {
        method: 'POST',
        body: JSON.stringify({
          fullName: document.getElementById('admin-doc-name').value.trim(),
          specialtyId: parseInt(document.getElementById('admin-doc-spec').value, 10),
          clinicId: parseInt(document.getElementById('admin-doc-clinic').value, 10),
          ticketPrefix: document.getElementById('admin-doc-prefix').value.trim(),
          description: document.getElementById('admin-doc-desc').value.trim()
        })
      });
      toast('Đã thêm bác sĩ mới.', 'success');
      e.target.reset();
      await loadCatalog();
      await loadAdminDashboard();
    } catch (err) { toast(err.message, 'error'); }
  }

  async function toggleUser(userId, active) {
    try {
      await api(`/admin/users/${userId}/status`, { method: 'PATCH', body: JSON.stringify({ isActive: active }) });
      toast('Đã cập nhật trạng thái tài khoản.', 'success');
      await loadAdminDashboard();
    } catch (err) { toast(err.message, 'error'); }
  }

  window.addEventListener('DOMContentLoaded', init);

  return {
    switchTab, refreshCurrentTab, openAuthModal, closeAuthModal, setAuthMode, fillDemo, submitAuth, logout,
    selectSpecialty, filterDoctors, selectDate, selectDoctor, selectSlot, submitBooking,
    loadQueues, loadHistory, trackAppointment, cancelAppointment,
    loadStaffDashboard, callNext, ticketAction,
    loadAdminDashboard, createSlots, createDoctor, toggleUser
  };
})();
