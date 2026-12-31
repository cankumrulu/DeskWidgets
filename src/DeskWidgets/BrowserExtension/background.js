"use strict";
importScripts("video-links.js");
const HOST = "com.deskwidgets.downloader", PROTOCOL = 2;
const links = globalThis.DeskWidgetsVideoLinks;
const STREAM = /\.(m3u8|mpd)(\?|#|$)/i, FILE = /\.(mp4|webm|mkv|mov)(\?|#|$)/i;
let queue = Promise.resolve();
const inflight = new Set(), key = tab => "tab" + tab;
const header = (headers, name) => (headers || []).find(h => h.name.toLowerCase() === name)?.value;
function add(details, stream, referer) {
  if (details.tabId < 0 || !links.web(details.url)) return;
  const item = { url: details.url, stream, frameId: details.frameId, documentId: details.documentId, referer };
  queue = queue.then(async () => {
    const name = key(details.tabId), list = (await chrome.storage.session.get(name))[name] || [];
    await chrome.storage.session.set({ [name]: links.remember(list, item) });
  }).catch(() => {});
}
function forget(tabId, frameId) {
  queue = queue.then(async () => {
    const name = key(tabId);
    if (frameId === undefined) await chrome.storage.session.remove(name);
    else {
      const list = (await chrome.storage.session.get(name))[name] || [];
      await chrome.storage.session.set({ [name]: list.filter(item => item.frameId !== frameId) });
    }
  }).catch(() => {});
}
chrome.webRequest.onSendHeaders.addListener(details => {
  if (STREAM.test(details.url) || details.type === "media" && FILE.test(details.url))
    add(details, STREAM.test(details.url), header(details.requestHeaders, "referer") || "");
}, { urls: ["http://*/*", "https://*/*"] }, ["requestHeaders", "extraHeaders"]);
chrome.webRequest.onHeadersReceived.addListener(details => {
  const type = header(details.responseHeaders, "content-type") || "";
  if (/mpegurl|dash\+xml|^video\//i.test(type)) add(details, /mpegurl|dash\+xml/i.test(type), "");
}, { urls: ["http://*/*", "https://*/*"] }, ["responseHeaders"]);
chrome.webRequest.onBeforeRequest.addListener(details => {
  if (details.tabId >= 0) forget(details.tabId, details.type === "sub_frame" ? details.frameId : undefined);
}, { urls: ["http://*/*", "https://*/*"], types: ["main_frame", "sub_frame"] });
chrome.tabs.onRemoved.addListener(tabId => forget(tabId));
chrome.tabs.onUpdated.addListener((tabId, change) => { if (change.url) forget(tabId); });

function native(request) {
  return new Promise(resolve => {
    let settled = false;
    const finish = result => { if (!settled) { settled = true; clearTimeout(timer); resolve(result); } };
    const timer = setTimeout(() => finish({ ok: false, text: "DeskWidgets yanıtı gecikti. İndirici penceresindeki işleri kontrol et." }), 15000);
    try {
      chrome.runtime.sendNativeMessage(HOST, request, reply => {
        const error = chrome.runtime.lastError;
        finish(error ? { ok: false, text: "DeskWidgets'a bağlanılamadı. Uygulamayı aç; gerekirse İndirici'den eklentiyi yeniden kur." } : reply || { ok: false, text: "DeskWidgets boş yanıt verdi." });
      });
    } catch { finish({ ok: false, text: "DeskWidgets bağlantısı açılamadı." }); }
  });
}
chrome.runtime.onMessage.addListener((message, sender, respond) => {
  if (!["download", "inspect"].includes(message?.action) || !sender.tab) return;
  const answer = result => respond({ ...result, protocol: PROTOCOL });
  (async () => {
    await queue;
    const cached = (await chrome.storage.session.get(key(sender.tab.id)))[key(sender.tab.id)] || [];
    const list = cached.filter(item => Number.isFinite(item.at) && Date.now() - item.at < 600000 &&
      (!item.documentId || !sender.documentId || item.documentId === sender.documentId));
    const tab = await chrome.tabs.get(sender.tab.id).catch(() => sender.tab);
    const origin = links.web(sender.url), fresh = links.web(message.framePage);
    const live = origin && fresh && origin.origin === fresh.origin ? fresh.href : sender.url;
    const options = links.candidates(live, sender.frameId, list, message.page);
    let choice = message.page === null && links.known(live) ? null :
      links.pick(sender.url, tab.url || sender.tab.url || sender.url, sender.frameId, list, message.page, message.framePage, message.media);
    if (choice && !options.some(item => item.url === choice.url)) options.unshift({ url: choice.url, label: choice.referer ? "Seçilen video" : "Video sayfası", kind: choice.referer ? "file" : "page" });
    if (message.selectedUrl) {
      const selected = options.find(item => item.url === message.selectedUrl);
      if (!selected) { answer({ ok: false, text: "Video değişti veya bağlantının süresi doldu. Bağlantıyı yeniden kontrol et." }); return; }
      const captured = list.find(item => item.url === selected.url);
      choice = { url: selected.url, referer: selected.kind === "page" ? undefined : captured?.referer || live };
    }
    if (!choice) {
      answer({ ok: false, text: options.length ? "Birden fazla video bağlantısı bulundu. Kullanmak istediğini seç." :
        "Videonun tam bağlantısı bulunamadı. Videonun kendi sayfasını açıp tekrar dene.", candidates: options }); return;
    }
    if (message.action === "inspect") { answer({ ok: true, resolved: choice, candidates: options, text: "Bağlantı doğrulandı." }); return; }
    const request = { url: choice.url, format: message.format, subtitles: message.subtitles === true,
      referer: choice.referer, userAgent: choice.referer ? navigator.userAgent : undefined,
      title: choice.referer ? tab.title || sender.tab.title : undefined };
    const identity = [sender.tab.id, request.url, request.format, request.subtitles].join("|");
    if (inflight.has(identity)) { answer({ ok: false, text: "Bu istek zaten DeskWidgets'a gönderiliyor." }); return; }
    inflight.add(identity);
    try { answer({ ...await native(request), resolved: choice }); }
    finally { inflight.delete(identity); }
  })().catch(() => answer({ ok: false, text: "Bağlantı okunamadı. Sayfayı yenileyip tekrar dene." }));
  return true;
});
