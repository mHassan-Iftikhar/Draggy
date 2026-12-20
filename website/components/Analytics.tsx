"use client";

import { useEffect, useState } from "react";
import Script from "next/script";

/** Google Tag Manager container. It carries the Google Analytics property, which is managed at tagmanager.google.com. */
const GTM_ID = process.env.NEXT_PUBLIC_GTM_ID || "GTM-MW7DNWRJ";
const KEY = "draggy-cookies";
type Choice = "accepted" | "declined" | null;

// Runs only after the visitor accepts. Analytics cookies are allowed; advertising ones never are.
// Clicks on the download buttons are reported as download_windows / download_mac
// (Analytics' own file_download event doesn't recognise .dmg files).
const SNIPPET = `
window.dataLayer = window.dataLayer || [];
function gtag(){dataLayer.push(arguments);}
gtag('consent', 'default', {analytics_storage: 'granted', ad_storage: 'denied', ad_user_data: 'denied', ad_personalization: 'denied'});
gtag('js', new Date());
dataLayer.push({'gtm.start': Date.now(), event: 'gtm.js'});
document.addEventListener('click', function (e) {
  var a = e.target.closest && e.target.closest('a[data-download]');
  if (a) gtag('event', 'download_' + a.dataset.download);
});
`;

function saved(): Choice {
  try {
    const v = localStorage.getItem(KEY);
    return v === "accepted" || v === "declined" ? v : null;
  } catch { return null; }
}

function clearAnalyticsCookies() {
  for (const c of document.cookie.split(";")) {
    const name = c.split("=")[0].trim();
    if (!/^_ga/.test(name)) continue;
    for (const domain of ["", `; domain=${location.hostname}`]) document.cookie = `${name}=; path=/; max-age=0${domain}`;
  }
}

/** Cookie banner plus Google Analytics. Nothing from Google loads until the visitor accepts. */
export default function Analytics() {
  const [choice, setChoice] = useState<Choice>(null);
  const [open, setOpen] = useState(false);

  useEffect(() => {
    const c = saved();
    setChoice(c);
    setOpen(!c);
    const reopen = (e: MouseEvent) => {
      if ((e.target as Element).closest?.("[data-cookie-settings]")) setOpen(true);
    };
    document.addEventListener("click", reopen);
    return () => document.removeEventListener("click", reopen);
  }, []);

  const choose = (next: "accepted" | "declined") => {
    try { localStorage.setItem(KEY, next); } catch { /* private mode: the choice lasts for this visit */ }
    setOpen(false);
    if (next === "declined" && choice === "accepted") {
      clearAnalyticsCookies();
      location.reload(); // the tag is already running; a reload is the only clean way to stop it
      return;
    }
    setChoice(next);
  };

  return (
    <>
      {/* Local development would add fake visits, so the tag loads in production only. */}
      {choice === "accepted" && process.env.NODE_ENV === "production" && (
        <>
          <Script id="gtm-init" strategy="afterInteractive">{SNIPPET}</Script>
          <Script id="gtm" strategy="afterInteractive" src={`https://www.googletagmanager.com/gtm.js?id=${GTM_ID}`} />
        </>
      )}
      {open && (
        <section className="cookies" aria-label="Cookie choice">
          <p>Can we use Google Analytics cookies to count visits and download clicks? They stay off unless you accept.</p>
          <div>
            <button type="button" onClick={() => choose("declined")}>Decline</button>
            <button type="button" onClick={() => choose("accepted")}>Accept</button>
          </div>
        </section>
      )}
    </>
  );
}
