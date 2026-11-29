import { escapeRegExp } from "./text";

const LEGAL = /^(.{2,70}?(?:\((?:Example|exemple)\) (?:Inc|Ltd)\.|\b(?:Inc|Ltd|Co|Corp)\.|\bLLC\b|S\.A\.(?: de C\.V\.)?|\binc\.))/;
const SUFFIX = /(?:,| (?:inc|ltd|llc|co|corp|s\.a|de c\.v)\.?(?=[\s,]|$)).*$/i;

/** The words that identify a company, without bracketed notes, addresses or legal endings. */
export function companyWords(name: string) {
  return name.replace(/\([^)]*\)/g, " ").replace(SUFFIX, "").trim().toLowerCase().split(/\s+/).filter(Boolean);
}

/** Two names match when one is the start of the other, so a short name matches the full legal one. */
export function sameCompany(a: string, b: string) {
  const [x, y] = [companyWords(a), companyWords(b)];
  return x.length > 0 && y.length > 0 && x.slice(0, y.length).every((word, i) => word === y[i]);
}

/** Whether a short supplier name appears as whole words inside a longer legal name. */
export function namedIn(short: string, legal: string) {
  const [x, y] = [companyWords(short).join(" "), companyWords(legal).join(" ")];
  return sameCompany(short, legal) || (!!x && ` ${y} `.includes(` ${x} `));
}

const positionOf = (phrase: string, text: string) =>
  text.search(new RegExp(`(?<![\\p{L}])${escapeRegExp(phrase)}(?![\\p{L}])`, "iu"));

/** The known company named earliest in the text, by full name or by a first word no other company shares. */
function earliest(text: string, known: string[]) {
  return known
    .map((name) => {
      const words = companyWords(name);
      let at = words.length ? positionOf(words.join(" "), text) : -1;
      const shared = known.some((other) => !sameCompany(other, name) && companyWords(other)[0] === words[0]);
      if (at < 0 && words.length && !shared) at = positionOf(words[0], text);
      return { name, at };
    })
    .filter((c) => c.at >= 0)
    .sort((a, b) => a.at - b.at)[0]?.name;
}

/** Wording that names the company a document is about, which on a certificate is not the letterhead. */
const ABOUT = /(?:legal business name|management system of|certified organi[sz]ation|organisme certifié|système de management de la qualité de|\binsured\b)\s*:?\s*/i;

function declaredIn(text: string, known: string[]) {
  const label = text.match(ABOUT);
  if (!label) return undefined;
  const after = text.slice(label.index! + label[0].length, label.index! + label[0].length + 90);
  const legal = after.match(LEGAL)?.[1];
  return legal ? known.find((name) => sameCompany(name, legal)) ?? legal.trim() : earliest(after.slice(0, 60), known);
}

/** A sample-document notice and page number that can precede the letterhead in a text layer. */
const BANNER = /^.{0,200}?not for payment\.\s*(?:page \d+\s*)?/i;

/** Shown when a document names no company. */
export const UNMATCHED = "Supplier not matched";

/**
 * Whose document this is: the company it says it is about, else the letterhead, else the filename,
 * else the first known company the text names.
 */
export function companyOf(file: string, text: string, known: string[]) {
  const letterhead = declaredIn(text, known) ?? text.replace(BANNER, "").match(LEGAL)?.[1];
  if (letterhead) return known.find((name) => sameCompany(name, letterhead)) ?? letterhead.trim();
  return earliest(file.replace(/[_.-]+/g, " "), known) ?? earliest(text, known) ?? UNMATCHED;
}
