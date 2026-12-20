import type { Metadata, Viewport } from "next";
import { Inter } from "next/font/google";
import Analytics from "@/components/Analytics";
import "./globals.css";

// Self-hosted by Next at build time: no request to Google, no render-blocking stylesheet, no layout shift.
const inter = Inter({ subsets: ["latin"], weight: ["400", "500", "600"], display: "swap", variable: "--font-inter" });

const SITE_URL = process.env.NEXT_PUBLIC_SITE_URL || "https://draggy-delta.vercel.app";
const TITLE = "Draggy — Convert Anything With One Drag";
const DESCRIPTION =
  "Draggy is a free app for Windows and Mac: hold Shift, drag files, drop them on a format. Convert images, audio, video and Office documents in batches, edit them, or remove image backgrounds with offline AI.";

export const metadata: Metadata = {
  metadataBase: new URL(SITE_URL),
  title: TITLE,
  description: DESCRIPTION,
  applicationName: "Draggy",
  authors: [{ name: "Hassan Iftikhar", url: "https://www.linkedin.com/in/hassaniftikhardev" }],
  creator: "Hassan Iftikhar",
  keywords: ["file converter", "Windows", "macOS", "Mac", "batch convert", "image converter", "video converter", "PDF", "remove background", "HEIC to JPG"],
  alternates: { canonical: "/" },
  icons: { icon: { url: "/assets/favicon.svg", type: "image/svg+xml" } },
  openGraph: {
    type: "website",
    url: "/",
    siteName: "Draggy",
    title: TITLE,
    description: DESCRIPTION,
    images: [{ url: "/assets/hero-poster.webp", width: 1600, height: 900, alt: "Draggy" }],
  },
  twitter: { card: "summary_large_image", title: TITLE, description: DESCRIPTION, images: ["/assets/hero-poster.webp"] },
  robots: { index: true, follow: true },
};

export const viewport: Viewport = {
  width: "device-width",
  initialScale: 1,
  viewportFit: "cover",
  themeColor: "#000000",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en" className={inter.variable}>
      <head>
        <link rel="preconnect" href="https://db.onlinewebfonts.com" crossOrigin="anonymous" />
        <link href="https://db.onlinewebfonts.com/c/8cb707a9b8a73f8a7403336b861c3074?family=BubbledotICG-FinePos" rel="stylesheet" />
        <link rel="preload" as="image" href="/assets/hero-poster.webp" fetchPriority="high" />
      </head>
      <body>
        {children}
        <Analytics />
      </body>
    </html>
  );
}
