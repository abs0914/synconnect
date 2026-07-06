/* PhoneLink Business Dialer — web dashboard SPA */
(() => {
"use strict";

const $ = (sel) => document.querySelector(sel);
const TOKEN_KEY = "phonelink_token";
const USER_KEY = "phonelink_user";

const state = {
  user: null,
  devices: [],
  connection: null,
  smsTab: "inbox",
  qrTimer: null,
};

// ---------- API helper ----------
async function api(method, url, body) {
  const headers = { "Content-Type": "application/json" };
  const token = localStorage.getItem(TOKEN_KEY);
  if (token) headers.Authorization = "Bearer " + token;
  const res = await fetch(url, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (res.status === 401 && state.user) { signOut(); throw new Error("Session expired. Sign in again."); }
  let data = null;
  try { data = await res.json(); } catch { /* empty body */ }
  if (!res.ok) throw new Error((data && data.error) || `Request failed (${res.status})`);
  return data;
}

// ---------- Toasts ----------
function toast(msg, kind = "") {
  const el = document.createElement("div");
  el.className = "toast " + kind;
  el.textContent = msg;
  $("#toasts").appendChild(el);
  setTimeout(() => el.remove(), 5000);
}

// ---------- Formatting ----------
const fmtTime = (iso) => iso ? new Date(iso.endsWith("Z") ? iso : iso + "Z").toLocaleString() : "—";
const fmtAgo = (iso) => {
  if (!iso) return "never";
  const s = (Date.now() - new Date(iso.endsWith("Z") ? iso : iso + "Z").getTime()) / 1000;
  if (s < 60) return "just now";
  if (s < 3600) return Math.floor(s / 60) + " min ago";
  if (s < 86400) return Math.floor(s / 3600) + " h ago";
  return Math.floor(s / 86400) + " d ago";
};
const fmtDuration = (sec) => {
  if (!sec) return "0:00";
  return Math.floor(sec / 60) + ":" + String(sec % 60).padStart(2, "0");
};
const esc = (s) => { const d = document.createElement("div"); d.textContent = s ?? ""; return d.innerHTML; };

// ---------- Auth ----------
function showAuth() {
  $("#auth-screen").classList.remove("hidden");
  $("#app").classList.add("hidden");
}
function showApp() {
  $("#auth-screen").classList.add("hidden");
  $("#app").classList.remove("hidden");
  $("#sidebar-user").textContent = `${state.user.fullName} (${state.user.role})`;
  startRealtime();
  refreshDevices();
  navigate(location.hash.replace("#", "") || "dashboard");
}
function signOut() {
  api("POST", "/api/auth/logout").catch(() => {});
  localStorage.removeItem(TOKEN_KEY);
  localStorage.removeItem(USER_KEY);
  state.user = null;
  if (state.connection) { state.connection.stop().catch(() => {}); state.connection = null; }
  showAuth();
}

async function doLogin() {
  $("#login-error").textContent = "";
  try {
    const data = await api("POST", "/api/auth/login", {
      email: $("#login-email").value,
      password: $("#login-password").value,
    });
    onAuthed(data);
  } catch (e) { $("#login-error").textContent = e.message; }
}
async function doRegister() {
  $("#register-error").textContent = "";
  try {
    const data = await api("POST", "/api/auth/register", {
      fullName: $("#reg-name").value,
      email: $("#reg-email").value,
      password: $("#reg-password").value,
    });
    onAuthed(data);
  } catch (e) { $("#register-error").textContent = e.message; }
}
function onAuthed(data) {
  localStorage.setItem(TOKEN_KEY, data.token);
  const user = { userId: data.userId, fullName: data.fullName, email: data.email, role: data.role };
  localStorage.setItem(USER_KEY, JSON.stringify(user));
  state.user = user;
  showApp();
}

// ---------- Realtime (SignalR) ----------
function startRealtime() {
  if (state.connection) return;
  const conn = new signalR.HubConnectionBuilder()
    .withUrl("/hubs/device", { accessTokenFactory: () => localStorage.getItem(TOKEN_KEY) })
    .withAutomaticReconnect()
    .build();

  conn.on("DevicePaired", (d) => {
    toast(`Phone paired: ${d.deviceName}`, "ok");
    $("#pair-status").textContent = `✅ Phone Paired: ${d.deviceName}`;
    $("#pair-status").className = "pair-status ok";
    stopQrCountdown();
    refreshDevices();
  });
  conn.on("DeviceOnline", (d) => { toast(`${d.deviceName} is online`, "ok"); refreshDevices(); });
  conn.on("DeviceOffline", (d) => { toast(`${d.deviceName} went offline`, "warn"); refreshDevices(); });
  conn.on("DeviceStatusUpdated", () => refreshDevices());
  conn.on("CallStatusUpdated", (e) => {
    const labels = { received: "Phone received the command…", dialing: "Dialing…", started: "Call in progress",
      completed: "Call completed", failed: "Call failed" };
    setCallStatus(labels[e.status] || e.status, e.status === "failed" ? "err" : (e.status === "completed" ? "ok" : "warn"));
    if (e.status === "failed" && e.errorMessage) toast("Call failed: " + e.errorMessage, "err");
    loadRecentCallCommands();
  });
  conn.on("SmsStatusUpdated", (e) => {
    const labels = { queued: "Queued on phone…", sending: "Sending…", sent: "SMS sent ✔", failed: "SMS failed" };
    setSmsStatus(labels[e.status] || e.status, e.status === "failed" ? "err" : (e.status === "sent" ? "ok" : "warn"));
    if (e.status === "failed") toast("SMS failed: " + (e.errorMessage || "unknown error"), "err");
    if (e.status === "sent") loadSmsList();
  });
  conn.on("InboxSynced", (e) => { if (e.added > 0) { toast(`${e.added} new SMS synced`); loadSmsList(); } });
  conn.on("CallLogsSynced", (e) => { if (e.added > 0) { toast(`${e.added} call log entries synced`); loadCallHistory(); } });

  conn.start().catch((err) => console.error("SignalR connect failed:", err));
  state.connection = conn;
}

// ---------- Navigation ----------
const pages = ["dashboard", "pair", "phone", "sms", "devices", "settings"];
function navigate(page) {
  if (!pages.includes(page)) page = "dashboard";
  pages.forEach((p) => $("#page-" + p).classList.toggle("hidden", p !== page));
  document.querySelectorAll(".nav-link").forEach((a) =>
    a.classList.toggle("active", a.dataset.page === page));
  if (location.hash !== "#" + page) history.replaceState(null, "", "#" + page);
  if (page === "dashboard") loadDashboard();
  if (page === "phone") { loadCallHistory(); loadRecentCallCommands(); }
  if (page === "sms") loadSmsList();
  if (page === "devices") refreshDevices();
  if (page === "settings") loadSettings();
}
window.addEventListener("hashchange", () => state.user && navigate(location.hash.replace("#", "")));

// ---------- Devices ----------
async function refreshDevices() {
  try { state.devices = await api("GET", "/api/devices"); }
  catch { return; }
  renderConnBadge();
  renderDevicesTable();
  renderDashDevice();
}
function onlineDevice() { return state.devices.find((d) => d.isOnline); }
function renderConnBadge() {
  const badge = $("#phone-status-badge");
  const dev = onlineDevice();
  if (dev) badge.innerHTML = `<span class="dot dot-green"></span> ${esc(dev.deviceName)}`;
  else if (state.devices.length) badge.innerHTML = `<span class="dot dot-orange"></span> Phone offline`;
  else badge.innerHTML = `<span class="dot dot-red"></span> No phone connected`;
}
function renderDevicesTable() {
  const tbody = $("#devices-table tbody");
  tbody.innerHTML = "";
  $("#devices-empty").classList.toggle("hidden", state.devices.length > 0);
  for (const d of state.devices) {
    const tr = document.createElement("tr");
    tr.innerHTML = `
      <td><strong>${esc(d.deviceName)}</strong>${d.isDefault ? ' <span class="badge badge-gray">default</span>' : ""}</td>
      <td>${esc(d.phoneNumber || "—")}</td>
      <td>${d.isOnline ? '<span class="badge badge-green">Online</span>' : '<span class="badge badge-red">Offline</span>'}</td>
      <td>${d.batteryLevel != null ? d.batteryLevel + "%" : "—"}</td>
      <td>${esc(d.networkType || "—")}</td>
      <td>${fmtAgo(d.lastSeenAt)}</td>
      <td>
        ${d.isDefault ? "" : `<button class="btn btn-sm" data-default="${d.id}">Set default</button>`}
        <button class="btn btn-sm btn-danger" data-unpair="${d.id}">Unpair</button>
      </td>`;
    tbody.appendChild(tr);
  }
  tbody.querySelectorAll("[data-unpair]").forEach((b) => b.onclick = async () => {
    if (!confirm("Unpair this device? The Android app will be disconnected.")) return;
    try { await api("POST", `/api/devices/${b.dataset.unpair}/unpair`); toast("Device unpaired"); refreshDevices(); }
    catch (e) { toast(e.message, "err"); }
  });
  tbody.querySelectorAll("[data-default]").forEach((b) => b.onclick = async () => {
    try { await api("POST", `/api/devices/${b.dataset.default}/set-default`); refreshDevices(); }
    catch (e) { toast(e.message, "err"); }
  });
}
function renderDashDevice() {
  const dev = onlineDevice() || state.devices[0];
  $("#dash-device").textContent = dev ? `${dev.deviceName} ${dev.isOnline ? "🟢" : "🔴"}` : "None";
}

// ---------- Dashboard ----------
async function loadDashboard() {
  try {
    const s = await api("GET", "/api/dashboard/stats");
    $("#dash-calls").textContent = s.callsToday;
    $("#dash-sms").textContent = s.smsToday;
    $("#dash-missed").textContent = s.missedCalls;
    $("#dash-sync").textContent = fmtAgo(s.lastSync);
    const ul = $("#dash-activity");
    ul.innerHTML = s.recentActivity.length ? "" : '<li class="muted">No activity yet.</li>';
    for (const a of s.recentActivity) {
      const li = document.createElement("li");
      li.innerHTML = `<span>${esc(a.details)}</span><span class="time">${fmtTime(a.createdAt)}</span>`;
      ul.appendChild(li);
    }
  } catch (e) { console.error(e); }
}

// ---------- Pairing ----------
async function generateQr() {
  const btn = $("#gen-qr-btn");
  btn.disabled = true;
  $("#pair-status").textContent = "";
  try {
    const data = await api("POST", "/api/pairing/create-token");
    $("#qr-box").innerHTML = `<img alt="Pairing QR code" src="data:image/png;base64,${data.qrPngBase64}">`;
    $("#pair-status").textContent = "Waiting for phone to scan…";
    $("#pair-status").className = "pair-status warn";
    startQrCountdown(new Date(data.expiresAt.endsWith("Z") ? data.expiresAt : data.expiresAt + "Z"));
  } catch (e) { toast(e.message, "err"); }
  finally { btn.disabled = false; }
}
function startQrCountdown(expiresAt) {
  stopQrCountdown();
  state.qrTimer = setInterval(() => {
    const left = Math.floor((expiresAt - Date.now()) / 1000);
    if (left <= 0) {
      stopQrCountdown();
      $("#qr-expiry").textContent = "QR code expired — generate a new one.";
      $("#qr-box").innerHTML = '<span class="muted">QR code expired</span>';
      $("#pair-status").textContent = "";
      return;
    }
    $("#qr-expiry").textContent = `Expires in ${Math.floor(left / 60)}:${String(left % 60).padStart(2, "0")}`;
  }, 500);
}
function stopQrCountdown() {
  if (state.qrTimer) { clearInterval(state.qrTimer); state.qrTimer = null; }
  $("#qr-expiry").textContent = "";
}

// ---------- Dialer ----------
function setCallStatus(msg, kind = "") { const el = $("#call-status"); el.textContent = msg; el.className = "call-status " + kind; }

async function placeCall() {
  const number = $("#dial-number").value.trim();
  if (!number) { setCallStatus("Enter a number first.", "err"); return; }
  if (!onlineDevice()) { setCallStatus("No Android phone connected.", "err"); return; }
  $("#call-btn").disabled = true;
  try {
    await api("POST", "/api/calls/create-command", { phoneNumber: number });
    setCallStatus("Command sent to phone…", "warn");
    loadRecentCallCommands();
  } catch (e) { setCallStatus(e.message, "err"); }
  finally { $("#call-btn").disabled = false; }
}

async function loadRecentCallCommands() {
  try {
    const items = await api("GET", "/api/calls/commands?take=8");
    const ul = $("#recent-calls");
    ul.innerHTML = items.length ? "" : '<li class="muted">No calls yet.</li>';
    for (const c of items) {
      const badge = c.status === "completed" ? "badge-green" : c.status === "failed" ? "badge-red" : "badge-orange";
      const li = document.createElement("li");
      li.innerHTML = `<span>${esc(c.phoneNumber)}</span>
        <span><span class="badge ${badge}">${esc(c.status)}</span> <span class="muted">${fmtAgo(c.createdAt)}</span></span>`;
      li.style.cursor = "pointer";
      li.onclick = () => { $("#dial-number").value = c.phoneNumber; };
      ul.appendChild(li);
    }
  } catch { /* ignore */ }
}

async function loadCallHistory() {
  try {
    const params = new URLSearchParams();
    if ($("#hist-range").value) params.set("range", $("#hist-range").value);
    if ($("#hist-type").value) params.set("type", $("#hist-type").value);
    if ($("#hist-search").value.trim()) params.set("search", $("#hist-search").value.trim());
    const data = await api("GET", "/api/calls/history?" + params);
    const tbody = $("#hist-table tbody");
    tbody.innerHTML = "";
    $("#hist-empty").classList.toggle("hidden", data.items.length > 0);
    for (const c of data.items) {
      const typeBadge = c.callType === "missed" ? "badge-red" : c.callType === "incoming" ? "badge-green" : "badge-gray";
      const tr = document.createElement("tr");
      tr.innerHTML = `
        <td>${fmtTime(c.callDateTime)}</td>
        <td>${esc(c.phoneNumber)}</td>
        <td>${esc(c.contactName || "—")}</td>
        <td><span class="badge ${typeBadge}">${esc(c.callType)}</span></td>
        <td>${fmtDuration(c.durationSeconds)}</td>`;
      tbody.appendChild(tr);
    }
  } catch (e) { console.error(e); }
}

// ---------- SMS ----------
function setSmsStatus(msg, kind = "") { const el = $("#sms-status"); el.textContent = msg; el.className = "call-status " + kind; }

function updateSmsCounter() {
  const len = $("#sms-body").value.length;
  const per = len > 0 && /[^\x00-\x7F]/.test($("#sms-body").value) ? 70 : 160;
  const parts = len === 0 ? 1 : Math.ceil(len / per);
  $("#sms-counter").textContent = `${len} / ${per * parts} (${parts} SMS)`;
}

async function sendSms() {
  const number = $("#sms-number").value.trim();
  const body = $("#sms-body").value;
  if (!number || !body.trim()) { setSmsStatus("Recipient and message are required.", "err"); return; }
  if (!onlineDevice()) { setSmsStatus("No Android phone connected.", "err"); return; }
  $("#sms-send-btn").disabled = true;
  try {
    await api("POST", "/api/sms/create-command", { recipientNumber: number, messageBody: body });
    setSmsStatus("Command sent to phone…", "warn");
  } catch (e) { setSmsStatus(e.message, "err"); }
  finally { $("#sms-send-btn").disabled = false; }
}

async function loadSmsList() {
  try {
    const search = $("#sms-search").value.trim();
    const params = search ? "?search=" + encodeURIComponent(search) : "";
    const data = await api("GET", `/api/sms/${state.smsTab}${params}`);
    const ul = $("#sms-list");
    ul.innerHTML = "";
    $("#sms-empty").classList.toggle("hidden", data.items.length > 0);
    for (const m of data.items) {
      const li = document.createElement("li");
      li.className = m.isRead || state.smsTab === "sent" ? "" : "unread";
      li.innerHTML = `
        <div class="sms-head">
          <span class="sms-from">${esc(m.contactName || m.phoneNumber)}</span>
          <span class="muted">${fmtTime(m.messageDateTime)}</span>
        </div>
        <div class="sms-body">${esc(m.messageBody)}</div>`;
      ul.appendChild(li);
    }
  } catch (e) { console.error(e); }
}

// ---------- Settings ----------
async function loadSettings() {
  $("#profile-info").innerHTML = `
    <dt>Name</dt><dd>${esc(state.user.fullName)}</dd>
    <dt>Email</dt><dd>${esc(state.user.email)}</dd>
    <dt>Role</dt><dd>${esc(state.user.role)}</dd>`;
  try {
    const data = await api("GET", "/api/dashboard/audit?pageSize=50");
    const tbody = $("#audit-table tbody");
    tbody.innerHTML = "";
    for (const a of data.items) {
      const tr = document.createElement("tr");
      tr.innerHTML = `<td>${fmtTime(a.createdAt)}</td><td><code>${esc(a.action)}</code></td><td>${esc(a.details)}</td>`;
      tbody.appendChild(tr);
    }
  } catch (e) { console.error(e); }
}

// ---------- Wire up events ----------
$("#login-btn").onclick = doLogin;
$("#register-btn").onclick = doRegister;
$("#login-password").addEventListener("keydown", (e) => e.key === "Enter" && doLogin());
$("#show-register").onclick = (e) => { e.preventDefault(); $("#login-form").classList.add("hidden"); $("#register-form").classList.remove("hidden"); };
$("#show-login").onclick = (e) => { e.preventDefault(); $("#register-form").classList.add("hidden"); $("#login-form").classList.remove("hidden"); };
$("#logout-btn").onclick = signOut;
$("#gen-qr-btn").onclick = generateQr;

$("#keypad").addEventListener("click", (e) => {
  if (e.target.tagName === "BUTTON") $("#dial-number").value += e.target.textContent;
});
$("#dial-clear").onclick = () => { $("#dial-number").value = $("#dial-number").value.slice(0, -1); };
$("#call-btn").onclick = placeCall;
$("#dial-number").addEventListener("keydown", (e) => e.key === "Enter" && placeCall());

$("#hist-refresh").onclick = loadCallHistory;
$("#hist-range").onchange = loadCallHistory;
$("#hist-type").onchange = loadCallHistory;
$("#hist-search").addEventListener("keydown", (e) => e.key === "Enter" && loadCallHistory());

$("#sms-body").addEventListener("input", updateSmsCounter);
$("#sms-send-btn").onclick = sendSms;
$("#sms-refresh").onclick = loadSmsList;
$("#sms-search").addEventListener("keydown", (e) => e.key === "Enter" && loadSmsList());
document.querySelectorAll(".tab").forEach((t) => t.onclick = () => {
  document.querySelectorAll(".tab").forEach((x) => x.classList.remove("active"));
  t.classList.add("active");
  state.smsTab = t.dataset.tab;
  loadSmsList();
});

// ---------- Boot ----------
const savedUser = localStorage.getItem(USER_KEY);
if (localStorage.getItem(TOKEN_KEY) && savedUser) {
  state.user = JSON.parse(savedUser);
  showApp();
} else {
  showAuth();
}
})();
