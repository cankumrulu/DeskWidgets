// Büyükçe videoların sağ üstüne "İndir" düğmesi koyar. Sayfanın stilinden etkilenmesin diye gölge DOM içinde durur.
"use strict";

(() => {
  if (window.__deskwidgets) return;
  window.__deskwidgets = true;

  const FORMATS = [
    ["best", "En iyi kalite", ""], ["2160", "2160p", "4K"], ["1440", "1440p", "2K"], ["1080", "1080p", "Full HD"],
    ["720", "720p", "HD"], ["480", "480p", ""], ["mp3", "Yalnızca ses", "MP3"], ["m4a", "Yalnızca ses", "M4A"],
  ];
  const ICON = '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M12 4v11M7 10.5l5 5 5-5M5 20h14"/></svg>';

  const host = document.createElement("div");
  host.style.cssText = "position:fixed;z-index:2147483647;display:none;top:0;left:0;";
  const root = host.attachShadow({ mode: "closed" });
  root.innerHTML = `
    <style>
      * { box-sizing: border-box; font: 500 13px/1.2 "Segoe UI Variable Text", "Segoe UI", sans-serif; color: #fff; }
      .glass { background: rgba(18,18,24,.92); border: 1px solid rgba(255,255,255,.14); box-shadow: 0 8px 28px rgba(0,0,0,.45); }
      .bar { display: flex; align-items: center; gap: 2px; padding: 3px; border-radius: 999px; opacity: .9; transition: opacity .15s; }
      .bar:hover { opacity: 1; }
      button { display: flex; align-items: center; justify-content: center; gap: 7px; border: 0; border-radius: 999px;
               background: transparent; cursor: pointer; height: 30px; transition: background .12s, filter .12s; }
      button:hover { background: rgba(255,255,255,.14); }
      .main { padding: 0 14px 0 12px; background: linear-gradient(135deg, #6366f1, #8b5cf6); font-weight: 600; }
      .main:hover { background: linear-gradient(135deg, #6366f1, #8b5cf6); filter: brightness(1.15); }
      .icon { width: 30px; color: rgba(255,255,255,.8); }
      .menu { display: none; position: absolute; right: 0; top: 42px; width: 224px; padding: 6px; border-radius: 14px; }
      .menu.open { display: block; animation: in .12s ease-out; }
      @keyframes in { from { opacity: 0; transform: translateY(-5px); } }
      .menu button { width: 100%; justify-content: space-between; padding: 0 10px; border-radius: 8px; height: 31px; }
      .tag { font-size: 10.5px; font-weight: 700; padding: 2px 6px; border-radius: 5px; background: rgba(139,92,246,.28); color: #d9d2ff; }
      .line { height: 1px; margin: 5px 6px; background: rgba(255,255,255,.12); }
      .switch { width: 30px; height: 17px; border-radius: 999px; background: rgba(255,255,255,.22); position: relative; }
      .switch::after { content: ""; position: absolute; width: 13px; height: 13px; left: 2px; top: 2px; border-radius: 50%; background: #fff; transition: left .12s; }
      .on .switch { background: #8b5cf6; }
      .on .switch::after { left: 15px; }
      .note { display: none; position: absolute; right: 0; top: 42px; width: max-content; max-width: 290px; padding: 10px 13px; border-radius: 11px; }
      button:disabled { opacity: .5; cursor: wait; }
      .inspect { display: none; position: absolute; right: 0; top: 42px; width: min(340px, calc(100vw - 16px)); max-height: min(420px, 60vh); overflow-y: auto; padding: 12px; border-radius: 14px; }
      .inspect.open { display: block; }
      .inspect p { margin: 0 0 10px; line-height: 1.5; }
      .inspect input { width: 100%; background: #24242e; border: 1px solid #555; border-radius: 7px; padding: 8px; margin-bottom: 8px; }
      .inspect button { width: 100%; height: auto; min-height: 32px; padding: 8px; border-radius: 8px; overflow-wrap: anywhere; text-align: left; }
      @media (prefers-reduced-motion: reduce) { * { animation: none !important; transition: none !important; } }
    </style>
    <div class="bar glass"><button class="main">${ICON}<span>İndir</span></button><button class="icon more" title="Kalite seç">▾</button><button class="icon hide" title="Bu sayfada gizle">✕</button></div>
    <div class="menu glass"></div>
    <div class="note glass"></div><div class="inspect glass" role="region" aria-label="Video bağlantısı"></div>`;

  const menu = root.querySelector(".menu");
  const note = root.querySelector(".note");
  const inspector = root.querySelector(".inspect");
  let video = null;
  let hidden = false;
  let subtitles = false;
  let timer = 0;
  let busy = false;
  const contextKey = () => [location.href, ownLink(), video?.currentSrc || video?.src].join("|");
  let inspectedContext = "";

  function request(message) {
    return new Promise(resolve => {
      let done = false;
      const finish = reply => { if (!done) { done = true; clearTimeout(timeout); resolve(reply); } };
      const timeout = setTimeout(() => finish({ ok: false, text: "Yanıt gecikti. DeskWidgets'taki işleri kontrol et; sayfayı yenileyip tekrar dene." }), 18000);
      try {
        chrome.runtime.sendMessage(message, reply => {
          const error = chrome.runtime.lastError;
          finish(error || reply?.protocol !== 2
            ? { ok: false, text: "Eklentiyi tarayıcının uzantılar sayfasından yeniden yükle, ardından bu sayfayı yenile." }
            : reply);
        });
      } catch { finish({ ok: false, text: "Eklenti yenilendi; bu sayfayı yenile." }); }
    });
  }

  function showLinks(reply, format, snapshot) {
    say("");
    inspector.replaceChildren();
    const description = document.createElement("p");
    description.textContent = reply.text;
    inspector.append(description);
    inspectedContext = snapshot;
    const choices = reply.resolved ? [{ url: reply.resolved.url, label: "Doğrulanan bağlantı" }] : reply.candidates || [];
    for (const candidate of choices) {
      const field = document.createElement("input");
      field.readOnly = true; field.value = candidate.url; field.title = candidate.url;
      field.setAttribute("aria-label", candidate.label);
      inspector.append(field);
      const copy = document.createElement("button"); copy.textContent = "Bağlantıyı kopyala";
      on(copy, async () => {
        try { await navigator.clipboard.writeText(candidate.url); say("Bağlantı kopyalandı."); }
        catch { field.focus(); field.select(); say("Kopyalamak için Ctrl+C tuşlarına bas."); }
      });
      inspector.append(copy);
      if (format) {
        const choose = document.createElement("button"); choose.textContent = candidate.label + " · İndir";
        on(choose, () => download(format, candidate.url, snapshot)); inspector.append(choose);
      }
    }
    const close = document.createElement("button"); close.textContent = "Kapat";
    on(close, () => inspector.classList.remove("open")); inspector.append(close);
    inspector.classList.add("open");
  }

  function say(text) {
    note.textContent = text;
    note.style.display = text ? "block" : "none";
    clearTimeout(timer);
    if (text) timer = setTimeout(() => say(""), 5000);
  }

  async function download(format, selectedUrl, previousContext) {
    if (busy) return;
    menu.classList.remove("open");
    video = largest(); // The active player can change between overlay refreshes.
    if (!video) return say("Video şu anda görünmüyor. Videonun kendi sayfasını açıp tekrar dene.");
    if (video && video.mediaKeys) return say("Bu video DRM korumalı; indirilemez.");
    const snapshot = contextKey();
    if (previousContext && previousContext !== snapshot) { inspector.classList.remove("open"); return say("Video değişti. Bağlantıyı yeniden kontrol et."); }
    busy = true;
    root.querySelector(".main").disabled = true;
    inspector.classList.remove("open");
    say("Video bağlantısı kontrol ediliyor…");
    try {
      const message = { format, subtitles, page: ownLink(), framePage: location.href,
        media: video?.currentSrc || video?.src, selectedUrl };
      const checked = await request({ ...message, action: "inspect" });
      video = largest();
      if (snapshot !== contextKey()) return say("Video değişti. Yeni video için tekrar dene.");
      if (!checked.ok || !format) return showLinks(checked, format, snapshot);
      say("DeskWidgets'a gönderiliyor…");
      const reply = await request({ ...message, action: "download" });
      say(reply.text);
    } finally { busy = false; root.querySelector(".main").disabled = false; }
  }

  // Yalnızca gerçek tıklamalar: sayfa betiği indirme başlatamasın.
  const on = (element, action) => element.addEventListener("click", (e) => {
    e.stopPropagation();
    e.preventDefault();
    if (e.isTrusted) action();
  });
  const item = (label, extra, action) => {
    const button = document.createElement("button");
    const text = document.createElement("span");
    text.textContent = label;
    button.append(text, extra);
    on(button, action);
    menu.appendChild(button);
    return button;
  };
  on(root.querySelector(".main"), () => download("1080"));
  on(root.querySelector(".more"), () => { say(""); inspector.classList.remove("open"); menu.classList.toggle("open"); });
  on(root.querySelector(".hide"), () => { hidden = true; clearInterval(poll); clearTimeout(timer); host.style.display = "none"; });
  for (const [value, label, badge] of FORMATS) {
    const tag = document.createElement("span");
    if (badge) { tag.className = "tag"; tag.textContent = badge; }
    item(label, tag, () => download(value));
  }
  const line = document.createElement("div");
  line.className = "line";
  menu.appendChild(line);
  item("Bağlantıyı kontrol et", "", () => download(null));
  const knob = document.createElement("span");
  knob.className = "switch";
  const toggle = item("Altyazı (TR/EN)", knob, () => {
    subtitles = !subtitles;
    toggle.classList.toggle("on", subtitles);
    chrome.storage.local.set({ subtitles }).catch(() => {});
  });
  chrome.storage.local.get("subtitles").then((saved) => {
    subtitles = saved.subtitles === true;
    toggle.classList.toggle("on", subtitles);
  }).catch(() => {});

  // Ana sayfa ve akışlarda videonun kendi sayfasını bulur: videodan yukarı çıkarken tek bir video bağlantısı
  // taşıyan ilk kutu. Birden fazlaysa hangisi olduğu bilinemez; yanlış videoyu indirmektense hiç seçilmez.
  function ownLink() {
    return globalThis.DeskWidgetsVideoLinks.pageForVideo(video, location.href, document);
  }

  // Ekranda görünen en büyük video seçilir; küçük reklam ve önizlemeler sayılmaz.
  function largest() {
    return globalThis.DeskWidgetsVideoLinks.largest(document.querySelectorAll("video"), innerWidth, innerHeight, getComputedStyle);
  }

  function place() {
    if (hidden || document.hidden) return;
    video = largest();
    if (!video) { host.style.display = "none"; return; }
    if (inspector.classList.contains("open") && inspectedContext !== contextKey()) inspector.classList.remove("open");
    // Tam ekranda yalnızca tam ekran öğesinin içindekiler görünür.
    const parent = document.fullscreenElement && document.fullscreenElement.tagName !== "VIDEO"
      ? document.fullscreenElement : document.documentElement;
    if (host.parentNode !== parent) parent.appendChild(host);
    const r = video.getBoundingClientRect();
    host.style.display = "block";
    host.style.left = Math.max(4, Math.min(innerWidth, r.right) - host.offsetWidth - 10) + "px";
    host.style.top = Math.max(4, r.top + 10) + "px";
  }

  let scheduled = false, poll = 0;
  function schedule() {
    if (scheduled || document.hidden || hidden) return;
    scheduled = true; requestAnimationFrame(() => { scheduled = false; place(); });
  }
  function visibility() {
    clearInterval(poll); poll = 0;
    if (!document.hidden && !hidden) { poll = setInterval(schedule, 800); schedule(); }
  }
  addEventListener("scroll", schedule, { passive: true, capture: true });
  addEventListener("resize", schedule, { passive: true });
  document.addEventListener("fullscreenchange", schedule);
  document.addEventListener("playing", schedule, true);
  document.addEventListener("visibilitychange", visibility);
  document.addEventListener("keydown", e => { if (e.key === "Escape") { menu.classList.remove("open"); inspector.classList.remove("open"); } });
  addEventListener("pagehide", () => { clearInterval(poll); clearTimeout(timer); });
  addEventListener("pageshow", visibility);
  visibility();
  place();
})();
