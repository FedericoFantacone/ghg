/* ============================================================
   GHG · landing, servidores en vivo y descarga
   ============================================================ */

(() => {
  "use strict";

  const $ = (sel, root = document) => root.querySelector(sel);
  const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));

  const siteHost = window.location.hostname.replace(/^www\./i, "").toLowerCase();
  const isGhgDomain = siteHost === "granhermanogaming.com" || siteHost.endsWith(".granhermanogaming.com");
  const defaultApiBase = isGhgDomain
    ? "https://api.granhermanogaming.com"
    : "https://api.ghg.liminal-code.com";

  const API_BASE = (window.GHG_API_BASE || defaultApiBase).replace(/\/+$/, "");

  /* ----------------------------- Header ----------------------------- */

  const header = $("#header");
  const onScroll = () => {
    if (header) header.classList.toggle("scrolled", window.scrollY > 8);
  };
  onScroll();
  window.addEventListener("scroll", onScroll, { passive: true });

  /* ----------------------------- Mobile nav ----------------------------- */

  const menuToggle = $("#menuToggle");
  const mainNav = $("#mainNav");

  const closeNav = () => {
    if (!mainNav || !menuToggle) return;
    mainNav.classList.remove("open");
    menuToggle.setAttribute("aria-expanded", "false");
    menuToggle.setAttribute("aria-label", "Abrir menú");
  };

  if (menuToggle && mainNav) {
    menuToggle.addEventListener("click", () => {
      const isOpen = mainNav.classList.toggle("open");
      menuToggle.setAttribute("aria-expanded", String(isOpen));
      menuToggle.setAttribute("aria-label", isOpen ? "Cerrar menú" : "Abrir menú");
    });

    $$("a", mainNav).forEach((a) => a.addEventListener("click", closeNav));

    document.addEventListener("click", (event) => {
      if (!mainNav.classList.contains("open")) return;
      if (mainNav.contains(event.target) || menuToggle.contains(event.target)) return;
      closeNav();
    });

    document.addEventListener("keydown", (event) => {
      if (event.key === "Escape") closeNav();
    });
  }

  /* ----------------------------- Active section ----------------------------- */

  const navLinks = $$(".main-nav a[href^='#']");
  const sections = navLinks
    .map((link) => {
      const id = link.getAttribute("href");
      return id && id.length > 1 ? document.querySelector(id) : null;
    })
    .filter(Boolean);

  if ("IntersectionObserver" in window && sections.length) {
    const navObserver = new IntersectionObserver(
      (entries) => {
        entries.forEach((entry) => {
          if (!entry.isIntersecting) return;
          const id = `#${entry.target.id}`;
          navLinks.forEach((link) => {
            link.classList.toggle("active", link.getAttribute("href") === id);
          });
        });
      },
      { rootMargin: "-35% 0px -55% 0px", threshold: 0 }
    );
    sections.forEach((section) => navObserver.observe(section));
  }

  /* ----------------------------- Toast + clipboard ----------------------------- */

  const toast = $("#toast");
  let toastTimer;

  const showToast = (message) => {
    if (!toast) return;
    toast.textContent = message;
    toast.classList.add("show");
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => toast.classList.remove("show"), 2400);
  };

  const copyText = async (text) => {
    try {
      if (navigator.clipboard && window.isSecureContext) {
        await navigator.clipboard.writeText(text);
        return true;
      }
    } catch {
      /* legacy fallback */
    }

    try {
      const helper = document.createElement("textarea");
      helper.value = text;
      helper.setAttribute("readonly", "");
      helper.style.position = "fixed";
      helper.style.opacity = "0";
      helper.style.pointerEvents = "none";
      document.body.appendChild(helper);
      helper.select();
      const ok = document.execCommand("copy");
      document.body.removeChild(helper);
      return ok;
    } catch {
      return false;
    }
  };

  document.addEventListener("click", async (event) => {
    const copyTarget = event.target.closest("[data-copy]");
    const connectTarget = event.target.closest("[data-connect]");

    if (copyTarget) {
      event.preventDefault();
      const value = copyTarget.getAttribute("data-copy");
      if (!value) return;
      const ok = await copyText(value);
      showToast(ok ? "IP copiada al portapapeles" : "No se pudo copiar. Copiala manualmente.");
      return;
    }

    if (connectTarget) {
      event.preventDefault();
      const ip = connectTarget.getAttribute("data-ip") || "";
      const url = connectTarget.getAttribute("data-connect") || "";
      if (ip) await copyText(ip);
      showToast(ip ? "IP copiada. Abriendo Steam…" : "Abriendo Counter-Strike…");
      if (url) {
        window.setTimeout(() => {
          window.location.href = url;
        }, 180);
      }
    }
  });

  /* ----------------------------- FAQ: one open at a time ----------------------------- */

  const faqItems = $$(".faq-item");
  faqItems.forEach((item) => {
    item.addEventListener("toggle", () => {
      if (!item.open) return;
      faqItems.forEach((other) => {
        if (other !== item) other.open = false;
      });
    });
  });

  /* ----------------------------- Release manifest ----------------------------- */

  const FALLBACK = {
    version: "latest",
    size: "Ejecutable portable",
    sha256: "",
    url: "https://github.com/FedericoFantacone/ghg/releases/latest/download/GHG-AntiCheat.exe",
  };

  const formatSize = (value) => {
    const bytes = Number(value);
    if (!Number.isFinite(bytes) || bytes <= 0) return value ? String(value) : "—";
    return bytes >= 1024 * 1024
      ? `${(bytes / 1024 / 1024).toFixed(1)} MB`
      : `${Math.max(1, Math.round(bytes / 1024))} KB`;
  };

  const updateReleaseUI = (release) => {
    if (!release) return;

    const version = String(release.version || FALLBACK.version).replace(/^v/i, "").trim();
    const isLatest = !version || version.toLowerCase() === "latest";
    const prefix = isLatest ? "última" : `v${version}`;

    const headerVersion = $("#headerVersion");
    const heroVersion = $("#heroVersion");
    const downloadVersion = $("#downloadVersion");
    const fileVersion = $("#fileVersion");
    const downloadSize = $("#downloadSize");
    const downloadSizeInline = $("#downloadSizeInline");
    const fileHash = $("#fileHash");
    const copyHash = $("#copyHash");
    const downloadBtn = $("#downloadBtn");

    if (headerVersion) headerVersion.textContent = prefix;
    if (heroVersion) heroVersion.textContent = prefix;
    if (downloadVersion) downloadVersion.textContent = isLatest ? "GHG AntiCheat (última versión)" : `GHG AntiCheat v${version}`;
    if (fileVersion) fileVersion.textContent = isLatest ? "última" : version;

    if (release.size) {
      const size = formatSize(release.size);
      if (downloadSize) downloadSize.textContent = size;
      if (downloadSizeInline) downloadSizeInline.textContent = size;
    }

    if (release.sha256 && fileHash) {
      const hash = String(release.sha256).toLowerCase();
      fileHash.textContent = `${hash.slice(0, 16)}…${hash.slice(-8)}`;
      fileHash.title = hash;
      if (copyHash) {
        copyHash.setAttribute("data-copy", hash);
        copyHash.hidden = false;
      }
    }

    if (downloadBtn && release.url) {
      const downloadUrl = String(release.url);
      const isStableAlias = /\/api\/v1\/download\/?$/i.test(downloadUrl);
      if (!isStableAlias) {
        downloadBtn.setAttribute("href", downloadUrl);
        downloadBtn.setAttribute("download", "");
      }
    }
  };

  const readJson = async (url, timeoutMs) => {
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), timeoutMs);
    try {
      const response = await fetch(url, {
        signal: controller.signal,
        headers: { Accept: "application/json" },
        cache: "no-store",
      });
      if (!response.ok) return null;
      return await response.json();
    } catch {
      return null;
    } finally {
      clearTimeout(timeout);
    }
  };

  const loadRelease = async () => {
    const remote = await readJson(`${API_BASE}/api/v1/version/latest`, 4500);
    if (remote && typeof remote === "object") {
      updateReleaseUI(remote.release || remote);
      return;
    }

    const local = await readJson("downloads/release.json", 3000);
    if (local && typeof local === "object") {
      updateReleaseUI(local.release || local);
    } else {
      updateReleaseUI(FALLBACK);
    }
  };

  loadRelease();

  /* ----------------------------- Server status ----------------------------- */

  const serverCards = $$(".server-card[data-live]");
  const panelRows = $$(".panel-servers [data-panel]");
  const ROSTER_MAX_AGE = 3 * 60 * 1000;

  let latestDataAt = 0;
  let hasData = false;

  const parseTime = (value) => {
    const time = Date.parse(value || "");
    return Number.isFinite(time) ? time : 0;
  };

  const isFresh = (server, key = "updatedAt", maxAge = 120000) => {
    const time = parseTime(server?.[key]);
    return time > 0 && Date.now() - time < maxAge;
  };

  const playerNames = (server) => {
    const list = Array.isArray(server?.playerList) ? server.playerList : [];
    return list
      .map((entry) => (typeof entry === "string" ? entry : entry?.name))
      .filter((name) => typeof name === "string" && name.trim())
      .map((name) => name.trim());
  };

  const hasScores = (server) =>
    server &&
    server.scoreCT !== null && server.scoreCT !== undefined &&
    server.scoreTT !== null && server.scoreTT !== undefined &&
    Number.isFinite(Number(server.scoreCT)) && Number.isFinite(Number(server.scoreTT));

  const previewText = (server) => {
    if (!server) return "Sin datos del servidor";
    if (server.stale) return "Sin señal del servidor";
    if (server.players <= 0) return "Servidor vacío · entrá y arrancá";
    if (hasScores(server)) {
      return `CT ${server.scoreCT} · ${server.scoreTT} TT · Click para ver`;
    }
    return "Click para ver jugadores";
  };

  const entryName = (entry) => (typeof entry === "string" ? entry : entry?.name);
  const entryNumber = (entry, key) =>
    entry && typeof entry === "object" && Number.isFinite(Number(entry[key]))
      ? String(entry[key])
      : "—";

  const sortByFrags = (entries) =>
    [...entries].sort((a, b) => {
      const fa = Number(a?.frags);
      const fb = Number(b?.frags);
      return (Number.isFinite(fb) ? fb : -Infinity) - (Number.isFinite(fa) ? fa : -Infinity);
    });

  const teamKey = (entry) => {
    const team = String(entry?.team || "").toUpperCase();
    return team === "CT" || team === "TT" || team === "SPEC" ? team : "SPEC";
  };

  const teamRow = (entry) => {
    const name = entryName(entry);
    if (!name) return "";
    return `<li class="team-row">
      <span class="team-player" title="${escapeAttr(name)}">${escapeHtml(name)}</span>
      <span class="team-k">${entryNumber(entry, "frags")}</span>
      <span class="team-d">${entryNumber(entry, "deaths")}</span>
    </li>`;
  };

  const specRow = (entry) => {
    const name = entryName(entry);
    if (!name) return "";
    return `<li class="spec-row">
      <span class="team-player" title="${escapeAttr(name)}">${escapeHtml(name)}</span>
    </li>`;
  };

  const teamColumn = (team, entries) => `
    <div class="team-col team-${team.toLowerCase()}">
      <div class="team-col-head">
        <span class="team-label">${team}</span>
        <span class="team-count">${entries.length}</span>
      </div>
      <div class="team-col-labels"><span>Jugador</span><span>K</span><span>D</span></div>
      ${entries.length
        ? `<ol class="team-list">${entries.map(teamRow).join("")}</ol>`
        : `<div class="team-empty">Sin jugadores</div>`}
    </div>`;

  const rosterNode = (server, names) => {
    if (!server || server.stale) {
      return `<div class="roster-empty">No hay conexión con este servidor en este momento.</div>`;
    }

    if (!server.players) {
      return `<div class="roster-empty"><b>Servidor vacío.</b> Sé el primero en entrar.</div>`;
    }

    const fresh = isFresh(server, "playersUpdatedAt", ROSTER_MAX_AGE);
    if (!fresh || !names.length) {
      return `<div class="roster-empty">La lista de nombres no está disponible ahora.<br><b>${server.players}</b> jugador${server.players === 1 ? "" : "es"} conectado${server.players === 1 ? "" : "s"}.</div>`;
    }

    const entries = (Array.isArray(server.playerList) ? server.playerList : [])
      .filter((entry) => entryName(entry));

    const hasTeams = entries.some(
      (entry) => entry && typeof entry === "object" &&
        ["CT", "TT", "SPEC"].includes(String(entry.team || "").toUpperCase())
    );

    // Compatibilidad con datos viejos sin equipo: lista simple.
    if (!hasTeams) {
      const sorted = sortByFrags(entries);
      return `<div class="roster-head"><span>#</span><span>Jugador</span><span>Frags</span></div>
        <ol class="roster-list">${sorted.map((entry, index) => {
          const name = entryName(entry);
          return `<li class="roster-row${index === 0 ? " is-top" : ""}">
            <span class="roster-pos">${String(index + 1).padStart(2, "0")}</span>
            <span class="roster-name" title="${escapeAttr(name)}">${escapeHtml(name)}</span>
            <span class="roster-frags">${entryNumber(entry, "frags")}</span>
          </li>`;
        }).join("")}</ol>`;
    }

    const groups = { CT: [], TT: [], SPEC: [] };
    entries.forEach((entry) => groups[teamKey(entry)].push(entry));
    groups.CT = sortByFrags(groups.CT);
    groups.TT = sortByFrags(groups.TT);
    groups.SPEC = sortByFrags(groups.SPEC);

    const scoreCT = Number.isFinite(Number(server.scoreCT)) ? Number(server.scoreCT) : 0;
    const scoreTT = Number.isFinite(Number(server.scoreTT)) ? Number(server.scoreTT) : 0;

    return `<div class="match-panel">
      <div class="match-bar" title="Rondas ganadas">
        <span class="match-side ct">CT</span>
        <span class="match-points"><b>${scoreCT}</b><i>:</i><b>${scoreTT}</b></span>
        <span class="match-side tt">TT</span>
      </div>
      <div class="team-grid">
        ${teamColumn("CT", groups.CT)}
        ${teamColumn("TT", groups.TT)}
      </div>
      ${groups.SPEC.length ? `<div class="spec-block">
        <div class="spec-head">
          <span class="team-label spec">SPEC</span>
          <span class="team-count">${groups.SPEC.length}</span>
        </div>
        <ol class="spec-list">${groups.SPEC.map(specRow).join("")}</ol>
      </div>` : ""}
    </div>`;
  };

  const escapeHtml = (value) =>
    String(value)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;")
      .replace(/'/g, "&#39;");

  const escapeAttr = (value) => escapeHtml(value).replace(/`/g, "&#96;");

  const setBar = (el, players, max) => {
    if (!el) return;
    const total = Number(max) > 0 ? Number(max) : 32;
    const pct = Math.max(0, Math.min(100, (Number(players) / total) * 100));
    el.style.width = `${pct}%`;
  };

  const renderCard = (card, server) => {
    const count = card.querySelector(".live-count");
    const max = card.querySelector(".cap-max");
    const bar = card.querySelector(".capacity-bar i");
    const state = card.querySelector(".live-state");
    const map = card.querySelector(".live-map");
    const preview = card.querySelector(".live-preview");
    const ping = card.querySelector(".live-ping");
    const roster = card.querySelector(".live-roster");

    card.classList.remove("is-online", "is-offline", "is-stale");

    if (!server) {
      card.classList.add("is-offline");
      if (state) state.textContent = "OFFLINE";
      if (count) count.textContent = "—";
      if (max) max.textContent = "/ —";
      if (bar) bar.style.width = "0%";
      if (map) map.textContent = "—";
      if (preview) preview.textContent = "Sin datos del servidor";
      if (ping) ping.textContent = "—";
      if (roster) roster.innerHTML = `<div class="roster-empty">No hay conexión con este servidor en este momento.</div>`;
      return;
    }

    const names = playerNames(server);
    const online = !server.stale;

    card.classList.add(online ? "is-online" : "is-stale");
    if (!online) card.classList.add("is-offline");

    if (state) state.textContent = online ? "ONLINE" : "SIN SEÑAL";
    if (count) count.textContent = online ? String(server.players ?? 0) : "—";
    if (max) max.textContent = `/ ${Number(server.maxPlayers) > 0 ? server.maxPlayers : "—"}`;
    if (bar) setBar(bar, online ? server.players : 0, server.maxPlayers);
    if (map) map.textContent = server.map || "—";
    if (preview) preview.textContent = previewText(server);
    if (ping) {
      ping.textContent = Number.isFinite(Number(server.ping)) ? `${server.ping} ms` : "—";
    }
    if (roster) roster.innerHTML = rosterNode(server, names);
  };

  const renderPanel = (byAddress) => {
    let total = 0;
    let live = 0;

    panelRows.forEach((row) => {
      const server = byAddress.get(row.dataset.panel);
      const count = row.querySelector(".panel-count");
      const map = row.querySelector(".panel-map");
      const bar = row.querySelector(".panel-bar i");

      if (!server || server.stale) {
        if (count) count.textContent = "—";
        if (map) map.textContent = "—";
        if (bar) bar.style.width = "0%";
        return;
      }

      total += Number(server.players) || 0;
      live += 1;
      if (count) count.textContent = `${server.players}/${server.maxPlayers || "—"}`;
      if (map) map.textContent = server.map || "—";
      if (bar) setBar(bar, server.players, server.maxPlayers);
    });

    const totalEls = [$("#networkTotal"), $("#heroPlayers")];
    totalEls.forEach((el) => {
      if (el) el.textContent = String(total);
    });

    const liveCount = $("#serversLiveCount");
    const totalCount = $("#serversTotalCount");
    if (liveCount) liveCount.textContent = String(live).padStart(2, "0");
    if (totalCount) totalCount.textContent = String(total);

    const line = $("#networkLine");
    if (line) {
      if (live === 0) {
        line.textContent = "Sin señal de los servidores · reconectando…";
      } else {
        line.innerHTML = `<b>${total}</b> jugador${total === 1 ? "" : "es"} en <b>${live}</b> servidor${live === 1 ? "" : "es"} · data en vivo`;
      }
    }
  };

  const formatAgo = (timestamp) => {
    if (!timestamp) return "—";
    const seconds = Math.max(0, Math.round((Date.now() - timestamp) / 1000));
    if (seconds < 5) return "menos de 5 s";
    if (seconds < 60) return `${seconds} s`;
    const minutes = Math.round(seconds / 60);
    return `${minutes} min`;
  };

  const updateAgo = () => {
    const el = $("#updatedAgo");
    if (!el) return;
    if (!latestDataAt) {
      el.textContent = hasData ? "un rato" : "—";
      return;
    }
    el.textContent = formatAgo(latestDataAt);
  };

  const loadServerStatus = async () => {
    if (!serverCards.length) return;

    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 6000);

    try {
      const response = await fetch(`${API_BASE}/api/v1/servers`, {
        signal: controller.signal,
        headers: { Accept: "application/json" },
        cache: "no-store",
      });
      if (!response.ok) throw new Error(`HTTP ${response.status}`);

      const data = await response.json();
      const servers = Array.isArray(data.servers) ? data.servers : [];
      const byAddress = new Map(servers.map((server) => [server.address, server]));

      serverCards.forEach((card) => renderCard(card, byAddress.get(card.dataset.live)));
      renderPanel(byAddress);

      latestDataAt = servers.reduce((newest, server) => {
        const time = parseTime(server?.updatedAt);
        return time > newest ? time : newest;
      }, 0);
      hasData = true;
    } catch {
      serverCards.forEach((card) => {
        card.classList.remove("is-online");
        card.classList.add("is-offline");
        const state = card.querySelector(".live-state");
        if (state) state.textContent = "SIN SEÑAL";
      });

      const line = $("#networkLine");
      if (line && !hasData) line.textContent = "No se pudo conectar con el backend de GHG";
    } finally {
      clearTimeout(timeout);
      updateAgo();
    }
  };

  loadServerStatus();
  setInterval(loadServerStatus, 15000);

  /* ----------------------------- Mix history ----------------------------- */

  const mixList = $("#mixList");
  const mixPagination = $("#mixPagination");
  const mixDateInput = $("#mixDate");
  const mixTodayButton = $("#mixToday");
  const mixClearButton = $("#mixClear");
  const mixFilterStatus = $("#mixFilterStatus");
  const mixServerButtons = $$(".mix-filter-btn[data-server]");
  const MIX_PAGE_SIZE = 10;
  const MIX_SERVER_LABELS = {
    "45.235.98.64:27015": "MIX 1",
    "45.235.99.18:27043": "MIX 2",
    "45.235.99.18:27016": "MIX 3",
  };
  let mixPage = 1;
  let mixTotalPages = 1;
  let lastMixSignature = null;
  let mixServer = "";
  let mixDate = "";

  const mixDateFormat = new Intl.DateTimeFormat("es-AR", {
    timeZone: "America/Argentina/Buenos_Aires",
    day: "2-digit",
    month: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  });

  const reasonLabels = {
    normal: "Normal",
    liquidated: "Fulminado 10-0",
    surrender: "Surrender",
    interrupted: "Interrumpido",
  };

  const formatMixDate = (value) => {
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return "—";
    const parts = mixDateFormat.formatToParts(date);
    const get = (type) => parts.find((part) => part.type === type)?.value ?? "";
    const pad = (value) => String(value).padStart(2, "0");
    return `${pad(get("day"))}/${pad(get("month"))} · ${pad(get("hour"))}:${pad(get("minute"))}`;
  };

  const todayInArgentina = () => {
    const parts = new Intl.DateTimeFormat("en-CA", {
      timeZone: "America/Argentina/Buenos_Aires",
      year: "numeric",
      month: "2-digit",
      day: "2-digit",
    }).formatToParts(new Date());
    const get = (type) => parts.find((part) => part.type === type)?.value ?? "";
    return `${get("year")}-${get("month")}-${get("day")}`;
  };

  const formatFilterDate = (value) => {
    const [year, month, day] = String(value ?? "").split("-");
    return year && month && day ? `${day}/${month}/${year}` : String(value ?? "");
  };

  const formatDuration = (seconds) => {
    const minutes = Math.max(0, Math.round(Number(seconds) / 60));
    return `${minutes} min`;
  };

  const mixCard = (mix) => {
    const players = Array.isArray(mix.players) ? mix.players : [];
    const winner = mix.winner === "CT" || mix.winner === "TT" ? mix.winner : null;
    const winnerClass = winner ? winner.toLowerCase() : "";
    const winnerLabel = winner ? `GANÓ ${winner}` : "SIN RESULTADO";
    const reason = reasonLabels[mix.endReason] || "Normal";

    const teamOf = (player) => String(player.team || "").toUpperCase();
    const byKills = (a, b) =>
      (Number(b.kills) || 0) - (Number(a.kills) || 0) ||
      (Number(b.assists) || 0) - (Number(a.assists) || 0) ||
      (Number(a.deaths) || 0) - (Number(b.deaths) || 0);

    const kdaOf = (player) => {
      const kills = Number(player.kills) || 0;
      const assists = Number(player.assists) || 0;
      const deaths = Number(player.deaths) || 0;
      return deaths > 0 ? (kills + assists) / deaths : kills + assists;
    };

    const betterMvp = (candidate, current) => {
      const candidateKda = kdaOf(candidate);
      const currentKda = kdaOf(current);
      if (candidateKda !== currentKda) return candidateKda > currentKda;

      const candidateKills = Number(candidate.kills) || 0;
      const currentKills = Number(current.kills) || 0;
      if (candidateKills !== currentKills) return candidateKills > currentKills;

      const candidateAssists = Number(candidate.assists) || 0;
      const currentAssists = Number(current.assists) || 0;
      if (candidateAssists !== currentAssists) return candidateAssists > currentAssists;

      const candidateDeaths = Number(candidate.deaths) || 0;
      const currentDeaths = Number(current.deaths) || 0;
      if (candidateDeaths !== currentDeaths) return candidateDeaths < currentDeaths;

      return String(candidate.name || "").localeCompare(String(current.name || "")) < 0;
    };

    const leftPlayers = players
      .filter((player) => {
        if (!player.left) return false;
        const stats = (Number(player.kills) || 0) + (Number(player.deaths) || 0) + (Number(player.assists) || 0);
        return stats > 0;
      })
      .sort(byKills);
    const activePlayers = players
      .filter((player) => !player.left && (teamOf(player) === "CT" || teamOf(player) === "TT"))
      .sort(byKills);
    const ctPlayers = activePlayers.filter((player) => teamOf(player) === "CT");
    const ttPlayers = activePlayers.filter((player) => teamOf(player) === "TT");
    const totalPlayers = activePlayers.length + leftPlayers.length;
    const mvpPlayer = activePlayers.reduce(
      (best, player) => (best === null || betterMvp(player, best) ? player : best),
      null
    );

    const playerRow = (player, isMvp = false) => {
      const kdValue = Number.isFinite(Number(player.kd)) ? Number(player.kd) : kdaOf(player);
      const kd = kdValue.toFixed(2);
      const kdTier = kdValue >= 2.1 ? " is-high" : kdValue < 1 ? " is-low" : " is-neutral";
      return `<li class="mix-team-row${isMvp ? " is-mvp" : ""}">
        <span class="mix-team-name" title="${escapeAttr(player.name)}">${escapeHtml(player.name)}</span>
        <span class="mix-team-stat">${Number(player.kills) || 0}</span>
        <span class="mix-team-stat">${Number(player.assists) || 0}</span>
        <span class="mix-team-stat">${Number(player.deaths) || 0}</span>
        <span class="mix-team-kd${kdTier}" title="K/D con asistencias sumadas a kills">${kd}</span>
      </li>`;
    };

    const teamColumn = (team, list, score) => `
      <div class="mix-team mix-team-${team.toLowerCase()}">
        <div class="mix-team-head">
          <span class="team-label ${team.toLowerCase()}">${team}</span>
          <span class="mix-team-score">${Number(score) || 0}</span>
        </div>
        <div class="mix-team-labels"><span>Jugador</span><span>K</span><span>A</span><span>D</span><span>K/D</span></div>
        <ol class="mix-team-list">${list.length ? list.map((player) => playerRow(player, player === mvpPlayer)).join("") : `<li class="mix-team-empty">Sin jugadores</li>`}</ol>
      </div>`;

    const leftBlock = leftPlayers.length
      ? `<div class="mix-left">
          <div class="mix-left-head">
            <span class="mix-left-label">Left</span>
            <span class="mix-left-text">Abandonaron el mix</span>
          </div>
          <div class="mix-left-labels"><span>Jugador</span><span>K</span><span>A</span><span>D</span><span>K/D</span></div>
          <ol class="mix-left-list">${leftPlayers.map((player) => playerRow(player, false)).join("")}</ol>
        </div>`
      : "";

    let mvp = "";
    if (mvpPlayer) {
      mvp = `<span class="mix-mvp"><span class="mix-mvp-star" aria-hidden="true">★</span> MVP <b>${escapeHtml(mvpPlayer.name)}</b></span>`;
    } else if (mix.mvpName) {
      mvp = `<span class="mix-mvp"><span class="mix-mvp-star" aria-hidden="true">★</span> MVP <b>${escapeHtml(mix.mvpName)}</b></span>`;
    }

    return `<article class="mix-card" data-mix-id="${Number(mix.id) || 0}">
      <button class="mix-summary" type="button" aria-expanded="false">
        <span class="mix-ident">
          <span class="mix-server">${escapeHtml(mix.serverLabel || mix.server || "Servidor")}</span>
          <span class="mix-date">${formatMixDate(mix.endedAt)}</span>
        </span>
        ${mvp || `<span class="mix-mvp" aria-hidden="true"></span>`}
        <span class="mix-map">${escapeHtml(mix.map || "-")}</span>
        <span class="mix-score"><b class="ct">${Number(mix.scoreCT) || 0}</b><i>:</i><b class="tt">${Number(mix.scoreTT) || 0}</b></span>
        <span class="mix-winner ${winnerClass}">${winnerLabel}</span>
        <span class="mix-duration">${formatDuration(mix.duration)}</span>
        <span class="mix-chevron" aria-hidden="true">+</span>
      </button>
      <div class="mix-detail">
        <div class="mix-meta">
          <span>${reason}</span>
          <span>${totalPlayers} jugadores</span>
        </div>
        <div class="mix-teams">
          ${teamColumn("CT", ctPlayers, mix.scoreCT)}
          ${teamColumn("TT", ttPlayers, mix.scoreTT)}
        </div>
        ${leftBlock}
      </div>
    </article>`;
  };

  const renderPagination = (totalPages) => {
    if (!mixPagination) return;

    if (totalPages <= 1) {
      mixPagination.hidden = true;
      mixPagination.innerHTML = "";
      return;
    }

    mixPagination.hidden = false;

    const parts = [];
    const pageButton = (page, label, active = false, disabled = false) => {
      const classes = `mix-page-btn${active ? " active" : ""}`;
      const attrs = [
        `class="${classes}"`,
        `type="button"`,
        `data-page="${page}"`,
        disabled ? "disabled" : "",
        active ? 'aria-current="page"' : "",
      ].filter(Boolean).join(" ");
      return `<button ${attrs}>${label}</button>`;
    };

    parts.push(pageButton(mixPage - 1, "&lsaquo;", false, mixPage <= 1));

    const start = Math.max(1, mixPage - 2);
    const end = Math.min(totalPages, mixPage + 2);

    if (start > 1) {
      parts.push(pageButton(1, "1", mixPage === 1));
      if (start > 2) parts.push('<span class="mix-page-ellipsis">…</span>');
    }

    for (let page = start; page <= end; page++) {
      parts.push(pageButton(page, String(page), page === mixPage));
    }

    if (end < totalPages) {
      if (end < totalPages - 1) parts.push('<span class="mix-page-ellipsis">…</span>');
      parts.push(pageButton(totalPages, String(totalPages), mixPage === totalPages));
    }

    parts.push(pageButton(mixPage + 1, "&rsaquo;", false, mixPage >= totalPages));
    parts.push(`<span class="mix-page-info">Página ${mixPage} de ${totalPages}</span>`);

    mixPagination.innerHTML = parts.join("");
  };

  const loadMixes = async () => {
    if (!mixList) return;

    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 6000);
    const requestedPage = mixPage;
    const offset = (mixPage - 1) * MIX_PAGE_SIZE;
    const params = new URLSearchParams({
      limit: String(MIX_PAGE_SIZE),
      offset: String(offset),
    });
    if (mixServer) params.set("server", mixServer);
    if (mixDate) params.set("date", mixDate);

    try {
      const response = await fetch(
        `${API_BASE}/api/v1/mixes?${params.toString()}`,
        {
          signal: controller.signal,
          headers: { Accept: "application/json" },
          cache: "no-store",
        }
      );
      if (!response.ok) throw new Error(`HTTP ${response.status}`);

      const data = await response.json();
      const mixes = Array.isArray(data.mixes) ? data.mixes : [];
      const totalPages = Math.max(1, Number(data.totalPages) || 1);
      const total = Number(data.total) || 0;

      syncMixFilters();
      updateMixFilterStatus(total);

      if (!mixes.length && requestedPage > 1 && requestedPage > totalPages) {
        mixPage = Math.max(1, totalPages);
        return loadMixes();
      }

      mixTotalPages = totalPages;
      renderPagination(totalPages);

      const signature = `${mixServer}|${mixDate}|${requestedPage}:` + mixes.map((mix) => mix.id).join(",");
      if (lastMixSignature !== null && signature === lastMixSignature) return;
      lastMixSignature = signature;

      if (!mixes.length) {
        mixList.innerHTML = mixServer || mixDate
          ? `<div class="mix-empty">No hay mixes para ese filtro. Probá con otro servidor o fecha.</div>`
          : `<div class="mix-empty">Todavía no hay mixes registrados. Cuando se juegue el próximo, aparece acá.</div>`;
        return;
      }

      mixList.innerHTML = mixes.map(mixCard).join("");
    } catch {
      if (!mixList.querySelector(".mix-card")) {
        mixList.innerHTML = `<div class="mix-empty">No se pudieron cargar los mixes.</div>`;
      }
    } finally {
      clearTimeout(timeout);
    }
  };

  const syncMixFilters = () => {
    mixServerButtons.forEach((button) => {
      button.classList.toggle("is-active", (button.dataset.server || "") === mixServer);
    });
    if (mixDateInput) mixDateInput.value = mixDate;
    mixTodayButton?.classList.toggle("is-active", Boolean(mixDate) && mixDate === todayInArgentina());
    if (mixClearButton) mixClearButton.hidden = !mixServer && !mixDate;
  };

  const updateMixFilterStatus = (total) => {
    if (!mixFilterStatus) return;
    const parts = [];
    if (mixServer) parts.push(MIX_SERVER_LABELS[mixServer] || mixServer);
    if (mixDate) parts.push(formatFilterDate(mixDate));
    const count = `${total} mix${total === 1 ? "" : "es"}`;
    mixFilterStatus.textContent = parts.length ? `${parts.join(" · ")} · ${count}` : count;
  };

  const applyMixFilters = () => {
    mixPage = 1;
    lastMixSignature = null;
    syncMixFilters();
    loadMixes();
  };

  if (mixList) {
    mixList.addEventListener("click", (event) => {
      const summary = event.target.closest(".mix-summary");
      if (!summary) return;
      const card = summary.closest(".mix-card");
      if (!card) return;
      const open = card.classList.toggle("open");
      summary.setAttribute("aria-expanded", String(open));
    });
  }

  $("#mixFilters")?.addEventListener("click", (event) => {
    const button = event.target.closest(".mix-filter-btn[data-server]");
    if (!button) return;
    mixServer = button.dataset.server || "";
    applyMixFilters();
  });

  mixDateInput?.addEventListener("change", () => {
    mixDate = mixDateInput.value || "";
    applyMixFilters();
  });

  mixTodayButton?.addEventListener("click", () => {
    mixDate = todayInArgentina();
    applyMixFilters();
  });

  mixClearButton?.addEventListener("click", () => {
    mixServer = "";
    mixDate = "";
    applyMixFilters();
  });

  if (mixPagination) {
    mixPagination.addEventListener("click", (event) => {
      const button = event.target.closest("button[data-page]");
      if (!button || button.disabled) return;
      const page = Number(button.dataset.page);
      if (!Number.isFinite(page) || page < 1 || page > mixTotalPages || page === mixPage) return;
      mixPage = page;
      lastMixSignature = null;
      loadMixes();
      document.querySelector("#mix")?.scrollIntoView({ behavior: "smooth", block: "start" });
    });
  }

  syncMixFilters();
  loadMixes();
  setInterval(loadMixes, 30000);

  /* ----------------------------- Expandable servers ----------------------------- */

  serverCards.forEach((card) => {
    const summary = card.querySelector(".server-summary");
    if (!summary) return;

    summary.addEventListener("click", () => {
      const isOpen = card.classList.toggle("open");
      summary.setAttribute("aria-expanded", String(isOpen));
    });
  });

  /* ----------------------------- Clock + relative time ----------------------------- */

  const clock = $("#panelClock");
  const timeFormat = new Intl.DateTimeFormat("es-AR", {
    timeZone: "America/Argentina/Buenos_Aires",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hour12: false,
  });

  const tickClock = () => {
    if (!clock) return;
    clock.textContent = timeFormat.format(new Date());
  };

  tickClock();
  setInterval(tickClock, 1000);
  setInterval(updateAgo, 5000);

  /* ----------------------------- Misc ----------------------------- */

  const year = $("#year");
  if (year) year.textContent = String(new Date().getFullYear());

  document.documentElement.classList.add("js-ready");
})();
