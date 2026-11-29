ORIGIN VAULT | INVENTED DEMO KIT
Every value and name in these files is made up. There are no customer documents and no passwords.
Staging: https://web-staging-bf82b9b8.up.railway.app/
Use your own authorized access. Do not share sign-in details in the group chat.

RECOMMENDED WALKTHROUGH (4 MINUTES)
1. The files to upload are in demo/upload (or unzip the kit if you received it as a ZIP). Do not upload the ZIP or this guide.
2. In Documents, choose UX-271.xlsx, check that it says it will be read locally, and click "Upload and process".
3. On the document page, find SYN-UX-PIN-271: 2 EA, supplier Invented Blueworks, declared origin Canada, unit cost CAD 23.50.
   The second line is SYN-UX-CAP-271: 3 EA, USD 71.25 per unit. Its origin cell is empty, and the app must not make one up.
4. From Products / Articles, open the article, its source document and, once it is ready, the private passport.
   What was read is not a certification. Do not add amounts in different currencies together.
5. To show OCR, choose factura-demo-1042.png and check that it says it will be sent to SPUR before processing.
   The answer to compare against: invoice DEMO-1042; supplier Metales Prisma Demo; one line, PL-204, steel plate
   ("Placa de acero"); lot LT-8821, 10 units, CAD 25.00 per unit, CAD 250.00 total, declared origin Canada ("Canadá").
   The invoice itself is in Spanish on purpose.
6. Ask the audit agent. After step 5, wait about a minute for the invoice to be indexed for search.
   In Documents, open "Search and indexing tools", type a claim under "Audit a claim against indexed evidence" and click "Run audit".
   Try: "The steel plate PL-204 on invoice DEMO-1042 is of Mexican origin."
   Expect a mismatch finding that cites the invoice line "País de origen declarado | Canadá".
   Also try: "Invoice DEMO-1042 from Metales Prisma Demo totals CAD 300.00." Expect a mismatch citing "Total facturado | CAD 250.00".
   Audit findings are AI suggestions with sources, not decisions. A person checks each one against the cited file.
   The audit searches indexed OCR transcripts, so use claims about the scanned invoice.

OPTIONAL TESTS
- factura-demo-1042.pdf: the same invoice as the PNG, as a PDF. Use it to compare the two formats.
  If you upload both, they are two uploads of one source document, not two separate purchases.
- SYNTH-FRAME-301-B.xlsx (read locally): bill of materials for revision B of SYNTH-FRAME-301.
  Three components: SYN-PIN 3 EA, SYN-CAP 1 EA and SYN-RAIL 2 EA, costing CAD 15, 25 and 60 respectively.
  Only SYN-RAIL has a country of origin (United States), so the other two show as unknown origin.
- DEMO-CSV-310.csv (read locally): CSV-PIN-310, 4 EA at CAD 8.50 (Canada); CSV-CAP-310, 2 EA at CAD 12.00 (Mexico).
- Mixed upload: select DEMO-CSV-310.csv and factura-demo-1042.pdf together. Before sending,
  check that the CSV says it will be read locally and the PDF says OCR/SPUR.

These are the reference values in the files, not a guarantee of what OCR returns.
If a field is missing or different, open that document, compare the reading with the file and check "Needs attention".
Do not upload the same file again just because it is still processing.
