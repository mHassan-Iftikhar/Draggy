import type { CSSProperties } from "react";
import SiteScripts from "@/components/SiteScripts";
import Icon from "@/components/Icon";
import { faApple, faGithub, faLinkedinIn, faWindows } from "@fortawesome/free-brands-svg-icons";
import { faCircleDot as faCircleDotReg, faCopy as faCopyReg, faFolder as faFolderReg } from "@fortawesome/free-regular-svg-icons";
import { faDisplay, faFilm, faImage, faLayerGroup, faLock, faMusic, faPenRuler, faRotateRight, faShieldHalved, faSliders, faWandMagicSparkles } from "@fortawesome/free-solid-svg-icons";

/** Where the Download buttons point. Set these in Vercel to override. */
const RELEASE = "https://github.com/mHassan-Iftikhar/Draggy/releases/latest/download/";
const WINDOWS_URL = process.env.NEXT_PUBLIC_DOWNLOAD_URL || RELEASE + "Draggy-1.0.0-win-x64.zip";
const MAC_URL = process.env.NEXT_PUBLIC_MAC_DOWNLOAD_URL || RELEASE + "Draggy-1.0.0-macos.dmg";

const GITHUB = "https://github.com/mHassan-Iftikhar";
const LINKEDIN = "https://www.linkedin.com/in/hassaniftikhardev";

function Downloads() {
  return (
    <div className="ctas">
      <a className="cta" href={WINDOWS_URL} download data-download="windows"><Icon i={faWindows} /> Download for Windows</a>
      <a className="cta" href={MAC_URL} download data-download="mac"><Icon i={faApple} /> Download for Mac</a>
    </div>
  );
}

export default function Home() {
  return (
    <>
    
    
    
    <section className="hero" id="top">
      <div className="bg" aria-hidden="true">
        <video className="bg-video" autoPlay muted loop playsInline preload="auto" poster="/assets/hero-poster.webp" aria-hidden="true">
          <source src="/assets/hero.mp4" type="video/mp4" />
        </video>
        <div className="bg-fade"></div>
      </div>
    
      <div className="page">
        <header className="header">
          <a className="logo" href="#top" aria-label="Draggy home"><img src="/assets/logo.webp" alt="" width="52" height="52" /></a>
    
          <nav className="nav" aria-label="Main">
            <a href="#top" className="is-active">Home</a>
            <a href="#features">Features</a>
            <a href="#formats">Formats</a>
            <a href="#faq">FAQ</a>
          </nav>
    
          <a className="signin" href="#download">Download</a>
    
          <button className="burger" type="button" aria-label="Open menu" aria-expanded="false" aria-controls="mobile-menu">
            <span></span><span></span><span></span>
          </button>
        </header>
    
        <div className="overlay" hidden></div>
        <nav className="sheet" id="mobile-menu" aria-label="Mobile" hidden>
          <a href="#top" className="is-active" style={{ "--i": "0" } as CSSProperties}>Home</a>
          <a href="#features" style={{ "--i": "1" } as CSSProperties}>Features</a>
          <a href="#formats" style={{ "--i": "2" } as CSSProperties}>Formats</a>
          <a href="#faq" style={{ "--i": "3" } as CSSProperties}>FAQ</a>
          <a className="sheet-cta" href="#download" style={{ "--i": "4" } as CSSProperties}>Download</a>
        </nav>
    
        <main className="hero-body">
          <div className="trust anim" style={{ "--d": ".05s" } as CSSProperties}>
            <span className="avatar a1"><span><Icon i={faImage} /></span></span>
            <span className="avatar a2"><span><Icon i={faMusic} /></span></span>
            <span className="avatar a3"><span><Icon i={faFilm} /></span></span>
            <span className="trust-pill">Works with 70+ file types</span>
          </div>
    
          <h1 className="headline">
            <span>Convert Anything</span>
            <span>With One Drag</span>
          </h1>
    
          <p className="sub anim" style={{ "--d": ".28s" } as CSSProperties}>Hold Shift, drag any file and drop it on a format. Images, audio, video and documents, converted and edited right on your computer.</p>
    
          <div className="anim-pulse" style={{ "--d": ".4s" } as CSSProperties}><Downloads /></div>
        </main>
    
        <div className="stats">
          <div className="stat anim" style={{ "--d": ".5s" } as CSSProperties}><span className="glyph" aria-hidden="true">&lt;</span><span className="val" data-target="73" data-suffix="+" data-dec="0">0+</span><span className="label">Input file types</span></div>
          <div className="stat anim" style={{ "--d": ".58s" } as CSSProperties}><span className="glyph" aria-hidden="true">&gt;</span><span className="val" data-target="44" data-suffix="" data-dec="0">0</span><span className="label">Output formats</span></div>
          <div className="stat anim" style={{ "--d": ".66s" } as CSSProperties}><span className="glyph" aria-hidden="true">*</span><span className="val" data-target="19" data-suffix="" data-dec="0">0</span><span className="label">One-drop tools</span></div>
          <div className="stat anim" style={{ "--d": ".74s" } as CSSProperties}><span className="glyph" aria-hidden="true">%</span><span className="val" data-target="100" data-suffix="%" data-dec="0">0%</span><span className="label">Offline &amp; private</span></div>
        </div>
      </div>
    </section>
    
    <div className="content">
    
    
    <section className="section" id="how">
      <div className="sec-head reveal">
        <p className="eyebrow"><span className="dots"></span>01 · How it works</p>
        <h2>Shift. Drag. Done.</h2>
        <p className="sec-sub">Draggy lives in your system tray, or the menu bar on a Mac, and waits for one gesture. There's no window to open and nothing to set up. Try it below.</p>
      </div>
    
      <div className="demo reveal" id="demo">
        <div className="window">
          <div className="win-bar">
            <span className="win-title"><Icon i={faFolderReg} /> This PC › Desktop › Project files</span>
            <span className="win-dots" aria-hidden="true"><i></i><i></i><i></i></span>
          </div>
          <div className="win-body" id="files" aria-label="Demo files: drag one onto the wheel"></div>
          <div className="win-foot"><span id="demo-hint">Press and drag a file to try it — the wheel opens under your cursor</span><button className="replay" id="replay" type="button"><Icon i={faRotateRight} /> Replay</button></div>
        </div>
        <svg className="wheel" id="wheel" viewBox="0 0 360 360" aria-hidden="true"></svg>
        <div className="ghost" id="ghost" aria-hidden="true"></div>
        <div className="cursor" id="cursor" aria-hidden="true"><svg viewBox="0 0 20 20"><path d="M3 2l13 7.2-5.6 1.3 3.4 6.3-2.2 1.2-3.4-6.3L4 15.4z" fill="#fff" stroke="#111" strokeWidth="1.1" strokeLinejoin="round"/></svg><span className="kbd-shift">Shift</span></div>
        <div className="toast" id="toast" role="status" aria-live="polite"><b id="toast-title">Converted to PNG</b><span id="toast-body">vacation.png</span></div>
      </div>
    
      <div className="steps">
        <article className="card reveal"><span className="num">01</span><h3>Hold Shift</h3><p>Select one file or a hundred in File Explorer or Finder, then hold <kbd>Shift</kbd>. On a Mac, press it once the drag has started.</p></article>
        <article className="card reveal"><span className="num">02</span><h3>Drag</h3><p>The format wheel opens under your cursor and shows only the formats your files can become.</p></article>
        <article className="card reveal"><span className="num">03</span><h3>Drop on a format</h3><p>Let go over PNG, MP3, PDF or any other format. A converted copy appears next to the original.</p></article>
      </div>
    </section>
    
    
    <section className="section" id="features">
      <div className="sec-head reveal">
        <p className="eyebrow"><span className="dots"></span>02 · Features</p>
        <h2>Built for the way you already work.</h2>
        <p className="sec-sub">A native app for Windows and Mac, for the conversions you do every week: quick, private and out of your way.</p>
      </div>
    
      <div className="features">
        <article className="card reveal"><span className="ic"><Icon i={faCircleDotReg} /></span><h3>Instant format wheel</h3><p>A circular picker opens at your cursor and lists only the formats that make sense for your files.</p></article>
        <article className="card reveal"><span className="ic"><Icon i={faCopyReg} /></span><h3>Batch conversion</h3><p>Select everything and drag once. Save to a new folder, next to the originals, or anywhere you pick.</p></article>
        <article className="card reveal"><span className="ic"><Icon i={faWandMagicSparkles} /></span><h3>AI background removal</h3><p>Drop a photo on <b>Remove BG</b> for a transparent PNG. It runs on your own computer, so nothing is uploaded.</p></article>
        <article className="card reveal"><span className="ic"><Icon i={faLock} /></span><h3>Private &amp; offline</h3><p>Every conversion happens on your machine. No account, no cloud, no file size limits.</p></article>
        <article className="card reveal"><span className="ic"><Icon i={faShieldHalved} /></span><h3>Originals stay safe</h3><p>Draggy always writes a new file and never overwrites anything. Taken names get (1), (2) and so on.</p></article>
        <article className="card reveal"><span className="ic"><Icon i={faDisplay} /></span><h3>Feels at home</h3><p>Built natively for Windows and for macOS. It follows your light or dark theme and accent colour, and tells you when a job finishes.</p></article>
        <article className="card reveal"><span className="ic"><Icon i={faPenRuler} /></span><h3>Built-in editors</h3><p>Crop, adjust colours, add filters and text to photos, or trim, crop and caption video and audio.</p></article>
        <article className="card reveal"><span className="ic"><Icon i={faSliders} /></span><h3>One-drop tools</h3><p>Compress, resize, rotate, enhance, mute, normalize or make a ringtone, each with a single drop on the wheel.</p></article>
        <article className="card reveal"><span className="ic"><Icon i={faLayerGroup} /></span><h3>Modern formats</h3><p>SVG, AVIF, JPEG XL, HEIC and camera RAW go in. AVIF, JXL, HEVC and AV1 come out.</p></article>
      </div>
    
      <div className="tools reveal">
        <div className="tools-col">
          <p className="tools-title"><Icon i={faImage} /> Image tools</p>
          <div className="chips"><span className="chip">Edit…</span><span className="chip">Crop…</span><span className="chip">Resize…</span><span className="chip">Compress…</span><span className="chip">Rotate</span><span className="chip">Flip</span><span className="chip">Enhance</span><span className="chip">B&amp;W</span></div>
          <p className="tools-note">Crop many photos to the same exact size at once (1080×1080, 1080×1350, 1920×1080 or custom). Resize by percent, longest side or exact pixels.</p>
        </div>
        <div className="tools-col">
          <p className="tools-title"><Icon i={faFilm} /> Video tools</p>
          <div className="chips"><span className="chip">Edit…</span><span className="chip">Trim…</span><span className="chip">Compress…</span><span className="chip">Resize…</span><span className="chip">Speed…</span><span className="chip">Mute</span><span className="chip">Rotate</span><span className="chip">Snapshot</span></div>
          <p className="tools-note">Pick quality, resolution and codec before compressing. The editor adds trim, crops for 9:16, 1:1 and 16:9, colour looks, captions and GIF export.</p>
        </div>
        <div className="tools-col">
          <p className="tools-title"><Icon i={faMusic} /> Audio tools</p>
          <div className="chips"><span className="chip">Edit…</span><span className="chip">Trim…</span><span className="chip">Compress…</span><span className="chip">Normalize</span><span className="chip">Mono</span><span className="chip">Fade</span><span className="chip">Trim silence</span><span className="chip">Speed…</span><span className="chip">Ringtone</span></div>
          <p className="tools-note">A waveform editor with trim, pitch-preserving speed, volume up to 300%, fades and loudness normalisation.</p>
        </div>
      </div>
    
      <div className="showcase reveal">
        <div className="showcase-copy">
          <p className="eyebrow"><span className="dots"></span>Editors · Windows</p>
          <h3>Small edits, without opening an editor app.</h3>
          <p>Hover <b>Tools ›</b> on the wheel and drop on <b>Edit…</b>. A clean window opens with your file, and saving writes a new copy next to the original.</p>
          <ul className="ticks">
            <li>Drag the corners to crop, or pick 1:1, 4:5, 16:9 or 9:16</li>
            <li>Live colour sliders, filters and hold-to-compare</li>
            <li>Add text and drag it into place</li>
            <li>Edit a whole batch with the same settings</li>
          </ul>
        </div>
        <figure className="shot shot-stack">
          <img src="/assets/editor.webp" decoding="async" width="1165" height="722" alt="Draggy image editor with a cropped photo, a caption and the text panel open" loading="lazy" />
          <img src="/assets/video-editor.webp" decoding="async" width="1165" height="722" alt="Draggy video editor showing a square-cropped clip with a caption, a timeline and export button" loading="lazy" />
        </figure>
      </div>
    
      <div className="showcase reveal">
        <div className="showcase-copy">
          <p className="eyebrow"><span className="dots"></span>Batch mode</p>
          <h3>One drag, a whole folder.</h3>
          <p>Drop more than one file and Draggy asks where the results should go. Press <kbd>Enter</kbd> to start, and it remembers your choice.</p>
          <ul className="ticks">
            <li>Create and name a new folder in place</li>
            <li>Keep each result next to its original</li>
            <li>Pick any location with the system folder picker</li>
          </ul>
        </div>
        <figure className="shot shot-small">
          <img src="/assets/save-dialog.webp" decoding="async" width="456" height="452" alt="Draggy's dialog asking where to save 12 converted files" loading="lazy" />
        </figure>
      </div>
    </section>
    
    
    <section className="section" id="formats">
      <div className="sec-head reveal">
        <p className="eyebrow"><span className="dots"></span>03 · Formats</p>
        <h2>70+ file types in. 40+ formats out.</h2>
        <p className="sec-sub">The wheel adapts to what you drag. Pick a category to see what Draggy accepts and produces.</p>
      </div>
    
      <div className="tabs reveal" role="tablist" aria-label="Format categories">
        <button role="tab" className="tab" aria-selected="true" data-cat="images">Images</button>
        <button role="tab" className="tab" aria-selected="false" data-cat="audio">Audio</button>
        <button role="tab" className="tab" aria-selected="false" data-cat="video">Video</button>
        <button role="tab" className="tab" aria-selected="false" data-cat="docs">Documents</button>
        <button role="tab" className="tab" aria-selected="false" data-cat="sheets">Spreadsheets</button>
        <button role="tab" className="tab" aria-selected="false" data-cat="slides">Slides</button>
      </div>
      <div className="format-panel reveal" id="format-panel" role="tabpanel"></div>
    
      <p className="engine-note reveal"><b>On Windows</b>, images use Windows Imaging, so phone photos are rotated correctly. SVGs are drawn by Microsoft Edge. Audio and video use <b>ffmpeg</b>. Documents, spreadsheets and slides use <b>Microsoft Office</b>, with <b>LibreOffice</b> as a fallback. Background removal runs the <b>IS-Net</b> model through ONNX Runtime.<br /><b>On a Mac</b>, images, PDFs, documents and common audio and video formats use what macOS has built in, and background removal uses Apple Vision. <b>ffmpeg</b> adds MP3, WEBM, MKV, OGG and more, and <b>LibreOffice</b> adds spreadsheets and slides.</p>
    </section>
    
    
    <section className="section" id="why">
      <div className="sec-head reveal">
        <p className="eyebrow"><span className="dots"></span>04 · Why Draggy</p>
        <h2>Converting a file shouldn't be a detour.</h2>
        <p className="sec-sub">A single format change usually sends you to a website or a heavy app. Draggy turns it into a gesture you already know.</p>
      </div>
    
      <div className="compare">
        <div className="card reveal">
          <p className="eyebrow">The usual way</p>
          <ol className="old">
            <li>Search the web for "heic to png"</li>
            <li>Upload a private photo to a stranger's server</li>
            <li>Wait, dodge the ads, hit the size limit</li>
            <li>Download, rename, move it back</li>
            <li>Repeat for the other 40 files</li>
          </ol>
        </div>
        <div className="card card-light reveal">
          <p className="eyebrow">With Draggy</p>
          <p className="big-step"><kbd>Shift</kbd> + drag → drop on <b>PNG</b></p>
          <p>Your files stay on your machine and come out where you want them. The same gesture works for a song, a video, a contract or a folder of photos.</p>
        </div>
      </div>
    </section>
    
    
    <section className="section" id="faq">
      <div className="sec-head reveal">
        <p className="eyebrow"><span className="dots"></span>05 · Get started</p>
        <h2>Set up in a minute.</h2>
      </div>
    
      <div className="card mac-open reveal" id="mac-open">
        <div>
          <p className="eyebrow"><Icon i={faApple} /> First launch on a Mac</p>
          <h3>Mac says “Draggy” Not Opened?</h3>
          <p>Apple shows this for apps without a paid developer signature. It doesn't mean malware was found. You can allow Draggy in a minute, once per download.</p>
        </div>
        <ol className="install">
          <li><span className="num">01</span><span>Drag Draggy into <b>Applications</b> and open it from there. When the warning appears, click <b>Done</b>, not Move to Bin.</span></li>
          <li><span className="num">02</span><span>Open <b>System Settings › Privacy &amp; Security</b> and scroll down to <b>Security</b>.</span></li>
          <li><span className="num">03</span><span>Next to the message about Draggy, click <b>Open Anyway</b> and enter your Mac password.</span></li>
          <li><span className="num">04</span><span>Draggy opens and its ring icon appears in the menu bar. Start dragging a file in Finder, then press <kbd>Shift</kbd>.</span></li>
        </ol>
        <details>
          <summary>No Open Anyway button?</summary>
          <p>It only shows for about an hour after a blocked launch. Open Draggy again, click <b>Done</b>, and go straight back to that page. If it's still blocked, open <b>Terminal</b>, paste this and press Return. It removes the “downloaded from the internet” mark from Draggy only, so use it only if you got Draggy from this site.</p>
          <code>xattr -d com.apple.quarantine /Applications/Draggy.app</code>
        </details>
      </div>

      <div className="setup">
        <div className="card reveal" id="requirements">
          <p className="eyebrow"><Icon i={faWindows} /> Windows</p>
          <ol className="install">
            <li><span className="num">01</span><span>Download the zip and extract it anywhere, for example <code>D:\Apps\Draggy</code>.</span></li>
            <li><span className="num">02</span><span>Run <code>Draggy.exe</code>. If Windows says it protected your PC, click <b>More info</b>, then <b>Run anyway</b>. A ring icon appears in the system tray.</span></li>
            <li><span className="num">03</span><span>Optional: right-click the tray icon and choose <b>Start with Windows</b>.</span></li>
          </ol>
          <ul className="reqs">
            <li><b>Windows 10 or 11</b>, 64-bit (.NET Framework 4.8 is built in)</li>
            <li><b>ffmpeg</b> for audio, video and WEBP: <code>winget install Gyan.FFmpeg</code></li>
            <li><b>Microsoft Office</b> or <b>LibreOffice</b> for documents, spreadsheets and slides</li>
            <li>About 400 MB of free disk space, including the AI model</li>
          </ul>
          <p className="eyebrow setup-mac"><Icon i={faApple} /> Mac</p>
          <ol className="install">
            <li><span className="num">01</span><span>Open the DMG and drag Draggy into <b>Applications</b>.</span></li>
            <li><span className="num">02</span><span>Open it. If macOS blocks it, follow the <a href="#mac-open">steps for the first launch</a>. You only do this once per download.</span></li>
            <li><span className="num">03</span><span>A ring icon appears in the menu bar. Start dragging a file, then press <kbd>Shift</kbd>.</span></li>
          </ol>
          <ul className="reqs">
            <li><b>macOS 13 or later</b>, Apple silicon or Intel. Background removal needs macOS 14.</li>
            <li>Optional: <b>ffmpeg</b> for MP3, WEBM, MKV, OGG and the audio tools: <code>brew install ffmpeg</code></li>
            <li>Optional: <b>LibreOffice</b> for spreadsheets and slides</li>
          </ul>
        </div>
    
        <div className="faq reveal">
          <details open><summary>Does Draggy upload my files anywhere?</summary><p>No. Every conversion, including background removal, runs locally on your computer. Draggy never connects to the internet.</p></details>
          <details><summary>Why do Windows and macOS show a warning?</summary><p>Draggy is made by <a href={LINKEDIN}>Hassan Iftikhar</a>. It doesn't have a paid developer signature yet, so Microsoft and Apple can't confirm that for you and show the developer as unknown. They do this for any new unsigned app, and it doesn't mean malware was found. The source code is on <a href="https://github.com/mHassan-Iftikhar/Draggy">GitHub</a>. Only download Draggy from this site or from there.</p></details>
          <details><summary>Will Shift-drag move my files by mistake?</summary><p>Not when you drop on the wheel: Draggy answers the drop with "copy", so your original stays where it was. If you let go outside the wheel, Explorer or Finder handles the drop as usual.</p></details>
          <details><summary>Can I convert many files at once?</summary><p>Yes. Select them all and drag once. The wheel only offers formats every selected file supports, and a short dialog asks where to save.</p></details>
          <details><summary>Can I crop many photos to the same size?</summary><p>Yes. Drop them on <b>Tools › Crop…</b>, and pick an output size such as 1080×1350. On Windows you can also adjust the frame. Every photo is saved at exactly that size.</p></details>
          <details><summary>How good is the background removal?</summary><p>On Windows, Draggy uses IS-Net, a high-accuracy model for people, products and objects. A typical photo takes 2–5 seconds on a modern CPU. On a Mac it uses the subject detection built into macOS 14 and later.</p></details>
          <details><summary>Is the Mac version the same?</summary><p>The wheel, batch conversion, background removal and one-drop tools are the same idea on both. The full <b>Edit…</b> windows for photos, video and audio are only on Windows for now, and a few formats differ. The Mac wheel shows only what your Mac can make.</p></details>
          <details><summary>How do I uninstall it?</summary><p>On Windows, run <b>Uninstall.exe</b> in the Draggy folder. On a Mac, turn off <i>Open at Login</i> if you enabled it, quit Draggy from the menu bar and move it to the Trash.</p></details>
        </div>
      </div>
    </section>
    
    
    <section className="final reveal" id="download">
      <img className="final-logo" src="/assets/logo.webp" alt="" width="52" height="52" />
      <h2 className="final-title">Convert It With One Drag</h2>
      <p className="sec-sub">Images, audio, video, documents and AI background removal, from the file you're already holding.</p>
      <Downloads />
      <p className="meta">Windows 10 &amp; 11 · 64-bit · Zip · 163 MB<br />macOS 13 or later · Apple silicon &amp; Intel · DMG · 1.3 MB<br /><a href="#mac-open">How to open it on a Mac</a><br />Made by <a href={LINKEDIN} target="_blank" rel="noopener">Hassan Iftikhar</a></p>
    </section>
    
    <footer className="footer">
      <a className="foot-brand" href="#top"><span className="logo logo-sm"><img src="/assets/logo.webp" alt="" width="52" height="52" /></span>Draggy</a>
      <nav className="foot-links" aria-label="Footer">
        <a href="#how">How it works</a><a href="#features">Features</a><a href="#formats">Formats</a><a href="#requirements">Requirements</a><a href="#faq">FAQ</a><button type="button" data-cookie-settings>Cookie settings</button>
      </nav>
      <p className="foot-legal">
        <span>© 2026 Draggy · Made by Hassan Iftikhar</span>
        <a href={LINKEDIN} target="_blank" rel="me noopener" aria-label="Hassan Iftikhar on LinkedIn"><Icon i={faLinkedinIn} /></a>
        <a href={GITHUB} target="_blank" rel="me noopener" aria-label="Hassan Iftikhar on GitHub"><Icon i={faGithub} /></a>
      </p>
    </footer>
    
    </div>
    
      <SiteScripts />
    </>
  );
}
