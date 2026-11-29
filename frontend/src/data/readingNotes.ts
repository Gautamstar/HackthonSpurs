interface PublishedReading { readingState: string; status: string; mediaType: string }

/** Separate the two retained OCR diagnostics only when the server reports a completed, available image or PDF. */
export function readingNotes(reading: PublishedReading, issues: string[]) {
  const availableOcr = reading.status === "available" && reading.readingState === "Completed" &&
    (reading.mediaType.startsWith("image/") || reading.mediaType === "application/pdf");
  const notes: string[] = availableOcr ? issues.filter(issue =>
    issue === "ocr_record_boundaries_unverified" || issue === "unattributed_text") : [];
  return { notes, problems: notes.length ? issues.filter(issue => !notes.includes(issue)) : issues };
}
