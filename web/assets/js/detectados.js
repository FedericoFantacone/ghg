/* GHG AntiCheat - panel privado de detectados */
const API_BASE = "https://api.granhermanogaming.com";
    const STORAGE_KEY = "ghg.admin.key";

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

    const getKey = () => sessionStorage.getItem(STORAGE_KEY) || "";

    const showAuth = (message = "") => {
      panel.classList.add("hidden");
      authWrap.classList.remove("hidden");
      authError.textContent = message;
      authError.classList.toggle("visible", Boolean(message));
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

    const headers = () => ({
      Accept: "application/json",
      Authorization: `Bearer ${getKey()}`
    });

    const parseFindings = (value) => {
      try {
        const parsed = JSON.parse(value || "[]");
        return Array.isArray(parsed) ? parsed : [];
      } catch {
        return [];
      }
    };

    const render = (data) => {
      const rows = Array.isArray(data.detections) ? data.detections : [];
      totalEl.textContent = Number(data.total) || 0;
      shownEl.textContent = rows.length;
      rowsEl.innerHTML = "";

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
        const game = [row.game_process, row.game_path].filter(Boolean).join(" · ") || "-";

        tr.innerHTML = `
          <td><div>${escapeHtml(formatDate(row.detected_at))}</div><div class="sub">#${escapeHtml(row.id)} · reporte ${escapeHtml(row.report_id)}</div></td>
          <td>
            <div class="player">${escapeHtml(row.player_name || "Jugador")}</div>
            <div class="sub">SteamID: ${escapeHtml(row.steam_id || "-")}</div>
            <div class="sub">Máquina: ${escapeHtml(row.machine_hash || "-")}</div>
            <div class="sub">Install: ${escapeHtml(row.install_id || "-")}</div>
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
          <td><button class="btn btn-danger" type="button" data-delete="${escapeHtml(row.id)}">Borrar</button></td>
        `;
        fragment.appendChild(tr);
      }

      rowsEl.appendChild(fragment);
    };

    const load = async () => {
      if (!getKey()) {
        showAuth();
        return;
      }

      showPanel();
      setError("");
      const query = searchInput.value.trim();
      const url = `${API_BASE}/api/v1/admin/detections?limit=100&offset=0&q=${encodeURIComponent(query)}`;

      try {
        const response = await fetch(url, { headers: headers(), cache: "no-store" });
        if (response.status === 401) {
          sessionStorage.removeItem(STORAGE_KEY);
          showAuth("Clave incorrecta o vencida.");
          return;
        }
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        render(await response.json());
      } catch (error) {
        setError(`No se pudo cargar el registro: ${error.message}`);
      }
    };

    authForm.addEventListener("submit", (event) => {
      event.preventDefault();
      const key = keyInput.value.trim();
      if (!key) {
        authError.textContent = "Ingresá la clave.";
        authError.classList.add("visible");
        return;
      }
      sessionStorage.setItem(STORAGE_KEY, key);
      keyInput.value = "";
      authError.classList.remove("visible");
      load();
    });

    $("#refresh").addEventListener("click", load);
    $("#logout").addEventListener("click", () => {
      sessionStorage.removeItem(STORAGE_KEY);
      showAuth();
    });

    searchInput.addEventListener("keydown", (event) => {
      if (event.key === "Enter") {
        event.preventDefault();
        load();
      }
    });

    rowsEl.addEventListener("click", async (event) => {
      const button = event.target.closest("[data-delete]");
      if (!button) return;
      const id = button.getAttribute("data-delete");
      if (!id || !confirm(`¿Borrar la detección #${id}?`)) return;

      try {
        const response = await fetch(`${API_BASE}/api/v1/admin/detections/${encodeURIComponent(id)}`, {
          method: "DELETE",
          headers: headers()
        });
        if (response.status === 401) {
          sessionStorage.removeItem(STORAGE_KEY);
          showAuth("Clave incorrecta o vencida.");
          return;
        }
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        load();
      } catch (error) {
        setError(`No se pudo borrar: ${error.message}`);
      }
    });

    if (getKey()) load(); else showAuth();
