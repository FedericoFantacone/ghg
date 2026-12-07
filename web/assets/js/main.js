/* ============================================================
   GHG — landing interactions
   ============================================================ */

(() => {
  "use strict";

  const $ = (sel, root = document) => root.querySelector(sel);
  const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));

  /* ----------------------------- Header ----------------------------- */

  const header = $("#header");
  const onScroll = () => {
    if (!header) return;
    header.classList.toggle("scrolled", window.scrollY > 12);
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
      { rootMargin: "-30% 0px -60% 0px", threshold: 0 }
    );
    sections.forEach((section) => navObserver.observe(section));
  }

  /* ----------------------------- Reveal on scroll ----------------------------- */

  const reveals = $$(".reveal");
  if ("IntersectionObserver" in window) {
    const revealObserver = new IntersectionObserver(
      (entries, observer) => {
        entries.forEach((entry) => {
          if (!entry.isIntersecting) return;
          entry.target.classList.add("in-view");
          observer.unobserve(entry.target);
        });
      },
      { threshold: 0.12, rootMargin: "0px 0px -40px 0px" }
    );
    reveals.forEach((el, index) => {
      el.style.transitionDelay = `${Math.min(index % 6, 5) * 55}ms`;
      revealObserver.observe(el);
    });
  } else {
    reveals.forEach((el) => el.classList.add("in-view"));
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
      /* fall through to legacy */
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
        // Steam protocol. No-Steam clients can use the copied IP in console.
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

  /* ----------------------------- Version / release manifest ----------------------------- */

  const API_BASE = (window.GHG_API_BASE || "https://api.ghg.liminal-code.com").replace(/\/+$/, "");

  const FALLBACK = {
    version: "1.0.0",
    size: "Ejecutable para Windows",
    sha256: "",
    url: "https://github.com/FedericoFantacone/ghg/releases/download/v1.0.0/GHG-AntiCheat.exe",
  };

  const updateReleaseUI = (release) => {
    if (!release) return;

    const version = String(release.version || FALLBACK.version).replace(/^v/i, "");
    const prefix = `v${version}`;

    const headerVersion = $("#headerVersion");
    const heroVersion = $("#heroVersion");
    const downloadVersion = $("#downloadVersion");
    const fileVersion = $("#fileVersion");
    const downloadSize = $("#downloadSize");
    const fileHash = $("#fileHash");
    const copyHash = $("#copyHash");
    const downloadBtn = $("#downloadBtn");

    if (headerVersion) headerVersion.textContent = prefix;
    if (heroVersion) heroVersion.textContent = prefix;
    if (downloadVersion) downloadVersion.textContent = `GHG AntiCheat ${prefix}`;
    if (fileVersion) fileVersion.textContent = version;

    if (release.size && downloadSize) {
      const bytes = Number(release.size);
      downloadSize.textContent =
        Number.isFinite(bytes) && bytes > 0
          ? bytes >= 1024 * 1024
            ? `${(bytes / 1024 / 1024).toFixed(1)} MB`
            : `${Math.max(1, Math.round(bytes / 1024))} KB`
          : String(release.size);
    }

    if (release.sha256 && fileHash) {
      const hash = String(release.sha256).toLowerCase();
      fileHash.textContent = `${hash.slice(0, 18)}…${hash.slice(-10)}`;
      fileHash.title = hash;
      if (copyHash) {
        copyHash.setAttribute("data-copy", hash);
        copyHash.hidden = false;
      }
    }

    if (downloadBtn && release.url) {
      downloadBtn.setAttribute("href", release.url);
      downloadBtn.setAttribute("download", "");
    }
  };

  const loadRelease = async () => {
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

    const remote = await readJson(`${API_BASE}/api/v1/version/latest`, 4500);
    if (remote && typeof remote === "object") {
      updateReleaseUI(remote.release || remote);
      return;
    }

    // Fallback estático para despliegues sin backend o sin conexión.
    const local = await readJson("downloads/release.json", 3000);
    if (local && typeof local === "object") {
      updateReleaseUI(local.release || local);
    }
  };

  loadRelease();

  /* --------------------------- Server status --------------------------- */

  const loadServerStatus = async () => {
    const cards = Array.from(document.querySelectorAll(".live-players"));
    if (!cards.length) return;

    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 4500);

    try {
      const response = await fetch(`${API_BASE}/api/v1/servers`, {
        signal: controller.signal,
        headers: { Accept: "application/json" },
        cache: "no-store",
      });
      if (!response.ok) return;

      const data = await response.json();
      const byAddress = new Map(
        (data.servers || []).map(server => [server.address, server])
      );

      cards.forEach(card => {
        const server = byAddress.get(card.dataset.live);
        const count = card.querySelector(".live-count");
        const map = card.querySelector(".live-map");

        card.classList.remove("is-online", "is-stale");
        if (!server) {
          if (count) count.textContent = "—";
          if (map) map.textContent = "";
          card.classList.add("is-stale");
          return;
        }

        if (count) count.textContent = `${server.players}/${server.maxPlayers}`;
        if (map) map.textContent = server.map || "";
        card.classList.add(server.stale ? "is-stale" : "is-online");
      });
    } catch {
      cards.forEach(card => card.classList.add("is-stale"));
    } finally {
      clearTimeout(timeout);
    }
  };

  loadServerStatus();
  setInterval(loadServerStatus, 30000);

  /* ----------------------------- Misc ----------------------------- */

  const year = $("#year");
  if (year) year.textContent = String(new Date().getFullYear());

  // Mark the page as interactive for CSS fallbacks.
  document.documentElement.classList.add("js-ready");
})();
