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
    </style>
    <div class="bar glass"><button class="main">${ICON}<span>İndir</span></button><button class="icon more" title="Kalite seç">▾</button><button class="icon hide" title="Bu sayfada gizle">✕</button></div>
    <div class="menu glass"></div>
    <div class="note glass"></div>`;

  const menu = root.querySelector(".menu");
  const note = root.querySelector(".note");
  let video = null;
  let hidden = false;
  let subtitles = false;
  let timer = 0;

  function say(text) {
    note.textContent = text;
    note.style.display = text ? "block" : "none";
    clearTimeout(timer);
    if (text) timer = setTimeout(() => say(""), 5000);
  }

  function download(format) {
    menu.classList.remove("open");
    if (video && video.mediaKeys) return say("Bu video DRM korumalı; indirilemez.");
    say("DeskWidgets'a gönderiliyor…");
    try {
      chrome.runtime.sendMessage({ action: "download", format, subtitles, page: ownLink() }, (reply) => say(reply ? reply.text : "Yanıt yok. Sayfayı yenile."));
    } catch {
      say("Eklenti yenilendi; sayfayı yenile.");
    }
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
  on(root.querySelector(".more"), () => { say(""); menu.classList.toggle("open"); });
  on(root.querySelector(".hide"), () => { hidden = true; host.style.display = "none"; });
  for (const [value, label, badge] of FORMATS) {
    const tag = document.createElement("span");
    if (badge) { tag.className = "tag"; tag.textContent = badge; }
    item(label, tag, () => download(value));
  }
  const line = document.createElement("div");
  line.className = "line";
  menu.appendChild(line);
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
  const LINK = /\/(watch\?v=[\w-]+|shorts\/[\w-]+|reel\/[\w-]+|p\/[\w-]+|status\/\d+|video\/\d+)/;

  function ownLink() {
    if (LINK.test(location.pathname + location.search)) return undefined;
    for (let node = video, depth = 0; node && depth < 12; node = node.parentElement, depth++) {
      const found = new Map();
      for (const a of node.querySelectorAll("a[href]")) {
        const match = a.href.match(LINK);
        if (match) found.set(match[1], a.href.slice(0, match.index + match[0].length));
      }
      if (found.size === 1) return [...found.values()][0];
      if (found.size > 1) return undefined;
    }
    return undefined;
  }

  // Ekranda görünen en büyük video seçilir; küçük reklam ve önizlemeler sayılmaz.
  function largest() {
    let best = null;
    let area = 0;
    for (const v of document.querySelectorAll("video")) {
      const r = v.getBoundingClientRect();
      if (r.width < 220 || r.height < 120 || r.bottom < 0 || r.top > innerHeight) continue;
      if (getComputedStyle(v).visibility === "hidden") continue;
      if (r.width * r.height > area) { area = r.width * r.height; best = v; }
    }
    return best;
  }

  function place() {
    if (hidden) return;
    video = largest();
    if (!video) { host.style.display = "none"; return; }
    // Tam ekranda yalnızca tam ekran öğesinin içindekiler görünür.
    const parent = document.fullscreenElement && document.fullscreenElement.tagName !== "VIDEO"
      ? document.fullscreenElement : document.documentElement;
    if (host.parentNode !== parent) parent.appendChild(host);
    const r = video.getBoundingClientRect();
    host.style.display = "block";
    host.style.left = Math.max(4, Math.min(innerWidth, r.right) - host.offsetWidth - 10) + "px";
    host.style.top = Math.max(4, r.top + 10) + "px";
  }

  addEventListener("scroll", place, { passive: true, capture: true });
  addEventListener("resize", place, { passive: true });
  document.addEventListener("fullscreenchange", place);
  setInterval(place, 800);
  place();
})();
