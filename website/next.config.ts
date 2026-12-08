import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  reactStrictMode: true,
  poweredByHeader: false,
  async headers() {
    return [
      {
        // Images, video and icons: cache for a week in the browser and a month at the edge,
        // then refresh in the background (file names are not hashed, so not "immutable").
        source: "/assets/:path*",
        headers: [{ key: "Cache-Control", value: "public, max-age=604800, s-maxage=2592000, stale-while-revalidate=86400" }],
      },
    ];
  },
};

export default nextConfig;
