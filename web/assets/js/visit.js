(() => {
  "use strict";

  const host = window.location.hostname.replace(/^www\./i, "").toLowerCase();
  if (host !== "granhermanogaming.com" && !host.endsWith(".granhermanogaming.com")) return;

  const key = `ghg.visit:${window.location.pathname}`;
  try {
    if (sessionStorage.getItem(key)) return;
    sessionStorage.setItem(key, "1");
  } catch {
    // Sin sessionStorage: se registra igual.
  }

  const payload = JSON.stringify({
    path: window.location.pathname,
    referrer: document.referrer || ""
  });

  try {
    fetch("https://api.granhermanogaming.com/api/v1/visit", {
      method: "POST",
      mode: "cors",
      headers: { "Content-Type": "application/json" },
      body: payload,
      keepalive: true,
      cache: "no-store"
    }).catch(() => {});
  } catch {
    // La analítica nunca debe romper la página.
  }
})();
