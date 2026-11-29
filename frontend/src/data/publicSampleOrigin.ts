/** Allow a configured HTTPS origin only for the known synthetic product; never move a private draft off origin. */
export function publicSampleOrigin(config: string | undefined, product: string, sample: string, fallback: string) {
  if (!config || product !== sample) return fallback;
  try {
    const url = new URL(config);
    if (url.protocol === "https:" && !url.username && !url.password && url.pathname === "/" && !url.search && !url.hash)
      return url.origin + "/";
  } catch { /* Invalid deployment configuration keeps this sample on the current origin. */ }
  return fallback;
}
