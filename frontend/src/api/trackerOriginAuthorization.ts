/** Current claim eligibility against its own historical link, not an approval or a coverage share. */
export interface TrackerOriginAuthorization {
  linkId: string;
  assertionId: string;
  version: number;
  eligible: boolean;
  restriction?: string;
}
