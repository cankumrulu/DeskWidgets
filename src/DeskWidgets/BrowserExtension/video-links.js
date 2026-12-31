// Shared by the content script and service worker. Never resolves a feed/homepage as a video.
"use strict";
((scope) => {
  const KNOWN = /(^|\.)(youtube\.com|youtu\.be|youtube-nocookie\.com|instagram\.com|tiktok\.com|twitter\.com|x\.com|vimeo\.com|facebook\.com|reddit\.com|twitch\.tv|dailymotion\.com|dai\.ly|soundcloud\.com)$/i;
  const MEDIA = /\.(m3u8|mpd|mp4|webm|mkv|mov)(?:[?#]|$)/i;
  function web(value, base) {
    try { const url = new URL(value, base); return /^https?:$/.test(url.protocol) && !url.username && !url.password ? url : null; }
    catch { return null; }
  }
  function family(value) {
    const url = web(value); if (!url) return "";
    const host = url.hostname.toLowerCase();
    if (/(^|\.)(youtube\.com|youtu\.be|youtube-nocookie\.com)$/.test(host)) return "youtube";
    if (/(^|\.)(twitter\.com|x\.com)$/.test(host)) return "twitter";
    if (/(^|\.)(dailymotion\.com|dai\.ly)$/.test(host)) return "dailymotion";
    return host.match(KNOWN)?.[2] || host.replace(/^(www|m|mobile|player)\./, "");
  }
  function known(value) { const url = web(value); return !!url && KNOWN.test(url.hostname); }
  function detail(value) {
    const url = web(value); if (!url || !known(value)) return null;
    const site = family(value), path = url.pathname;
    let id = null;
    if (site === "youtube") {
      if (/(^|\.)youtu\.be$/i.test(url.hostname)) id = path.match(/^\/([\w-]+)\/?$/)?.[1];
      else if (path === "/watch") id = url.searchParams.get("v");
      else id = path.match(/^\/(?:shorts|live|embed|v)\/([\w-]+)(?:\/|$)/)?.[1];
      if (!id || !/^[\w-]+$/.test(id) || id === "videoseries") return null;
    } else if (site === "instagram.com") id = path.match(/^\/(?:[\w.]+\/)?(?:reel|reels|p|tv)\/([\w-]+)(?:\/|$)/)?.[1];
    else if (site === "tiktok.com") id = path.match(/^\/@[\w.]+\/video\/(\d+)/)?.[1];
    else if (site === "twitter") id = path.match(/^\/[^/]+\/status\/(\d+)/)?.[1];
    else if (site === "vimeo.com") id = path.match(/^\/(?:video\/)?(\d+)/)?.[1];
    else if (site === "facebook.com") id = path.match(/\/(?:reel|videos|share\/[rv])\/([\w-]+)/)?.[1] || (/^\/watch\/?$/.test(path) ? url.searchParams.get("v") : null);
    else if (site === "reddit.com") id = path.match(/\/comments\/([\w-]+)/)?.[1];
    else if (site === "twitch.tv") {
      id = path.match(/\/(?:videos|clip)\/([\w-]+)/)?.[1] || path.match(/^\/([\w-]+)\/?$/)?.[1];
      if (["directory", "downloads", "settings", "search", "videos"].includes(id)) id = null;
    }
    else if (site === "dailymotion") id = path.match(/(^|\.)dai\.ly$/i.test(url.hostname) ? /^\/([\w-]+)/ : /^\/video\/([\w-]+)/)?.[1];
    else if (site === "soundcloud.com") id = path.match(/^\/([^/]+\/[^/]+)\/?$/)?.[1];
    return id ? { url: url.href, key: site + ":" + id, family: site } : null;
  }
  function pageForVideo(video, pageUrl, document) {
    const site = family(pageUrl);
    // A Shorts/reel feed can contain several players. Restrict links to the selected player's card.
    const card = video?.closest?.("ytd-reel-video-renderer, ytd-rich-item-renderer, article, [data-video-id]");
    if (site === "youtube") {
      const holder = video?.closest?.("[video-id], [data-video-id]");
      const id = holder?.getAttribute?.("video-id") || holder?.getAttribute?.("data-video-id");
      if (id && /^[\w-]+$/.test(id)) return "https://www.youtube.com/watch?v=" + id;
    }
    if (card) {
      const links = new Map();
      for (const anchor of card.querySelectorAll("a[href]")) {
        const item = detail(anchor.href);
        if (item && (!known(pageUrl) || item.family === site)) links.set(item.key, item.url);
      }
      if (links.size === 1) return [...links.values()][0];
      if (links.size > 1) return null; // An ambiguous card must not fall back to an unrelated page.
    }
    const current = detail(pageUrl);
    if (current) return current.url; // location.href is read at click time, including SPA history changes.
    for (let node = video, depth = 0; node && depth < 10; node = node.parentElement, depth++) {
      const links = new Map();
      for (const anchor of node.querySelectorAll("a[href]")) {
        const item = detail(anchor.href);
        if (item && (!known(pageUrl) || item.family === site)) links.set(item.key, item.url);
      }
      if (links.size === 1) return [...links.values()][0];
      if (links.size > 1) return null;
    }
    return null;
  }
  function largest(videos, width, height, style) {
    let best = null, area = 0;
    for (const video of videos) {
      const rect = video.getBoundingClientRect();
      const appearance = style(video);
      if (rect.width < 160 || rect.height < 90 || appearance.visibility === "hidden" || appearance.display === "none" || appearance.opacity === "0") continue;
      const visible = Math.max(0, Math.min(width, rect.right) - Math.max(0, rect.left)) *
        Math.max(0, Math.min(height, rect.bottom) - Math.max(0, rect.top));
      if (visible > area) { area = visible; best = video; }
    }
    return best;
  }
  function pick(frameUrl, tabUrl, frameId, list, page, currentFrameUrl, media) {
    // A content script may only supply a fresh URL for its own origin.
    const frame = web(frameUrl), fresh = web(currentFrameUrl);
    const live = frame && fresh && frame.origin === fresh.origin ? fresh.href : frameUrl;
    const ownPage = detail(page);
    if (ownPage && (!known(live) || ownPage.family === family(live))) return { url: ownPage.url };
    for (const candidate of [live, tabUrl]) {
      const item = detail(candidate); if (item) return { url: item.url };
    }
    if ([live, frameUrl, tabUrl].some(known)) return null;
    const direct = web(media);
    if (direct && MEDIA.test(direct.href)) return { url: direct.href, referer: live };
    const pool = list.filter(item => item.frameId === frameId && web(item.url));
    // Requests from another iframe can be ads or a completely different video.
    if (pool.length > 1) return null;
    const stream = pool.find(item => item.stream && /master|index|playlist/i.test(item.url)) || pool.find(item => item.stream) || pool[pool.length - 1];
    if (stream) return { url: stream.url, referer: stream.referer || live };
    const fallback = web(live);
    return fallback && (fallback.pathname !== "/" || fallback.search.length > 1) ? { url: fallback.href } : null;
  }
  function candidates(frameUrl, frameId, list, page) {
    const found = new Map();
    const ownPage = detail(page);
    if (ownPage && (!known(frameUrl) || ownPage.family === family(frameUrl))) found.set(ownPage.url, { url: ownPage.url, label: "Video sayfası", kind: "page" });
    if (!known(frameUrl)) for (const item of list) {
      if (item.frameId !== frameId || !web(item.url)) continue;
      found.set(item.url, { url: item.url, label: item.stream ? "Video akışı" : "Video dosyası", kind: item.stream ? "stream" : "file" });
    }
    return [...found.values()].slice(0, 12);
  }
  function remember(list, item, now = Date.now()) {
    const same = old => old.url === item.url && old.frameId === item.frameId;
    const previous = list.find(same);
    return [...list.filter(old => !same(old) && Number.isFinite(old.at) && now - old.at < 10 * 60 * 1000),
      { ...item, referer: item.referer || previous?.referer || "", at: now }].slice(-60);
  }
  const api = Object.freeze({ web, family, known, detail, pageForVideo, largest, pick, candidates, remember });
  scope.DeskWidgetsVideoLinks = api;
  if (typeof module !== "undefined") module.exports = api;
})(globalThis);
