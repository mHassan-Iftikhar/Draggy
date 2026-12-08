import type { IconDefinition } from "@fortawesome/fontawesome-common-types";

/**
 * Font Awesome icon rendered as inline SVG on the server: no icon stylesheet or font files to download,
 * and it inherits the surrounding colour and font size like the old <i> tags did.
 */
export default function Icon({ i, className }: { i: IconDefinition; className?: string }) {
  const [w, h, , , path] = i.icon;
  const d = Array.isArray(path) ? path : [path];
  return (
    <svg
      className={className ? "svg-ic " + className : "svg-ic"}
      viewBox={`0 0 ${w} ${h}`}
      aria-hidden="true"
      focusable="false"
      fill="currentColor"
    >
      {d.map((p, n) => <path key={n} d={p} />)}
    </svg>
  );
}
