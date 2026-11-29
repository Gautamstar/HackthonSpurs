import type { ReadResult } from "../../api/types";
import type { ReviewItem } from "../types";
import { sectionsOf, type Section } from "./text";

/** An upload with its reading and the values the text rules found in it. */
export interface Scanned {
  item: ReviewItem;
  reading: ReadResult;
}

export interface Located extends Scanned {
  section: Section;
}

/** Every page, row or cell of every upload, for rules that search across documents. */
export const sectionsIn = (docs: Scanned[]): Located[] =>
  docs.flatMap((d) => sectionsOf(d.reading).map((section) => ({ ...d, section })));
