"use client";

import { useEffect } from "react";
import { initSite } from "@/lib/site.js";

/** Runs the page's interactive behaviour once the server-rendered markup is in the DOM. */
export default function SiteScripts() {
  useEffect(() => {
    initSite();
  }, []);
  return null;
}
