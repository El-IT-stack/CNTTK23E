const state = {
  user: null,
  csrf: null,
  shipments: [],
  users: [],
  senders: [],
  recipients: [],
  page: "dashboard"
};

const roleLabels = { Admin: "Quản trị viên", Manager: "Quản lý", Sender: "Người gửi", Recipient: "Người nhận" };
const statusLabels = { Created: "Mới tạo", InTransit: "Đang vận chuyển", AtHub: "Tại bưu cục", Delivered: "Đã giao", Failed: "Giao thất bại" };
const statusClasses = { Created: "badge-created", InTransit: "badge-transit", AtHub: "badge-hub", Delivered: "badge-delivered", Failed: "badge-failed" };

const $ = (selector, root = document) => root.querySelector(selector);
const $$ = (selector, root = document) => [...root.querySelectorAll(selector)];

async function api(path, options = {}) {
  const headers = new Headers(options.headers || {});
  if (options.body && !headers.has("Content-Type")) headers.set("Content-Type", "application/json");
  if (options.method && !["GET", "HEAD"].includes(options.method.toUpperCase()) && state.csrf) {
    headers.set("X-CSRF-Token", state.csrf);
  }
  const response = await fetch(path, { ...options, headers, credentials: "same-origin" });
  if (response.status === 204) return null;
  const payload = await response.json().catch(() => null);
  if (!response.ok) {
    const message = payload?.detail || payload?.message || Object.values(payload?.errors || {}).flat()[0]
      || payload?.title || "Đã xảy ra lỗi. Vui lòng thử lại.";
    throw new Error(message);
  }
  return payload;
}

function toast(message, type = "success") {
  const item = document.createElement("div");
  item.className = `toast ${type}`;
  item.textContent = message;
  $("#toast-region").append(item);
  window.setTimeout(() => item.remove(), 3600);
}

function escapeHtml(value = "") {
  return String(value).replace(/[&<>"']/g, char => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[char]);
}

function initials(value = "") {
  return value.trim().split(/\s+/).slice(-2).map(part => part[0] || "").join("").toUpperCase() || "P";
}

function formatDate(value, withTime = false) {
  if (!value) return "—";
  return new Intl.DateTimeFormat("vi-VN", withTime
    ? { dateStyle: "short", timeStyle: "short" }
    : { dateStyle: "medium" }).format(new Date(value));
}

function isManager() { return ["Admin", "Manager"].includes(state.user?.role); }
function isAdmin() { return state.user?.role === "Admin"; }
function canCreate() { return ["Admin", "Manager", "Sender"].includes(state.user?.role); }

function renderAuth(mode) {
  $("#app-shell").hidden = true;
  $("#auth-screen").hidden = false;
  const setup = mode === "setup";
  $("#login-form").hidden = setup;
  $("#setup-form").hidden = !setup;
  $("#auth-eyebrow").textContent = setup ? "THIẾT LẬP BAN ĐẦU" : "CHÀO MỪNG TRỞ LẠI";
  $("#auth-title").textContent = setup ? "Tạo tài khoản quản trị" : "Đăng nhập hệ thống";
  $("#auth-description").textContent = setup
    ? "Thiết lập admin đầu tiên để bắt đầu quản lý bưu gửi và tài khoản."
    : "Quản lý và theo dõi mọi bưu gửi của bạn tại một nơi.";
}

async function initialize() {
  try {
    const me = await api("/api/auth/me");
    state.user = me;
    state.csrf = me.csrfToken;
    await enterApp();
  } catch (error) {
    if (error.message === "Failed to fetch") {
      renderAuth("login");
      toast("Không kết nối được máy chủ.", "error");
      return;
    }
    try {
      const status = await api("/api/auth/status");
      renderAuth(status.needsSetup ? "setup" : "login");
    } catch {
      renderAuth("login");
      toast("Không thể tải trạng thái đăng nhập.", "error");
    }
  }
}

async function enterApp() {
  $("#auth-screen").hidden = true;
  $("#app-shell").hidden = false;
  const display = state.user.displayName || state.user.email;
  $("#sidebar-name").textContent = display;
  $("#header-name").textContent = display.split(" ")[0];
  $("#sidebar-role").textContent = roleLabels[state.user.role] || state.user.role;
  $("#sidebar-avatar").textContent = initials(display);
  $("#header-avatar").textContent = initials(display);
  $("#today-label").textContent = new Intl.DateTimeFormat("vi-VN", { weekday: "short", day: "numeric", month: "short", year: "numeric" }).format(new Date());
  $("#users-nav").hidden = !isAdmin();
  $("#quick-users").hidden = !isAdmin();
  $("#create-shipment-button").hidden = !canCreate();
  $("#shipments-create-button").hidden = !canCreate();
  $("#sender-field").hidden = !isManager();
  $("#sender-select").required = isManager();
  $("#greeting-title").textContent = `${greeting()}, ${display.split(" ").slice(-1)[0]}!`;
  $("#greeting-description").textContent = isManager()
    ? "Đây là những gì đang diễn ra với hệ thống bưu gửi của bạn."
    : state.user.role === "Sender"
      ? "Theo dõi các bưu gửi bạn đã gửi."
      : "Theo dõi những bưu gửi đang được chuyển đến bạn.";
  $("#shipments-title").textContent = isManager() ? "Quản lý bưu gửi" : "Bưu gửi của tôi";
  $("#shipments-description").textContent = isManager()
    ? "Theo dõi và cập nhật trạng thái các đơn hàng."
    : "Tìm kiếm và theo dõi hành trình bưu gửi.";
  await loadShipments();
  if (isAdmin()) await loadUsers();
}

function greeting() {
  const hour = new Date().getHours();
  return hour < 11 ? "Chào buổi sáng" : hour < 18 ? "Chào buổi chiều" : "Chào buổi tối";
}

async function loadShipments() {
  state.shipments = await api("/api/shipments");
  renderShipments();
  renderMetrics();
}

async function loadUsers() {
  state.users = await api("/api/admin/users");
  renderUsers();
}

function renderMetrics() {
  const counts = Object.fromEntries(Object.keys(statusLabels).map(status => [status, state.shipments.filter(item => item.status === status).length]));
  $("#metric-total").textContent = state.shipments.length;
  $("#metric-transit").textContent = counts.InTransit;
  $("#metric-pending").textContent = counts.Created + counts.AtHub;
  $("#metric-delivered").textContent = counts.Delivered;
  $("#nav-shipment-count").textContent = state.shipments.length;
  const maximum = Math.max(1, ...Object.values(counts));
  $("#status-breakdown").innerHTML = Object.entries(statusLabels).map(([status, label]) => `
    <div class="status-row"><span>${label}</span><div class="status-track"><span style="width:${Math.max(counts[status] ? 8 : 0, counts[status] / maximum * 100)}%"></span></div><strong>${counts[status]}</strong></div>`).join("");
  $("#recent-table-body").innerHTML = state.shipments.slice(0, 5).map(item => `
    <tr><td><span class="tracking-code" data-detail="${escapeHtml(item.trackingCode)}">${escapeHtml(item.trackingCode)}</span></td>
    <td><div class="person-cell"><span class="mini-avatar">${escapeHtml(initials(item.recipientName))}</span><span><strong>${escapeHtml(item.recipientName)}</strong><small>${escapeHtml(item.recipientEmail || "Người nhận")}</small></span></div></td>
    <td class="route-cell">${escapeHtml(item.destination)}</td><td>${statusBadge(item.status)}</td>
    <td class="date-cell">${formatDate(item.updatedAt, true)}</td><td><button class="row-action" data-detail="${escapeHtml(item.trackingCode)}" aria-label="Xem chi tiết">›</button></td></tr>`).join("") || `<tr><td colspan="6"><div class="table-empty">Chưa có dữ liệu bưu gửi.</div></td></tr>`;
}

function statusBadge(status) {
  return `<span class="status-badge ${statusClasses[status] || "badge-created"}">${escapeHtml(statusLabels[status] || status)}</span>`;
}

function renderShipments() {
  const term = $("#shipment-search").value.trim().toLocaleLowerCase("vi");
  const status = $("#status-filter").value;
  const filtered = state.shipments.filter(item => {
    const searchText = [item.trackingCode, item.senderName, item.recipientName, item.senderEmail, item.recipientEmail, item.origin, item.destination].join(" ").toLocaleLowerCase("vi");
    return (!term || searchText.includes(term)) && (!status || item.status === status);
  });
  $("#shipment-results-count").textContent = `${filtered.length} kết quả`;
  $("#shipments-empty").hidden = filtered.length !== 0;
  $("#shipments-table-body").innerHTML = filtered.map(item => `
    <tr><td><span class="tracking-code" data-detail="${escapeHtml(item.trackingCode)}">${escapeHtml(item.trackingCode)}</span></td>
    <td><div class="person-cell"><span class="mini-avatar">${escapeHtml(initials(item.senderName))}</span><span><strong>${escapeHtml(item.senderName)}</strong><small>${escapeHtml(item.senderEmail || "Người gửi")}</small></span></div></td>
    <td><div class="person-cell"><span class="mini-avatar">${escapeHtml(initials(item.recipientName))}</span><span><strong>${escapeHtml(item.recipientName)}</strong><small>${escapeHtml(item.recipientEmail || "Người nhận")}</small></span></div></td>
    <td class="route-cell">${escapeHtml(item.origin)} <span class="route-arrow">→</span> ${escapeHtml(item.destination)}</td>
    <td>${statusBadge(item.status)}</td><td class="date-cell">${formatDate(item.createdAt)}</td>
    <td><button class="row-action" data-detail="${escapeHtml(item.trackingCode)}" aria-label="Xem chi tiết">›</button></td></tr>`).join("");
}

function renderUsers() {
  const counts = Object.fromEntries(["Sender", "Recipient", "Manager", "Admin"].map(role => [role, state.users.filter(user => user.role === role).length]));
  $("#role-summary").innerHTML = Object.entries(roleLabels).map(([role, label]) => `
    <div class="role-card"><span class="role-card-icon">${role === "Admin" ? "♜" : role === "Manager" ? "♧" : role === "Sender" ? "↗" : "⌂"}</span><span><strong>${counts[role]}</strong><small>${label}</small></span></div>`).join("");
  const term = $("#user-search").value.trim().toLocaleLowerCase("vi");
  const role = $("#role-filter").value;
  const filtered = state.users.filter(user =>
    (!term || `${user.displayName} ${user.email}`.toLocaleLowerCase("vi").includes(term))
    && (!role || user.role === role));
  $("#user-results-count").textContent = `${filtered.length} tài khoản`;
  $("#users-table-body").innerHTML = filtered.map(user => `
    <tr><td><div class="person-cell"><span class="mini-avatar">${escapeHtml(initials(user.displayName))}</span><span><strong>${escapeHtml(user.displayName)}</strong><small>ID #${user.id}</small></span></div></td>
    <td>${escapeHtml(user.email)}</td><td><span class="role-badge role-${escapeHtml(user.role)}">${escapeHtml(roleLabels[user.role] || user.role)}</span></td>
    <td><span class="account-state ${user.isActive ? "" : "inactive"}">${user.isActive ? "Hoạt động" : "Đã khóa"}</span></td><td class="date-cell">${formatDate(user.createdAt)}</td>
    <td><div class="user-actions"><button class="row-action" data-edit-user="${user.id}" aria-label="Sửa tài khoản">✎</button></div></td></tr>`).join("");
}

function goToPage(page) {
  if (page === "users" && !isAdmin()) return;
  state.page = page;
  $$(".page").forEach(element => element.classList.toggle("active", element.id === `${page}-page`));
  $$(".nav-link").forEach(element => element.classList.toggle("active", element.dataset.page === page));
  $("#page-breadcrumb").textContent = page === "users" ? "Tài khoản" : page === "shipments" ? "Bưu gửi" : "Tổng quan";
  if (page === "shipments") $("#shipment-search").focus({ preventScroll: true });
}

async function openShipmentDialog() {
  const form = $("#shipment-form");
  form.reset();
  const senderSelect = $("#sender-select");
  const recipientSelect = $("#recipient-select");
  try {
    if (isManager()) {
      const items = await api("/api/directory/senders");
      state.senders = items;
      senderSelect.innerHTML = items.map(user => `<option value="${user.id}">${escapeHtml(user.displayName)} · ${escapeHtml(user.email)}</option>`).join("");
      if (!items.length) throw new Error("Cần tạo ít nhất một tài khoản người gửi trước.");
    }
    const items = await api("/api/directory/recipients");
    state.recipients = items;
    recipientSelect.innerHTML = items.map(user => `<option value="${user.id}">${escapeHtml(user.displayName)} · ${escapeHtml(user.email)}</option>`).join("");
    if (!items.length) throw new Error("Cần tạo ít nhất một tài khoản người nhận trước.");
    $("#shipment-dialog").showModal();
  } catch (error) { toast(error.message, "error"); }
}

async function showShipment(trackingCode) {
  const item = state.shipments.find(shipment => shipment.trackingCode === trackingCode);
  if (!item) return;
  $("#detail-title").textContent = item.trackingCode;
  $("#event-form-wrap").hidden = !isManager() || item.status === "Delivered";
  $("#event-form [name=trackingCode]").value = item.trackingCode;
  $("#detail-content").innerHTML = `
    <div class="detail-overview">
      <div class="detail-item"><small>Người gửi</small><strong>${escapeHtml(item.senderName)}${item.senderEmail ? `<br><span class="detail-email">${escapeHtml(item.senderEmail)}</span>` : ""}</strong></div>
      <div class="detail-item"><small>Người nhận</small><strong>${escapeHtml(item.recipientName)}${item.recipientEmail ? `<br><span class="detail-email">${escapeHtml(item.recipientEmail)}</span>` : ""}</strong></div>
      <div class="detail-item"><small>Lộ trình</small><strong>${escapeHtml(item.origin)} → ${escapeHtml(item.destination)}</strong></div>
      <div class="detail-item"><small>Trạng thái</small><strong>${statusBadge(item.status)}</strong></div>
      <div class="detail-item"><small>Vị trí hiện tại</small><strong>${escapeHtml(item.currentLocation)}</strong></div>
      <div class="detail-item"><small>Ngày tạo</small><strong>${formatDate(item.createdAt, true)}</strong></div>
    </div><h3 class="timeline-title">Hành trình bưu gửi</h3><div class="timeline" id="shipment-timeline"><span class="timeline-loading">Đang tải lịch sử...</span></div>`;
  $("#detail-dialog").showModal();
  try {
    const history = await api(`/api/shipments/${encodeURIComponent(trackingCode)}/history`);
    $("#shipment-timeline").innerHTML = history.map(entry => `
      <div class="timeline-item"><span class="timeline-marker"></span><span><strong>${escapeHtml(statusLabels[entry.status] || entry.status)} · ${escapeHtml(entry.location)}</strong><p>${escapeHtml(entry.description || "")}</p></span><time>${formatDate(entry.occurredAt, true)}</time></div>`).join("") || "<p>Chưa có lịch sử cập nhật.</p>";
  } catch (error) {
    $("#shipment-timeline").textContent = error.message;
  }
}

function openUserDialog(user = null) {
  const form = $("#user-form");
  form.reset();
  form.elements.id.value = user?.id || "";
  form.elements.displayName.value = user?.displayName || "";
  form.elements.email.value = user?.email || "";
  form.elements.email.disabled = Boolean(user);
  form.elements.role.value = user?.role || "Sender";
  form.elements.isActive.checked = user?.isActive ?? true;
  form.elements.password.required = !user;
  form.elements.password.value = "";
  $("#user-dialog-title").textContent = user ? "Chỉnh sửa tài khoản" : "Thêm tài khoản";
  $("#user-password-hint").textContent = user
    ? "Để trống nếu không muốn đổi mật khẩu. Mật khẩu mới tối thiểu 12 ký tự."
    : "Mật khẩu cần có ít nhất 12 ký tự.";
  $("#user-dialog").showModal();
}

$("#login-form").addEventListener("submit", async event => {
  event.preventDefault();
  const form = new FormData(event.currentTarget);
  try {
    const result = await api("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ email: form.get("email"), password: form.get("password") })
    });
    state.user = result;
    state.csrf = result.csrfToken;
    await enterApp();
    toast(`Xin chào ${result.displayName}!`);
  } catch (error) { toast(error.message, "error"); }
});

$("#setup-form").addEventListener("submit", async event => {
  event.preventDefault();
  const form = new FormData(event.currentTarget);
  try {
    const result = await api("/api/auth/setup", {
      method: "POST",
      body: JSON.stringify({ displayName: form.get("displayName"), email: form.get("email"), password: form.get("password") })
    });
    state.user = result;
    state.csrf = result.csrfToken;
    await enterApp();
    toast("Tài khoản quản trị đã sẵn sàng.");
  } catch (error) { toast(error.message, "error"); }
});

$("#shipment-form").addEventListener("submit", async event => {
  event.preventDefault();
  const form = new FormData(event.currentTarget);
  try {
    await api("/api/shipments", {
      method: "POST",
      body: JSON.stringify({
        senderId: isManager() ? Number(form.get("senderId")) : null,
        recipientId: Number(form.get("recipientId")),
        origin: form.get("origin"),
        destination: form.get("destination")
      })
    });
    $("#shipment-dialog").close();
    await loadShipments();
    toast("Bưu gửi đã được tạo thành công.");
  } catch (error) { toast(error.message, "error"); }
});

$("#event-form").addEventListener("submit", async event => {
  event.preventDefault();
  const form = new FormData(event.currentTarget);
  const code = form.get("trackingCode");
  try {
    await api(`/api/shipments/${encodeURIComponent(code)}/events`, {
      method: "POST",
      body: JSON.stringify({ status: form.get("status"), location: form.get("location"), description: form.get("description") || null })
    });
    await loadShipments();
    $("#detail-dialog").close();
    toast("Hành trình bưu gửi đã được cập nhật.");
  } catch (error) { toast(error.message, "error"); }
});

$("#user-form").addEventListener("submit", async event => {
  event.preventDefault();
  const form = new FormData(event.currentTarget);
  const id = form.get("id");
  const displayName = form.get("displayName");
  const role = form.get("role");
  const isActive = form.get("isActive") === "on";
  const password = form.get("password");
  try {
    if (id) {
      await api(`/api/admin/users/${id}`, {
        method: "PUT",
        body: JSON.stringify({ displayName, role, isActive, password: password || null })
      });
    } else {
      await api("/api/admin/users", {
        method: "POST",
        body: JSON.stringify({ displayName, email: form.get("email"), role, password })
      });
    }
    $("#user-dialog").close();
    await loadUsers();
    toast(id ? "Đã cập nhật tài khoản." : "Đã tạo tài khoản mới.");
  } catch (error) { toast(error.message, "error"); }
});

$$("[data-page]").forEach(button => button.addEventListener("click", () => goToPage(button.dataset.page)));
$("#create-shipment-button").addEventListener("click", openShipmentDialog);
$("#shipments-create-button").addEventListener("click", openShipmentDialog);
$("#quick-create").addEventListener("click", openShipmentDialog);
$("#quick-view").addEventListener("click", () => {
  goToPage("shipments");
  $("#shipment-search").focus();
});
$("#quick-users").addEventListener("click", () => goToPage("users"));
$("#create-user-button").addEventListener("click", () => openUserDialog());
$("#refresh-button").addEventListener("click", async () => {
  try {
    await loadShipments();
    if (isAdmin()) await loadUsers();
    toast("Dữ liệu đã được làm mới.");
  } catch (error) { toast(error.message, "error"); }
});
$("#shipment-search").addEventListener("input", renderShipments);
$("#status-filter").addEventListener("change", renderShipments);
$("#user-search").addEventListener("input", renderUsers);
$("#role-filter").addEventListener("change", renderUsers);
document.addEventListener("click", event => {
  const detail = event.target.closest("[data-detail]");
  if (detail) showShipment(detail.dataset.detail);
  const editUser = event.target.closest("[data-edit-user]");
  if (editUser) openUserDialog(state.users.find(user => user.id === Number(editUser.dataset.editUser)));
});
$$("[data-close]").forEach(button => button.addEventListener("click", () => $(`#${button.dataset.close}`).close()));
$("#profile-button").addEventListener("click", logout);
$("#header-profile").addEventListener("click", logout);

async function logout() {
  try {
    await api("/api/auth/logout", { method: "POST" });
    state.user = null;
    state.csrf = null;
    renderAuth("login");
  } catch (error) { toast(error.message, "error"); }
}

initialize();
