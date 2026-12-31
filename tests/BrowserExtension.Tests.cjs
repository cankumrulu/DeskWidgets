"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const extension = path.join(__dirname, "../src/DeskWidgets/BrowserExtension");
const links = require(path.join(extension, "video-links.js"));
const root = "https://www.youtube.com/";
const short = "https://www.youtube.com/shorts/clip_A-1?feature=share";
const watch = "https://www.youtube.com/watch?list=sample&v=clip_B-2&t=35";
const card = (...urls) => ({ querySelectorAll: () => urls.map(href => ({ href })) });
const player = selected => ({ closest: () => selected, parentElement: null, querySelectorAll: () => [] });

test("watch video ID need not be the first query argument; preserve full link", () => assert.equal(links.detail(watch).url, watch));
test("Shorts link is sent explicitly even when sender and tab still describe homepage", () => assert.equal(links.pick(root, root, 0, [], short, short).url, short));
test("fresh location wins over stale document URL after SPA navigation", () => assert.equal(links.pick(watch, watch, 0, [], undefined, short).url, short));
test("legacy content script can use fresh tab URL instead of homepage", () => assert.equal(links.pick(root, short, 0, []).url, short));
test("homepage never reaches the downloader", () => assert.equal(links.pick(root, root, 0, [], null, root), null));
test("known-site homepage cannot select an unrelated captured advertising stream", () => assert.equal(links.pick(root, root, 0, [{ url: "https://ads.example/master.m3u8", stream: true }]), null));
test("YouTube playlist-only and embed playlist URLs are rejected", () => {
  for (const url of [root + "playlist?list=sample", root + "watch?list=sample", root + "embed/videoseries?list=sample"]) assert.equal(links.detail(url), null);
});
test("YouTube embed, live and shortened links retain video identity", () => {
  for (const url of [root + "embed/clip_A-1", root + "live/clip_A-1", "https://youtu.be/clip_A-1?t=12"]) assert.ok(links.detail(url));
});
test("selected Shorts card wins over old page address", () => assert.equal(links.pageForVideo(player(card(short)), watch), short));
test("ambiguous card does not guess a different video", () => assert.equal(links.pageForVideo(player(card(short, watch)), root), null));
test("links for the same video with different parameters are not ambiguous", () => assert.ok(links.pageForVideo(player(card(short, short + "&t=4")), root)));
test("current detail URL is returned, without relying on stale canonical metadata", () => assert.equal(links.pageForVideo(player(null), watch, { canonical: short }), watch));
test("Instagram feed selects the selected article's complete reel URL", () => {
  const reel = "https://www.instagram.com/reel/sample/?igsh=keep-query";
  assert.equal(links.pageForVideo(player(card(reel)), "https://www.instagram.com/"), reel);
});
test("other known-site detail URLs remain supported", () => {
  for (const url of ["https://www.tiktok.com/@sample/video/123", "https://x.com/sample/status/123", "https://player.vimeo.com/video/123",
    "https://www.facebook.com/watch/?v=123", "https://old.reddit.com/r/sample/comments/abc/post", "https://www.dailymotion.com/video/x123", "https://dai.ly/x123"])
    assert.ok(links.detail(url), url);
});
test("foreign-origin framePage cannot replace the sender", () => assert.equal(links.pick(root, root, 0, [], undefined, "https://attacker.example/video"), null));
test("another site's page hint cannot replace the selected site's video", () => assert.equal(links.pick(watch, watch, 0, [], "https://www.instagram.com/reel/other/").url, watch));
test("direct generic video keeps signed query and referer", () => {
  const page = "https://video.example/player/1", media = "https://cdn.example/video.mp4?signature=keep%2Fvalue&expires=123";
  assert.deepEqual(links.pick(page, page, 0, [], undefined, page, media), { url: media, referer: page });
});
test("generic iframe selects its own playlist, preserving all query parameters", () => {
  const stream = "https://cdn.example/master.m3u8?token=sample&expires=123";
  assert.equal(links.pick("https://player.example/frame", "https://news.example/article", 4,
    [{ url: "https://other.example/ad.m3u8", frameId: 0, stream: true }, { url: stream, frameId: 4, stream: true }]).url, stream);
});
test("non-web URLs and credential-bearing URLs cannot become media targets", () => {
  for (const url of ["javascript:alert(1)", "file:///C:/video.mp4", "blob:https://sample/1", "https://user:password@sample.example/video.mp4"]) assert.equal(links.web(url), null);
});
test("Twitch directories and Dailymotion locale pages are not single videos", () => {
  assert.equal(links.detail("https://www.twitch.tv/directory"), null); assert.equal(links.detail("https://www.dailymotion.com/us"), null);
});
test("generic query-only video pages keep their complete URL", () => {
  const page = "https://player.example/?video=sample&token=keep";
  assert.equal(links.pick(page, page, 0, []).url, page);
});

function worker(tabUrl, initial = [], nativeHandler) {
  let listener, sent, reply;
  const saved = { tab1: initial };
  const hooks = {};
  const context = { URL, setTimeout, clearTimeout, navigator: { userAgent: "test-browser" },
    chrome: {
      storage: { session: { get: async key => ({ [key]: saved[key] || [] }), set: async value => Object.assign(saved, value), remove: async key => delete saved[key] } },
      webRequest: Object.fromEntries(["onSendHeaders", "onHeadersReceived", "onBeforeRequest"].map(name => [name, { addListener(fn) { hooks[name] = fn; } }])),
      tabs: { get: async () => ({ url: tabUrl }), onRemoved: { addListener() { } }, onUpdated: { addListener() { } } },
      runtime: { onMessage: { addListener(fn) { listener = fn; } }, sendNativeMessage(host, request, callback) { sent = { host, request }; if (nativeHandler) nativeHandler(callback); else callback({ ok: true, text: "test only" }); } }
    }
  };
  const sandbox = vm.createContext(context);
  context.importScripts = name => vm.runInContext(fs.readFileSync(path.join(extension, name), "utf8"), sandbox);
  vm.runInContext(fs.readFileSync(path.join(extension, "background.js"), "utf8"), sandbox);
  return { hooks, saved, async send(message, sender = { url: root, frameId: 0, tab: { id: 1, url: root } }) {
    const returned = listener({ action: "download", format: "1080", ...message }, sender, result => reply = result);
    await new Promise(resolve => setImmediate(resolve)); return { returned, sent, reply };
  } };
}
test("real service worker sends complete Shorts URL through native messaging", async () => {
  const result = await worker(root).send({ page: short, framePage: short, subtitles: true });
  assert.equal(result.returned, true); assert.equal(result.sent.request.url, short); assert.equal(result.sent.request.subtitles, true);
});
test("real service worker uses fresh tab URL for old content script", async () => assert.equal((await worker(watch).send({})).sent.request.url, watch));
test("real service worker rejects homepage without sending a native request", async () => {
  const result = await worker(root).send({ page: null, framePage: root }); assert.equal(result.sent, undefined); assert.equal(result.reply.ok, false);
});
test("real service worker rejects an explicitly unresolved card even on a stale detail URL", async () => {
  const result = await worker(watch).send({ page: null, framePage: watch }); assert.equal(result.sent, undefined); assert.equal(result.reply.ok, false);
});
test("manifest loads shared resolver before content and worker imports it", () => {
  const manifest = JSON.parse(fs.readFileSync(path.join(extension, "manifest.json"), "utf8"));
  assert.deepEqual(manifest.content_scripts[0].js, ["video-links.js", "content.js"]);
});
test("Shorts selection uses visible area, not a larger player mostly outside the viewport", () => {
  const top = { getBoundingClientRect: () => ({ left: 0, right: 500, top: -700, bottom: 50, width: 500, height: 750 }) };
  const active = { getBoundingClientRect: () => ({ left: 0, right: 500, top: 60, bottom: 660, width: 500, height: 600 }) };
  assert.equal(links.largest([top, active], 1000, 800, () => ({ visibility: "visible" })), active);
});
test("offscreen, hidden and small advertising previews cannot become selected player", () => {
  const video = (left, width, hidden = false) => ({ getBoundingClientRect: () => ({ left, right: left + width, top: 0, bottom: 600, width, height: 600 }), hidden });
  const active = video(100, 400);
  assert.equal(links.largest([video(-900, 500), video(0, 700, true), video(0, 100), active], 1000, 800, v => ({ visibility: v.hidden ? "hidden" : "visible" })), active);
});

test("anchorless YouTube player supplies its own video ID", () => {
  const holder = { getAttribute: name => name === "video-id" ? "clip_own" : null, querySelectorAll: () => [] };
  assert.equal(links.pageForVideo(player(holder), watch), root + "watch?v=clip_own");
});
test("multiple streams require explicit choice rather than guessing", () => {
  const list = [1, 2].map(id => ({ url: `https://cdn.example/${id}.m3u8`, frameId: 4, stream: true }));
  assert.equal(links.pick("https://player.example/", "https://news.example/", 4, list), null);
  assert.equal(links.candidates("https://player.example/", 4, list).length, 2);
});
test("a different iframe's stream is never used", () => {
  assert.equal(links.pick("https://player.example/", "https://news.example/", 4,
    [{ url: "https://cdn.example/ad.m3u8", frameId: 1 }]), null);
});
test("cache expires old URLs, deduplicates responses and retains request referer", () => {
  const list = [{ url: "old", at: 1 }, { url: "https://cdn.example/a.mp4", at: 700000, frameId: 0, referer: watch }];
  const saved = links.remember(list, { url: list[1].url, frameId: 0 }, 800000);
  assert.equal(saved.length, 1); assert.equal(saved[0].referer, watch); assert.equal(saved[0].at, 800000);
});
test("cache stays bounded even after many requests", () => {
  const list = Array.from({ length: 80 }, (_, i) => ({ url: `https://cdn.example/${i}.mp4`, at: 1000 }));
  assert.equal(links.remember(list, { url: "https://cdn.example/latest.mp4" }, 2000).length, 60);
});
test("the same stream can belong to two different frames without losing either association", () => {
  const url = "https://cdn.example/video.m3u8";
  const cached = links.remember([{ url, frameId: 0, at: 1000 }], { url, frameId: 4 }, 2000);
  assert.equal(cached.length, 2); assert.deepEqual(cached.map(item => item.frameId), [0, 4]);
});
test("inspection resolves full URL without contacting the native downloader", async () => {
  const result = await worker(watch).send({ action: "inspect", page: watch, framePage: watch });
  assert.equal(result.sent, undefined); assert.equal(result.reply.resolved.url, watch); assert.equal(result.reply.protocol, 2);
});
test("expired and different-document captured streams cannot reach the downloader", async () => {
  const sender = { url: "https://player.example/", frameId: 4, documentId: "current", tab: { id: 1 } };
  const list = [{ url: "https://cdn.example/expired.m3u8", frameId: 4, at: 1 },
    { url: "https://cdn.example/previous.m3u8", frameId: 4, documentId: "previous", at: Date.now() }];
  const result = await worker(sender.url, list).send({ framePage: sender.url }, sender);
  assert.equal(result.sent, undefined); assert.equal(result.reply.ok, false);
});
test("ambiguous worker reply offers candidates and only accepts a current candidate", async () => {
  const sender = { url: "https://player.example/", frameId: 4, tab: { id: 1 } };
  const list = [1, 2].map(id => ({ url: `https://cdn.example/${id}.m3u8?token=keep`, frameId: 4, at: Date.now(), stream: true }));
  const task = worker(sender.url, list);
  const inspect = await task.send({ action: "inspect" }, sender);
  assert.equal(inspect.reply.candidates.length, 2); assert.equal(inspect.sent, undefined);
  const invalid = await task.send({ selectedUrl: "https://cdn.example/other.m3u8" }, sender);
  assert.equal(invalid.sent, undefined); assert.equal(invalid.reply.ok, false);
  const valid = await task.send({ selectedUrl: list[1].url }, sender);
  assert.equal(valid.sent.request.url, list[1].url); assert.equal(valid.sent.request.referer, sender.url);
});
test("frame navigation clears only that frame's cache", async () => {
  const task = worker(root, [0, 4].map(frameId => ({ frameId, url: `https://cdn.example/${frameId}.mp4`, at: Date.now() })));
  task.hooks.onBeforeRequest({ tabId: 1, frameId: 4, type: "sub_frame" });
  await task.send({ action: "inspect", page: watch });
  assert.equal(task.saved.tab1.length, 1); assert.equal(task.saved.tab1[0].frameId, 0);
});
test("duplicate native requests are blocked while the first is pending", async () => {
  let complete;
  const task = worker(watch, [], callback => { complete = callback; });
  await task.send({ page: watch });
  const duplicate = await task.send({ page: watch });
  assert.equal(duplicate.reply.ok, false); assert.match(duplicate.reply.text, /zaten/);
  complete({ ok: true, text: "test only" });
});
test("foreign page hints cannot become chooser options on a known site", () => {
  assert.equal(links.candidates(watch, 0, [], "https://www.instagram.com/reel/other/").length, 0);
});

// Execute the real content script against a minimal DOM; no browser, network or media is required.
function overlay(respond) {
  class Element {
    constructor() { this.children = []; this.style = {}; this.events = {}; this.classes = new Set(); this.offsetWidth = 150;
      this.classList = { add: name => this.classes.add(name), remove: name => this.classes.delete(name), contains: name => this.classes.has(name),
        toggle: (name, force = !this.classes.has(name)) => force ? this.classes.add(name) : this.classes.delete(name) }; }
    append(...nodes) { this.children.push(...nodes); }
    appendChild(node) { this.append(node); node.parentNode = this; }
    replaceChildren(...nodes) { this.children = nodes; }
    setAttribute() { }
    addEventListener(name, fn) { this.events[name] = fn; }
    click(trusted = true) { this.events.click?.({ isTrusted: trusted, stopPropagation() { }, preventDefault() { } }); }
    focus() { }
    select() { }
  }
  const elements = Object.fromEntries([".main", ".more", ".hide", ".menu", ".note", ".inspect"].map(name => [name, new Element()]));
  const shadow = new Element(); shadow.querySelector = selector => elements[selector];
  const documentElement = new Element(), requests = [], timers = new Set();
  const video = { closest: () => null, querySelectorAll: () => [], src: "", getBoundingClientRect: () => ({ left: 0, right: 600, top: 0, bottom: 400, width: 600, height: 400 }) };
  const context = { DeskWidgetsVideoLinks: links, location: { href: watch }, innerWidth: 1000, innerHeight: 800,
    navigator: { clipboard: { writeText: async () => {} } }, getComputedStyle: () => ({ visibility: "visible" }),
    setTimeout(fn, delay) { const id = setTimeout(fn, delay); timers.add(id); return id; }, clearTimeout(id) { clearTimeout(id); timers.delete(id); },
    setInterval: () => 1, clearInterval() {}, requestAnimationFrame: fn => fn(), addEventListener() {},
    document: { documentElement, hidden: false, createElement() { const element = new Element(); element.attachShadow = () => shadow; return element; },
      querySelectorAll: () => [video], addEventListener() {} },
    chrome: { storage: { local: { get: async () => ({}), set: async () => {} } }, runtime: { sendMessage(message, callback) { requests.push(message); callback(respond(message)); } } }
  };
  context.window = context;
  vm.runInNewContext(fs.readFileSync(path.join(extension, "content.js"), "utf8"), context);
  return { elements, requests, context, flush: () => new Promise(resolve => setImmediate(resolve)), dispose() { for (const id of timers) clearTimeout(id); } };
}
test("real content script inspects before sending; synthetic page clicks cannot start downloads", async () => {
  const ui = overlay(() => ({ ok: true, protocol: 2, text: "test", resolved: { url: watch } }));
  try {
    ui.elements[".main"].click(false); await ui.flush(); assert.equal(ui.requests.length, 0);
    ui.elements[".main"].click(); ui.elements[".main"].click(); await ui.flush();
    assert.deepEqual(ui.requests.map(message => message.action), ["inspect", "download"]);
    assert.equal(ui.requests[1].framePage, watch);
  } finally { ui.dispose(); }
});
test("real content script stops before download when worker needs reload", async () => {
  const ui = overlay(() => ({ ok: true, text: "old worker" }));
  try {
    ui.elements[".main"].click(); await ui.flush();
    assert.equal(ui.requests.length, 1); assert.equal(ui.elements[".inspect"].classList.contains("open"), true);
    assert.match(ui.elements[".inspect"].children[0].textContent, /yeniden yükle/);
  } finally { ui.dispose(); }
});
test("real content script does not send a download after the video changes during inspection", async () => {
  const ui = overlay(() => ({ ok: true, protocol: 2, text: "test", resolved: { url: watch } }));
  try {
    ui.elements[".main"].click(); ui.context.location.href = short; await ui.flush();
    assert.equal(ui.requests.length, 1); assert.match(ui.elements[".note"].textContent, /Video değişti/);
  } finally { ui.dispose(); }
});
test("real content script displays complete candidate URL without sending it automatically", async () => {
  const full = "https://cdn.example/video.m3u8?signature=keep%2Fvalue&expires=123";
  const ui = overlay(() => ({ ok: false, protocol: 2, text: "Choose", candidates: [{ url: full, label: "Video akışı" }] }));
  try {
    ui.elements[".main"].click(); await ui.flush();
    assert.equal(ui.requests.length, 1); assert.equal(ui.elements[".inspect"].children[1].value, full);
  } finally { ui.dispose(); }
});
