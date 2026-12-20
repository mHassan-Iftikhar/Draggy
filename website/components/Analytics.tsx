import Script from "next/script";

/** Google Tag Manager container. It carries the Google Analytics property, which is managed at tagmanager.google.com. */
const GTM_ID = process.env.NEXT_PUBLIC_GTM_ID || "GTM-MW7DNWRJ";

// Loads the container and reports clicks on the download buttons as download_windows / download_mac.
// (Analytics' own file_download event doesn't recognise .dmg files.)
const SNIPPET = `
window.dataLayer = window.dataLayer || [];
function gtag(){dataLayer.push(arguments);}
gtag('js', new Date());
dataLayer.push({'gtm.start': Date.now(), event: 'gtm.js'});
document.addEventListener('click', function (e) {
  var a = e.target.closest && e.target.closest('a[data-download]');
  if (a) gtag('event', 'download_' + a.dataset.download);
});
`;

export default function Analytics() {
  if (process.env.NODE_ENV !== "production") return null; // local development would add fake visits
  return (
    <>
      <Script id="gtm-init" strategy="afterInteractive">{SNIPPET}</Script>
      <Script id="gtm" strategy="afterInteractive" src={`https://www.googletagmanager.com/gtm.js?id=${GTM_ID}`} />
    </>
  );
}
