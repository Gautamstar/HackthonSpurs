/** Bind a private product link to one receipt, publication and actual product without putting its name in the URL. */
export async function draftDigest(documentId: string, version: number, fingerprint: string, product: string) {
  const bytes = new TextEncoder().encode(JSON.stringify([documentId, version, fingerprint, product]));
  const digest = await crypto.subtle.digest("SHA-256", bytes);
  return Array.from(new Uint8Array(digest), n => n.toString(16).padStart(2, "0")).join("");
}

/** Parse the exact two allowed selectors for a private product QR; these are selectors, never access credentials. */
export function parseDraft(query: string) {
  const p = new URLSearchParams(query), token = p.get("draft"), raw = p.get("projectionVersion");
  if (p.size !== 2 || !token || !/^[a-f0-9]{64}$/.test(token) || !raw || !/^[1-9][0-9]{0,9}$/.test(raw) ||
    Number(raw) > 2147483647) return;
  return { token, version: Number(raw) };
}
