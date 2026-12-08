/* GHG AntiCheat - panel de detectados (público + modo admin) */
const API_BASE = "https://api.granhermanogaming.com";
const STORAGE_KEY = "ghg.admin.password";
const LEGACY_STORAGE_KEY = "ghg.admin.key";

const $ = (selector) => document.querySelector(selector);
const authWrap = $("#authWrap");
const panel = $("#panel");
const authForm = $("#authForm");
const authError = $("#authError");
const panelError = $("#panelError");
const keyInput = $("#adminKey");
const searchInput = $("#search");
const rowsEl = $("#rows");
const emptyEl = $("#empty");
const totalEl = $("#totalCount");
const shownEl = $("#shownCount");
const visitsSection = $("#visitsSection");
const visitStats = $("#visitStats");
const visitRows = $("#visitRows");
const visitEmpty = $("#visitEmpty");

let adminActive = false;

const escapeHtml = (value) => String(value ?? "")
  .replaceAll("&", "&amp;")
  .replaceAll("<", "&lt;")
  .replaceAll(">", "&gt;")
  .replaceAll('"', "&quot;")
  .replaceAll("'", "&#039;");

const formatDate = (value) => {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value || "-";
  return date.toLocaleString("es-AR", {
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit"
  });
};

const getKey = () => {
  sessionStorage.removeItem(LEGACY_STORAGE_KEY);
  return sessionStorage.getItem(STORAGE_KEY) || "";
};
const headers = () => ({ Accept: "application/json", Authorization: `Bearer ${getKey()}` });

const setAdminChrome = (admin) => {
  const adminButton = $("#adminMode");
  const logoutButton = $("#logout");
  if (adminButton) adminButton.classList.toggle("hidden", admin);
  if (logoutButton) logoutButton.classList.toggle("hidden", !admin);
  const lastHeader = document.querySelector("thead tr th:last-child");
  if (lastHeader) lastHeader.classList.toggle("hidden", !admin);
  if (visitsSection) visitsSection.classList.toggle("hidden", !admin);
};

const showAuth = (message = "") => {
  adminActive = false;
  panel.classList.add("hidden");
  authWrap.classList.remove("hidden");
  authError.textContent = message;
  authError.classList.toggle("visible", Boolean(message));
  setAdminChrome(false);
  keyInput.focus();
};

const showPanel = () => {
  authWrap.classList.add("hidden");
  panel.classList.remove("hidden");
};

const setError = (message) => {
  panelError.textContent = message;
  panelError.classList.toggle("visible", Boolean(message));
};

const parseFindings = (value) => {
  try {
    const parsed = JSON.parse(value || "[]");
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
};

const render = (data, admin) => {
  const rows = Array.isArray(data.detections) ? data.detections : [];
  totalEl.textContent = Number(data.total) || 0;
  shownEl.textContent = rows.length;
  rowsEl.innerHTML = "";
  adminActive = admin;
  setAdminChrome(admin);

  if (!rows.length) {
    emptyEl.classList.remove("hidden");
    return;
  }

  emptyEl.classList.add("hidden");
  const fragment = document.createDocumentFragment();

  for (const row of rows) {
    const tr = document.createElement("tr");
    const findings = parseFindings(row.findings_json);
    const extra = findings.filter((finding) => finding.code !== row.finding_code);
    const status = String(row.status || "").toUpperCase();
    const score = Number(row.score) || 0;
    const game = [row.game_process, admin ? row.game_path : ""].filter(Boolean).join(" · ") || "-";

    tr.innerHTML = `
      <td><div>${escapeHtml(formatDate(row.detected_at))}</div><div class="sub">#${escapeHtml(row.id)} · reporte ${escapeHtml(row.report_id)}</div></td>
      <td>
        <div class="player">${escapeHtml(row.player_name || "Jugador")}</div>
        <div class="sub">SteamID: ${escapeHtml(row.steam_id || "-")}</div>
        ${admin ? `
          <div class="sub">Máquina: ${escapeHtml(row.machine_hash || "-")}</div>
          <div class="sub">Install: ${escapeHtml(row.install_id || "-")}</div>` : ""}
      </td>
      <td class="finding">
        <span class="badge ${status === "DETECTED" ? "detected" : "suspicious"}">${escapeHtml(status || "?")}</span>
        <div>${escapeHtml(row.finding_title || row.summary || "Hallazgo")}</div>
        <div class="detail">${escapeHtml(row.finding_detail || "")}</div>
        ${extra.length ? `
          <details>
            <summary>${extra.length} hallazgo(s) adicional(es)</summary>
            <ul>${extra.map((finding) => `<li><b>${escapeHtml(finding.level || "")}</b> ${escapeHtml(finding.code || "")}: ${escapeHtml(finding.title || "")} — ${escapeHtml(finding.detail || "")}</li>`).join("")}</ul>
          </details>` : ""}
      </td>
      <td><span class="score ${score < 40 ? "low" : "mid"}">${score}</span></td>
      <td><div>${escapeHtml(row.installation || "-")}</div><div class="sub">${escapeHtml(game)}</div><div class="sub">v${escapeHtml(row.client_version || "-")}</div></td>
      <td>${escapeHtml(row.country || "-")}</td>
      ${admin ? `<td><button class="btn btn-danger" type="button" data-delete="${escapeHtml(row.id)}">Borrar</button></td>` : ""}
    `;
    fragment.appendChild(tr);
  }

  rowsEl.appendChild(fragment);
};

const browserOf = (userAgent) => {
  const ua = String(userAgent || "");
  if (!ua) return "—";
  if (/Edg\//.test(ua)) return "Edge";
  if (/OPR\//.test(ua)) return "Opera";
  if (/Chrome\//.test(ua)) return "Chrome";
  if (/Firefox\//.test(ua)) return "Firefox";
  if (/Safari\//.test(ua)) return "Safari";
  return "Otro";
};

const renderVisits = (data) => {
  const visits = Array.isArray(data.visits) ? data.visits : [];
  const summary = data.summary || {};
  const top = Array.isArray(summary.top) ? summary.top : [];

  if (visitStats) {
    const topText = top.length
      ? top.map((item) => `${escapeHtml(item.path || "/")} (${Number(item.count) || 0})`).join(" · ")
      : "—";
    visitStats.innerHTML = `
      <span>Hoy <b>${Number(summary.today) || 0}</b></span>
      <span>Únicos hoy <b>${Number(summary.todayUniques) || 0}</b></span>
      <span>7 días <b>${Number(summary.week) || 0}</b></span>
      <span>Únicos 7d <b>${Number(summary.weekUniques) || 0}</b></span>
      <span class="top-pages">Top: ${topText}</span>
    `;
  }

  if (!visitRows) return;
  visitRows.innerHTML = "";
  visitEmpty?.classList.toggle("hidden", visits.length > 0);
  if (!visits.length) return;

  const fragment = document.createDocumentFragment();
  for (const visit of visits) {
    const tr = document.createElement("tr");
    const location = [visit.country, visit.city].filter(Boolean).join(" · ") || "-";
    const referrer = visit.referrer ? String(visit.referrer) : "directo";
    const userAgent = String(visit.user_agent || "");
    tr.innerHTML = `
      <td>${escapeHtml(formatDate(visit.visited_at))}</td>
      <td><span class="visit-ip">${escapeHtml(visit.ip || "-")}</span></td>
      <td>${escapeHtml(location)}</td>
      <td><span class="visit-path">${escapeHtml(visit.path || "/")}</span></td>
      <td><span class="visit-ref" title="${escapeHtml(referrer)}">${escapeHtml(referrer)}</span></td>
      <td><span class="visit-ua" title="${escapeHtml(userAgent)}">${escapeHtml(browserOf(userAgent))}</span></td>
    `;
    fragment.appendChild(tr);
  }
  visitRows.appendChild(fragment);
};

const loadVisits = async () => {
  if (!adminActive || !getKey()) return;
  try {
    const response = await fetch(`${API_BASE}/api/v1/admin/visits?limit=100&t=${Date.now()}`, {
      headers: headers(),
      cache: "no-store"
    });
    if (response.status === 401) {
      sessionStorage.removeItem(STORAGE_KEY);
      showAuth("Contraseña incorrecta.");
      return;
    }
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    renderVisits(await response.json());
  } catch (error) {
    setError(`No se pudieron cargar las visitas: ${error.message}`);
  }
};

const loadPublic = async () => {
  adminActive = false;
  showPanel();
  setAdminChrome(false);
  setError("");
  const query = searchInput.value.trim();
  const url = `${API_BASE}/api/v1/detections?limit=50&offset=0&q=${encodeURIComponent(query)}`;

  try {
    const response = await fetch(url, { cache: "no-store" });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    render(await response.json(), false);
  } catch (error) {
    setError(`No se pudo cargar el registro: ${error.message}`);
  }
};

const loadAdmin = async () => {
  if (!getKey()) {
    showAuth();
    return;
  }

  setError("");
  const query = searchInput.value.trim();
  const url = `${API_BASE}/api/v1/admin/detections?limit=100&offset=0&q=${encodeURIComponent(query)}`;

  try {
    const response = await fetch(url, { headers: headers(), cache: "no-store" });
    if (response.status === 401) {
      sessionStorage.removeItem(STORAGE_KEY);
      showAuth("Contraseña incorrecta.");
      return;
    }
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    render(await response.json(), true);
    showPanel();
    loadVisits();
  } catch (error) {
    setError(`No se pudo cargar el registro: ${error.message}`);
  }
};

const load = () => (adminActive ? loadAdmin() : loadPublic());

authForm.addEventListener("submit", (event) => {
  event.preventDefault();
  const key = keyInput.value.trim();
  if (!key) {
    authError.textContent = "Ingresá la contraseña.";
    authError.classList.add("visible");
    return;
  }
  sessionStorage.setItem(STORAGE_KEY, key);
  keyInput.value = "";
  authError.classList.remove("visible");
  loadAdmin();
});

$("#refresh").addEventListener("click", load);

$("#refreshVisits")?.addEventListener("click", loadVisits);

$("#adminMode").addEventListener("click", () => {
  if (getKey()) loadAdmin();
  else showAuth();
});

$("#logout").addEventListener("click", () => {
  sessionStorage.removeItem(STORAGE_KEY);
  loadPublic();
});

$("#publicBack").addEventListener("click", () => {
  authError.classList.remove("visible");
  keyInput.value = "";
  loadPublic();
});

searchInput.addEventListener("keydown", (event) => {
  if (event.key === "Enter") {
    event.preventDefault();
    load();
  }
});

rowsEl.addEventListener("click", async (event) => {
  const button = event.target.closest("[data-delete]");
  if (!button || !adminActive) return;
  const id = button.getAttribute("data-delete");
  if (!id || !confirm(`¿Borrar la detección #${id}?`)) return;

  try {
    const response = await fetch(`${API_BASE}/api/v1/admin/detections/${encodeURIComponent(id)}`, {
      method: "DELETE",
      headers: headers()
    });
    if (response.status === 401) {
      sessionStorage.removeItem(STORAGE_KEY);
      showAuth("Contraseña incorrecta.");
      return;
    }
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    load();
  } catch (error) {
    setError(`No se pudo borrar: ${error.message}`);
  }
});

loadPublic();

setInterval(() => {
  if (adminActive) loadVisits();
}, 60000);
