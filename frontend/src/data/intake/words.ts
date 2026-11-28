import { t as msg, type MessageKey } from "../../i18n/messages";

/** English names the rules store for document types, field labels and fixed values. */
const WORDS: Record<string, MessageKey> = {
  "Mill certificate": "intake.docMill",
  "ISO 9001 certificate": "intake.docIso",
  "CUSMA certification": "intake.docCusma",
  "Origin declaration": "intake.docDeclaration",
  "Insurance certificate": "intake.docInsurance",
  "Certificate": "intake.docCertificate",
  "Supplier notice": "intake.docNotice",
  "Invoice": "intake.docInvoice",
  "Company claims": "intake.docClaims",
  "Supplier not matched": "intake.supplierUnmatched",
  "Certificate number": "intake.fieldCertificateNumber",
  "Standard": "intake.fieldStandard",
  "Certified organization": "intake.fieldOrganization",
  "Valid from": "intake.fieldValidFrom",
  "Valid to": "intake.fieldValidTo",
  "Lot or heat number": "intake.fieldLot",
  "Material grade": "intake.fieldGrade",
  "Recycled content": "intake.fieldRecycled",
  "Part number": "intake.fieldPart",
  "Origin certification": "intake.fieldOriginNote",
  "Country of origin": "intake.fieldOriginCountry",
  "Country of melt or casting": "intake.fieldCastCountry",
  "Quality claim": "intake.fieldQualityClaim",
  "HS code": "intake.fieldHs",
  "Origin claim": "intake.fieldOriginClaim",
  "Unknown": "intake.valueUnknown",
  "Supplier does not certify origin": "intake.valueNotCertified",
  "ISO 9001 certified": "intake.valueIsoClaim",
  "North American or Canadian supply": "intake.valueRegionClaim",
};

/** Whether text is one of the stored names, ignoring inherited object properties. */
const known = (text: string) => Object.prototype.hasOwnProperty.call(WORDS, text);

/**
 * Show one of the rules' English names in the active language. Rules compare these names, so they
 * are translated only for display. Anything else, such as text from a document, is returned as is.
 */
export function word(text: string): string {
  if (known(text)) return msg(WORDS[text]);
  const origin = text.match(/^Origin of ([^,]+)$/);
  if (origin) return msg("intake.originOfPart", origin[1]);
  const split = text.match(/^([^,]+), ([^,]+)$/);
  return split && known(split[1]) ? `${msg(WORDS[split[1]])}, ${split[2]}` : text;
}
