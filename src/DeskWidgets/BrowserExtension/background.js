// Sayfaların yüklediği video akışlarını not eder ve indirme isteğini DeskWidgets'a iletir.
// Yakalanan adresler yalnızca oturum boyunca tarayıcıda tutulur; hiçbir yere gönderilmez.
"use strict";

const HOST = "com.deskwidgets.downloader";
const STREAM = /\.(m3u8|mpd)(\?|#|$)/i;
const FILE = /\.(mp4|webm|mkv|mov)(\?|#|$)/i;
// yt-dlp bu sitelerde sayfa adresinden indirir; akış yakalamaya gerek yok.
const KNOWN = /(^|\.)(youtube\.com|youtu\.be|youtube-nocookie\.com|instagram\.com|tiktok\.com|twitter\.com|x\.com|vimeo\.com|facebook\.com|reddit\.com|twitch\.tv|dailymotion\.com|soundcloud\.com)$/i;

// Aynı sekmeye ait yazmalar sıraya girer; yoksa birbirini ezer.
let queue = Promise.resolve();
const key = (tabId) => "tab" + tabId;

const header = (headers, name) => (headers || []).find((h) => h.name.toLowerCase() === name)?.value;

function remember(details) {
  const stream = STREAM.test(details.url);
  if (!stream && !(details.type === "media" && FILE.test(details.url))) return;
  add(details, stream, header(details.requestHeaders, "referer") || details.initiator || "");
}

// Adresinde .m3u8/.mpd yazmayan akışlar ancak yanıtın türünden tanınır.
function typed(details) {
  if (!/mpegurl|dash\+xml/i.test(header(details.responseHeaders, "content-type") || "")) return;
  add(details, true, details.initiator ? details.initiator + "/" : "");
}

function add(details, stream, referer) {
  if (details.tabId < 0) return;
  const item = { url: details.url, stream, frameId: details.frameId, referer };
  queue = queue.then(async () => {
    const name = key(details.tabId);
    const list = (await chrome.storage.session.get(name))[name] || [];
    if (list.some((x) => x.url === item.url)) return;
    list.push(item);
    // İlk yakalananlar genelde ana listedir; dolunca en eskiler değil fazlalar atılır.
    await chrome.storage.session.set({ [name]: list.slice(0, 30) });
  }).catch(() => {});
}

function forget(tabId) {
  queue = queue.then(() => chrome.storage.session.remove(key(tabId))).catch(() => {});
}

chrome.webRequest.onSendHeaders.addListener(remember, { urls: ["http://*/*", "https://*/*"] }, ["requestHeaders", "extraHeaders"]);
chrome.webRequest.onHeadersReceived.addListener(typed, { urls: ["http://*/*", "https://*/*"] }, ["responseHeaders"]);
chrome.webRequest.onBeforeRequest.addListener((d) => forget(d.tabId), { urls: ["http://*/*", "https://*/*"], types: ["main_frame"] });
chrome.tabs.onRemoved.addListener(forget);

function known(url) {
  try {
    return KNOWN.test(new URL(url).hostname);
  } catch {
    return false;
  }
}

// Hangi adres indirilecek: bilinen sitede sayfanın kendisi, diğerlerinde yakalanan akış.
function pick(frameUrl, tabUrl, frameId, list, page) {
  // Akış ya da liste sayfasında sayfanın adresi listeyi indirir; videonun kendi bağlantısı önce gelir.
  if (page && known(frameUrl) && known(page)) return { url: page };
  if (known(frameUrl)) return { url: frameUrl };
  if (known(tabUrl)) return { url: tabUrl };
  const own = list.filter((x) => x.frameId === frameId);
  const pool = own.length ? own : list;
  const found = pool.find((x) => x.stream && /master|index|playlist/i.test(x.url)) || pool.find((x) => x.stream) || pool[pool.length - 1];
  return found ? { url: found.url, referer: found.referer || frameUrl } : { url: frameUrl };
}

chrome.runtime.onMessage.addListener((message, sender, respond) => {
  if (message.action !== "download" || !sender.tab) return;
  (async () => {
    await queue;
    const name = key(sender.tab.id);
    const list = (await chrome.storage.session.get(name))[name] || [];
    const tabUrl = sender.tab.url || sender.url;
    const choice = pick(sender.url, tabUrl, sender.frameId, list, message.page);
    const request = {
      url: choice.url,
      format: message.format,
      subtitles: message.subtitles === true,
      referer: choice.referer,
      userAgent: choice.referer ? navigator.userAgent : undefined,
      // Bilinen sitelerde başlığı yt-dlp daha doğru bilir; akışlarda sayfa başlığı kullanılır.
      title: choice.referer ? sender.tab.title : undefined,
    };
    chrome.runtime.sendNativeMessage(HOST, request, (reply) => {
      const error = chrome.runtime.lastError;
      respond(error ? { ok: false, text: "DeskWidgets'a bağlanılamadı. İndirici'den eklentiyi yeniden kur." } : reply);
    });
  })().catch((e) => respond({ ok: false, text: String(e) }));
  return true;
});
