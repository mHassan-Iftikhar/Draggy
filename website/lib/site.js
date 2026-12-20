/* Draggy site behaviour: mobile menu, stat count-up, scroll reveal, format-wheel demo, format tabs, section highlighting. */
export function initSite() {
  if (document.body.dataset.siteInit) return;
  document.body.dataset.siteInit = "1";


  // ------------------------------------------------------------------ data
  const KINDS = {
    image: { color: "#74AAFF", targets: [["nobg", "Remove BG", "Transparent PNG"], ["png", "PNG", "Lossless"], ["jpg", "JPG", "Small photo"], ["webp", "WEBP", "Web"], ["pdf", "PDF", "Document"], ["avif", "AVIF", "Next-gen web"], ["ico", "ICO", "Icon"], ["gif", "GIF", "256 colors"]] },
    audio: { color: "#3FE6AE", targets: [["mp3", "MP3", "Universal"], ["wav", "WAV", "Uncompressed"], ["flac", "FLAC", "Lossless"], ["m4a", "M4A", "AAC"], ["ogg", "OGG", "Vorbis"], ["opus", "OPUS", "Tiny"], ["wma", "WMA", "Windows"]] },
    video: { color: "#FF8A70", targets: [["mp4", "MP4", "H.264"], ["mkv", "MKV", "Matroska"], ["webm", "WEBM", "Web"], ["mov", "MOV", "QuickTime"], ["hevc", "HEVC", "Half the size"], ["gif", "GIF", "Animation"], ["mp3", "MP3", "Audio only"], ["wav", "WAV", "Audio only"]] },
    doc: { color: "#B69CFF", targets: [["pdf", "PDF", "Fixed layout"], ["docx", "DOCX", "Word"], ["doc", "DOC", "Word 97"], ["rtf", "RTF", "Rich text"], ["odt", "ODT", "OpenDoc"], ["txt", "TXT", "Plain text"], ["html", "HTML", "Web page"]] },
    sheet: { color: "#A6E04A", targets: [["xlsx", "XLSX", "Excel"], ["csv", "CSV", "UTF-8"], ["pdf", "PDF", "Print"], ["xls", "XLS", "Excel 97"], ["ods", "ODS", "OpenDoc"]] },
    slides: { color: "#FF7AB8", targets: [["pdf", "PDF", "Handout"], ["pptx", "PPTX", "PowerPoint"], ["ppt", "PPT", "PPT 97"], ["odp", "ODP", "OpenDoc"], ["png", "PNG", "Slide images"]] }
  };
  const START_FILES = [
    ["vacation.heic", "image"], ["podcast.wav", "audio"], ["trailer.mov", "video"],
    ["contract.docx", "doc"], ["budget.xlsx", "sheet"], ["pitch.pptx", "slides"]
  ];

  const $ = (s, r) => (r || document).querySelector(s);
  const reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  // React does not write the muted attribute to the HTML, so make sure the hero video can autoplay.
  const video = document.querySelector(".bg-video");
  // Visitors who ask for less motion, or for less data, get the still poster instead of the video.
  const saveData = navigator.connection && navigator.connection.saveData;
  if (video && (reduceMotion || saveData)) { video.pause(); video.removeAttribute("autoplay"); video.querySelectorAll("source").forEach(s => s.remove()); video.load(); }
  else if (video) { video.muted = true; const p = video.play(); if (p && p.catch) p.catch(() => {}); }

  // ------------------------------------------------------------------ mobile menu
  const burger = $(".burger"), sheet = $(".sheet"), overlay = $(".overlay");
  function setMenu(open) {
    burger.setAttribute("aria-expanded", String(open));
    burger.setAttribute("aria-label", open ? "Close menu" : "Open menu");
    sheet.hidden = !open; overlay.hidden = !open;
    document.body.classList.toggle("menu-open", open);
  }
  burger.addEventListener("click", () => setMenu(burger.getAttribute("aria-expanded") !== "true"));
  overlay.addEventListener("click", () => setMenu(false));
  sheet.querySelectorAll("a").forEach(a => a.addEventListener("click", () => setMenu(false)));
  document.addEventListener("keydown", e => { if (e.key === "Escape" && !sheet.hidden) { setMenu(false); burger.focus(); } });
  window.addEventListener("resize", () => { if (window.innerWidth > 720 && !sheet.hidden) setMenu(false); });

  // ------------------------------------------------------------------ stat count-up
  const easeOutCubic = t => 1 - Math.pow(1 - t, 3);
  const vals = [...document.querySelectorAll(".stat .val")];
  function show(el, v) {
    const dec = +el.dataset.dec || 0;
    el.textContent = v.toFixed(dec) + (el.dataset.suffix || "");
  }
  function countUp(el, i) {
    const target = parseFloat(el.dataset.target);
    if (reduceMotion) { show(el, target); return; }
    const dur = 1500 + i * 80;
    setTimeout(() => {
      const t0 = performance.now();
      (function tick(now) {
        const t = Math.min(1, (now - t0) / dur);
        show(el, target * easeOutCubic(t));
        if (t < 1) requestAnimationFrame(tick);
      })(t0);
    }, 480 + i * 90);
  }
  const statObs = new IntersectionObserver(es => {
    if (!es.some(e => e.isIntersecting)) return;
    statObs.disconnect();
    vals.forEach(countUp);
  }, { threshold: 0.25 });
  if (vals.length) statObs.observe($(".stats"));

  // ------------------------------------------------------------------ scroll reveal
  const revealObs = new IntersectionObserver(es => es.forEach(e => {
    if (e.isIntersecting) { e.target.classList.add("is-in"); revealObs.unobserve(e.target); }
  }), { threshold: 0.12, rootMargin: "0px 0px -6% 0px" });
  document.querySelectorAll(".reveal").forEach(n => reduceMotion ? n.classList.add("is-in") : revealObs.observe(n));

  // ------------------------------------------------------------------ demo
  const demo = $("#demo"), filesEl = $("#files"), wheel = $("#wheel"), ghost = $("#ghost"),
        cursor = $("#cursor"), toast = $("#toast"), hint = $("#demo-hint");
  const SVGNS = "http://www.w3.org/2000/svg";
  const C = 180, ROUT = 148, RIN = 80, INSET = 5, GAP = 1.6, ACCENT = "#ffffff";

  let files = [];
  let drag = null;          // { file, el, sx, sy, open, cx, cy, scale, targets, hover }
  let autoplay = true, autoTimer = null, toastTimer = null;

  function extOf(name) { return name.split(".").pop().toUpperCase(); }
  function baseOf(name) { return name.replace(/\.[^.]+$/, ""); }

  function renderFiles() {
    filesEl.innerHTML = "";
    files.forEach((f, i) => {
      const el = document.createElement("div");
      el.className = "file" + (f.isNew ? " is-new" : "");
      el.dataset.index = i;
      const color = f.nobg ? "#74AAFF" : KINDS[f.kind].color;
      el.innerHTML = '<div class="ficon' + (f.nobg ? " checker" : "") + '" style="--c:' + color + '"><b>' + extOf(f.name) + '</b></div><div class="fname"></div>';
      el.querySelector(".fname").textContent = f.name;
      el.addEventListener("pointerdown", onDown);
      filesEl.appendChild(el);
      f.isNew = false;
    });
  }

  function resetFiles() {
    files = START_FILES.map(([name, kind]) => ({ name, kind }));
    renderFiles();
  }

  function local(e) {
    const r = demo.getBoundingClientRect();
    return { x: e.clientX - r.left, y: e.clientY - r.top };
  }

  // --- wheel drawing
  function P(r, deg) { const a = deg * Math.PI / 180; return [C + r * Math.sin(a), C - r * Math.cos(a)]; }
  function sectorPath(r1, r2, a0, a1) {
    const large = a1 - a0 > 180 ? 1 : 0;
    const [x0, y0] = P(r2, a0), [x1, y1] = P(r2, a1), [x2, y2] = P(r1, a1), [x3, y3] = P(r1, a0);
    return `M${x0} ${y0}A${r2} ${r2} 0 ${large} 1 ${x1} ${y1}L${x2} ${y2}A${r1} ${r1} 0 ${large} 0 ${x3} ${y3}Z`;
  }
  function el(tag, attrs, text) {
    const n = document.createElementNS(SVGNS, tag);
    for (const k in attrs) n.setAttribute(k, attrs[k]);
    if (text != null) n.textContent = text;
    return n;
  }
  function buildWheel(targets, file) {
    wheel.innerHTML = "";
    wheel.appendChild(el("circle", { cx: C, cy: C, r: ROUT, fill: "rgba(32,32,32,.97)", stroke: "rgba(255,255,255,.16)" }));
    const n = targets.length, span = 360 / n;
    targets.forEach((t, i) => {
      const mid = i * span;
      const [ax, ay] = P(RIN + 14, mid - span / 2), [bx, by] = P(ROUT - 14, mid - span / 2);
      wheel.appendChild(el("line", { x1: ax, y1: ay, x2: bx, y2: by, stroke: "rgba(255,255,255,.09)" }));
      wheel.appendChild(el("path", { class: "sector", d: sectorPath(RIN + INSET, ROUT - INSET, mid - span / 2 + GAP, mid + span / 2 - GAP), fill: "rgba(255,255,255,0)", "data-i": i }));
      const [lx, ly] = P((RIN + ROUT) / 2, mid);
      wheel.appendChild(el("text", { class: "label" + (t[1].length > 5 ? " small" : ""), x: lx, y: ly, "text-anchor": "middle", "dominant-baseline": "central", "data-l": i }, t[1]));
    });
    wheel.appendChild(el("circle", { cx: C, cy: C, r: RIN, fill: "none", stroke: "rgba(255,255,255,.09)" }));
    wheel.appendChild(el("text", { class: "c-title", x: C, y: C - 6, "text-anchor": "middle", id: "w-title" }, extOf(file.name)));
    wheel.appendChild(el("text", { class: "c-sub", x: C, y: C + 16, "text-anchor": "middle", id: "w-sub" }, "1 file"));
  }
  function setHover(i) {
    if (!drag || drag.hover === i) return;
    const prev = drag.hover;
    if (prev >= 0) {
      wheel.querySelector('[data-i="' + prev + '"]').setAttribute("fill", "rgba(255,255,255,0)");
      wheel.querySelector('[data-l="' + prev + '"]').setAttribute("fill", "#f3f3f3");
    }
    drag.hover = i;
    const title = $("#w-title", wheel), sub = $("#w-sub", wheel);
    if (i >= 0) {
      wheel.querySelector('[data-i="' + i + '"]').setAttribute("fill", ACCENT);
      wheel.querySelector('[data-l="' + i + '"]').setAttribute("fill", "#101010");
      title.textContent = drag.targets[i][1];
      sub.textContent = drag.targets[i][2];
    } else {
      title.textContent = extOf(drag.file.name);
      sub.textContent = "Release here to cancel";
    }
  }

  function openWheel(x, y) {
    const w = demo.clientWidth;
    const size = Math.min(360, w - 16);
    const scale = size / 360;
    let left = x - size / 2, top = y - size / 2;
    left = Math.max(8, Math.min(left, w - size - 8));
    top = Math.max(-size * 0.25, top);
    wheel.style.width = wheel.style.height = size + "px";
    wheel.style.left = left + "px";
    wheel.style.top = top + "px";
    drag.cx = left + size / 2; drag.cy = top + size / 2; drag.scale = scale;
    drag.targets = KINDS[drag.file.kind].targets.filter(t => t[0] !== drag.file.name.split(".").pop().toLowerCase());
    drag.hover = -1;
    buildWheel(drag.targets, drag.file);
    // force reflow so the open transition plays
    void wheel.getBoundingClientRect();
    wheel.classList.add("is-open");
    ghost.textContent = drag.file.name;
    ghost.classList.add("is-on");
    drag.el.classList.add("is-dragging");
    drag.open = true;
  }

  function hitIndex(x, y) {
    const dx = (x - drag.cx) / drag.scale, dy = (y - drag.cy) / drag.scale;
    const d = Math.hypot(dx, dy), n = drag.targets.length;
    if (d < RIN || d > ROUT + 6) return -1;
    let a = Math.atan2(dx, -dy) * 180 / Math.PI; if (a < 0) a += 360;
    const span = 360 / n;
    return Math.floor((a + span / 2) / span) % n;
  }

  function moveTo(x, y) {
    if (!drag) return;
    if (!drag.open && Math.hypot(x - drag.sx, y - drag.sy) > 8) openWheel(x, y);
    if (drag.open) {
      ghost.style.transform = `translate(${x + 14}px, ${y + 18}px)`;
      setHover(hitIndex(x, y));
    }
  }

  function release() {
    if (!drag) return;
    const d = drag; drag = null;
    wheel.classList.remove("is-open");
    ghost.classList.remove("is-on");
    d.el.classList.remove("is-dragging");
    if (d.open && d.hover >= 0) convert(d.file, d.targets[d.hover]);
  }

  function convert(file, t) {
    const nobg = t[0] === "nobg";
    const ext = nobg ? "png" : t[0] === "hevc" ? "mp4" : t[0];
    const sfx = nobg ? " (no bg)" : t[0] === "hevc" ? " (hevc)" : "";
    let name = baseOf(file.name) + sfx + "." + ext, k = 1;
    while (files.some(f => f.name === name)) name = baseOf(file.name) + sfx + " (" + (k++) + ")." + ext;
    const kind = ["png", "jpg", "webp", "avif", "ico", "gif", "tiff"].includes(ext) && file.kind !== "slides" ? "image"
               : ["mp3", "wav", "flac", "m4a", "ogg", "opus", "wma"].includes(ext) ? "audio"
               : ["mp4", "mkv", "webm", "mov", "avi", "hevc"].includes(ext) ? "video"
               : ["xlsx", "csv", "xls", "ods"].includes(ext) ? "sheet"
               : ["pptx", "ppt", "odp"].includes(ext) ? "slides" : file.kind === "image" ? "doc" : "doc";
    const idx = files.indexOf(file);
    files.splice(idx + 1, 0, { name, kind, isNew: true, nobg });
    if (files.length > 12) files = files.filter((f, i) => i < 6 || i >= files.length - 6);
    renderFiles();
    showToast(nobg ? "Background removed" : "Converted to " + t[1], name);
  }

  function showToast(title, body) {
    $("#toast-title").textContent = title;
    $("#toast-body").textContent = body;
    toast.classList.add("is-on");
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => toast.classList.remove("is-on"), 2200);
  }

  // --- real pointer
  function onDown(e) {
    if (e.button !== 0) return;
    stopAuto();
    const i = +e.currentTarget.dataset.index;
    const p = local(e);
    drag = { file: files[i], el: e.currentTarget, sx: p.x, sy: p.y, open: false, hover: -1 };
    try { e.currentTarget.setPointerCapture(e.pointerId); } catch (_) { /* synthetic events */ }
    e.currentTarget.addEventListener("pointermove", onMove);
    e.currentTarget.addEventListener("pointerup", onUp);
    e.currentTarget.addEventListener("pointercancel", onUp);
    e.preventDefault();
  }
  function onMove(e) { const p = local(e); moveTo(p.x, p.y); }
  function onUp(e) {
    const t = e.currentTarget;
    t.removeEventListener("pointermove", onMove);
    t.removeEventListener("pointerup", onUp);
    t.removeEventListener("pointercancel", onUp);
    release();
  }

  // --- autoplay (a ghost cursor performs the gesture until the visitor tries it)
  const SCRIPT = [["vacation.heic", "png"], ["trailer.mov", "mp4"], ["contract.docx", "pdf"], ["vacation.heic", "nobg"], ["podcast.wav", "mp3"]];
  let step = 0;

  function sleep(ms) { return new Promise(r => { autoTimer = setTimeout(r, ms); }); }
  function tween(from, to, ms, fn) {
    return new Promise(res => {
      const t0 = performance.now();
      (function frame(now) {
        if (!autoplay) return res();
        const k = Math.min(1, (now - t0) / ms), e = k < .5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2;
        fn(from.x + (to.x - from.x) * e, from.y + (to.y - from.y) * e);
        if (k < 1) requestAnimationFrame(frame); else res();
      })(performance.now());
    });
  }
  function placeCursor(x, y) { cursor.style.transform = `translate(${x - 3}px, ${y - 2}px)`; }

  async function runAuto() {
    if (reduceMotion) return;
    await sleep(900);
    let pos = { x: demo.clientWidth * 0.5, y: 260 };
    cursor.classList.add("is-on");
    placeCursor(pos.x, pos.y);
    while (autoplay) {
      const [fname, ext] = SCRIPT[step++ % SCRIPT.length];
      if (step % SCRIPT.length === 1 && step > 1) { resetFiles(); await sleep(300); }
      const fIndex = files.findIndex(f => f.name === fname);
      const tile = filesEl.children[fIndex];
      if (!tile || !autoplay) break;
      const dr = demo.getBoundingClientRect(), tr = tile.getBoundingClientRect();
      const start = { x: tr.left - dr.left + tr.width / 2, y: tr.top - dr.top + 38 };
      await tween(pos, start, 650, placeCursor); if (!autoplay) break;
      cursor.classList.add("shift");
      await sleep(250); if (!autoplay) break;
      drag = { file: files[fIndex], el: tile, sx: start.x, sy: start.y, open: false, hover: -1 };
      const open = { x: start.x + 24, y: start.y + 70 };
      await tween(start, open, 260, (x, y) => { placeCursor(x, y); moveTo(x, y); }); if (!autoplay) break;
      const ti = drag.targets.findIndex(t => t[0] === ext);
      const span = 360 / drag.targets.length, ang = ti * span * Math.PI / 180, r = (RIN + ROUT) / 2 * drag.scale;
      const target = { x: drag.cx + r * Math.sin(ang), y: drag.cy - r * Math.cos(ang) };
      await sleep(250);
      await tween(open, target, 700, (x, y) => { placeCursor(x, y); moveTo(x, y); }); if (!autoplay) break;
      await sleep(420); if (!autoplay) break;
      release();
      cursor.classList.remove("shift");
      pos = target;
      await sleep(1500);
    }
  }
  function stopAuto() {
    if (!autoplay) return;
    autoplay = false;
    clearTimeout(autoTimer);
    cursor.classList.remove("is-on", "shift");
    if (drag) release();
    hint.textContent = "Your turn: drag any file and drop it on a format";
  }
  $("#replay").addEventListener("click", () => {
    stopAuto();
    resetFiles();
    autoplay = true; step = 0;
    hint.textContent = "Press and drag a file to try it — the wheel opens under your cursor";
    runAuto();
  });

  resetFiles();
  // Start the demo only once it scrolls into view.
  const demoObs = new IntersectionObserver(es => {
    if (es[0].isIntersecting) { demoObs.disconnect(); runAuto(); }
  }, { threshold: 0.35 });
  demoObs.observe(demo);

  // ------------------------------------------------------------------ formats
  const FORMATS = {
    images: { c: "#74AAFF", title: "Images", inn: "PNG JPG JPEG JFIF WEBP SVG HEIC HEIF AVIF JXL GIF BMP TIFF TIF ICO TGA PSD DDS QOI PCX DNG CR2 NEF ARW", out: ["Remove BG*", "PNG", "JPG", "WEBP", "AVIF", "PDF", "JXL", "ICO", "GIF", "TIFF", "BMP", "TGA"], engine: "Windows Imaging · ffmpeg · Edge (SVG) · IS-Net AI",
      notes: "Phone photos are rotated correctly. SVGs are rendered sharply at 1024 px or larger. Transparent areas become white in JPG, AVIF and PDF. ICO files contain sizes from 16 to 256 px. Tools: Edit, Crop (same exact size for a whole batch), Resize, Compress, Rotate, Flip, Enhance, B&W." },
    audio: { c: "#3FE6AE", title: "Audio", inn: "MP3 WAV FLAC AAC M4A OGG OPUS WMA AIFF M4R AMR", out: ["MP3", "WAV", "FLAC", "M4A", "OGG", "OPUS", "WMA", "M4R*"], engine: "ffmpeg",
      notes: "MP3 uses high-quality VBR, FLAC is lossless, M4A is AAC at 192 kbps and Opus is ideal for voice. Tools: Edit, Trim, Compress, Normalize, Mono, Fade, Trim silence, Speed, Ringtone (*30 s iPhone M4R)." },
    video: { c: "#FF8A70", title: "Video", inn: "MP4 MKV MOV AVI WEBM WMV FLV M4V MPG MPEG TS MTS M2TS 3GP OGV VOB", out: ["MP4", "HEVC", "AV1", "WEBM", "MOV", "MKV", "GIF", "MP3", "AVI", "WMV", "M4V", "MPG", "OGV", "FLV"], engine: "ffmpeg",
      notes: "MP4 is H.264 and starts fast on the web. HEVC and AV1 give the same quality at about half the size. WebM uses VP9 and Opus, and GIFs get an optimised palette. Tools: Edit, Trim, Compress, Resize, Speed, Mute, Rotate, Snapshot." },
    docs: { c: "#B69CFF", title: "Documents", inn: "DOCX DOC RTF ODT PDF TXT MD HTML", out: ["PDF", "DOCX", "DOC", "RTF", "ODT", "TXT", "HTML"], engine: "Microsoft Word · LibreOffice",
      notes: "Turns PDFs back into editable Word files. Text is exported as UTF-8, and Markdown opens as plain text." },
    sheets: { c: "#A6E04A", title: "Spreadsheets", inn: "XLSX XLS CSV ODS", out: ["XLSX", "CSV", "PDF", "XLS", "ODS"], engine: "Microsoft Excel · LibreOffice",
      notes: "CSV is exported in UTF-8 so accents survive. PDF uses the workbook's print settings." },
    slides: { c: "#FF7AB8", title: "Slides", inn: "PPTX PPT ODP", out: ["PDF", "PPTX", "PPT", "ODP", "PNG"], engine: "Microsoft PowerPoint · LibreOffice",
      notes: "PNG exports one image per slide into a new folder next to the deck." }
  };
  const panel = $("#format-panel");
  function chip(text, cls, c) {
    const s = document.createElement("span");
    s.className = "chip" + (cls ? " " + cls : "");
    if (c) s.style.setProperty("--c", c);
    s.textContent = text;
    return s;
  }
  function showCat(key) {
    const f = FORMATS[key];
    document.querySelectorAll(".tab").forEach(t => t.setAttribute("aria-selected", String(t.dataset.cat === key)));
    panel.innerHTML = "";
    const col1 = document.createElement("div"); col1.className = "fp-col";
    col1.innerHTML = "<h4>Drag in</h4><p>Files Draggy recognises as " + f.title.toLowerCase() + ".</p>";
    const c1 = document.createElement("div"); c1.className = "chips";
    f.inn.split(" ").forEach(x => c1.appendChild(chip(x)));
    col1.appendChild(c1);

    const col2 = document.createElement("div"); col2.className = "fp-col";
    col2.innerHTML = "<h4>Drop on</h4><p>Options shown on the wheel.</p>";
    const c2 = document.createElement("div"); c2.className = "chips";
    f.out.forEach(x => c2.appendChild(x.endsWith("*") ? chip(x.slice(0, -1), "out star", f.c) : chip(x, "out", f.c)));
    col2.appendChild(c2);

    const col3 = document.createElement("div"); col3.className = "fp-col fp-engine";
    const a = document.createElement("span"); a.className = "mono"; a.textContent = "Powered by";
    const b = document.createElement("strong"); b.textContent = f.engine;
    const p = document.createElement("p"); p.textContent = f.notes; p.style.color = "var(--fg-2)"; p.style.margin = "0"; p.style.fontSize = "14.5px";
    col3.append(a, b, p);

    panel.append(col1, col2, col3);
  }
  document.querySelectorAll(".tab").forEach(t => {
    t.addEventListener("click", () => showCat(t.dataset.cat));
    t.addEventListener("keydown", e => {
      if (e.key !== "ArrowRight" && e.key !== "ArrowLeft") return;
      const tabs = [...document.querySelectorAll(".tab")], i = tabs.indexOf(t);
      const n = tabs[(i + (e.key === "ArrowRight" ? 1 : tabs.length - 1)) % tabs.length];
      n.focus(); showCat(n.dataset.cat);
    });
  });
  document.querySelectorAll("[data-cat-link]").forEach(a => a.addEventListener("click", () => showCat(a.dataset.catLink)));
  showCat("images");

  // ------------------------------------------------------------------ section highlighting
  // Nav has Home / Features / Formats / FAQ; the other sections map onto the nearest one.
  const map = { top: "top", how: "top", features: "features", formats: "formats", why: "formats", faq: "faq" };
  const navLinks = document.querySelectorAll(".nav a, .sheet a:not(.sheet-cta)");
  const secObs = new IntersectionObserver(entries => {
    entries.forEach(en => {
      if (!en.isIntersecting) return;
      const id = map[en.target.id];
      navLinks.forEach(a => a.classList.toggle("is-active", a.getAttribute("href") === "#" + id));
    });
  }, { rootMargin: "-45% 0px -50% 0px" });
  Object.keys(map).forEach(id => { const s = document.getElementById(id); if (s) secObs.observe(s); });

  // ------------------------------------------------------------------ smooth scrolling
  // Mouse-wheel steps glide to their target and in-page links ease to their section. Touchpads, touch screens,
  // keyboard and the scrollbar keep the browser's own scrolling. Off when the visitor prefers reduced motion.
  initSmoothScroll(reduceMotion);
}

function initSmoothScroll(reduceMotion) {
  // Wheel, touchpad, touch and keyboard scrolling stay native (fast and never "sticky").
  // Only in-page links (#features, #faq, logo → #top) are animated, with an ease-in-out curve.
  if (reduceMotion) return;
  const root = document.documentElement;
  let anim = 0;
  const stop = () => { if (anim) { cancelAnimationFrame(anim); anim = 0; root.style.scrollBehavior = ""; } };
  // Any direct input cancels the animation, so it never fights the visitor.
  ["wheel", "touchstart", "mousedown", "keydown"].forEach(t => window.addEventListener(t, stop, { passive: true }));

  function animateTo(y) {
    stop();
    const from = window.scrollY, to = Math.max(0, Math.min(root.scrollHeight - window.innerHeight, y));
    const dist = to - from;
    if (Math.abs(dist) < 2) return;
    const ms = Math.max(450, Math.min(1000, 350 + Math.abs(dist) * 0.1));
    const t0 = performance.now();
    root.style.scrollBehavior = "auto";          // the CSS smooth behaviour would fight the frames below
    const frame = now => {
      const t = Math.min(1, (now - t0) / ms);
      const k = t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
      window.scrollTo(0, from + dist * k);
      if (t < 1) anim = requestAnimationFrame(frame); else { anim = 0; root.style.scrollBehavior = ""; }
    };
    anim = requestAnimationFrame(frame);
  }

  document.addEventListener("click", e => {
    if (e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    const a = e.target.closest && e.target.closest('a[href^="#"]');
    if (!a) return;
    const hash = a.getAttribute("href");
    const top = hash === "#top" || hash === "#";
    const el = top ? null : document.getElementById(decodeURIComponent(hash.slice(1)));
    if (!top && !el) return;
    e.preventDefault();
    if (history.pushState) history.pushState(null, "", top ? location.pathname : hash);
    animateTo(el ? el.getBoundingClientRect().top + window.scrollY - (parseFloat(getComputedStyle(el).scrollMarginTop) || 16) : 0);
  });
}
