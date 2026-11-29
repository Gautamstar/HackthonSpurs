# Origin Vault: screenshare demo script

Gautam shares and drives the screen the whole time. Three speakers, about 4½ minutes.
Staging: https://web-staging-bf82b9b8.up.railway.app/

## Before you start

- **Tab 1:** a private window on the staging root URL (shows the intro page).
- **Tab 2:** the signed-in workspace on `#/documents`, light mode, tour closed.
- Have `demo/upload/UX-271.xlsx` and `demo/upload/factura-demo-1042.png` ready to drag in.
- The invoice must already be uploaded and read (OCR), and Open problems must show the four high-priority findings for the presenting account.
- Run the PL-204 audit claim once as a warm-up, so you know SPUR is responding.

---

## 0:00 [GAUTAM] The problem (Tab 1, intro page)

> "Small manufacturers have to prove where their products come from: for CUSMA duty-free treatment, for buyers, and soon for EU Digital Product Passports. The proof is buried in supplier certificates, invoices and spreadsheets, some scanned, some in French or Spanish. Origin Vault turns those files into evidence you can check. I'm Gautam, with Nathan and Dan."

*Scroll to the marked-up certificate.*

> "That's the idea in one picture: a value, the exact line it came from, and a person's note."

## 0:30 [GAUTAM] Upload with consent (Tab 2, Documents)

*Drag in both files. Don't submit.*

> "Each file gets its own decision. The spreadsheet is read locally on our server and never leaves. The scan goes to OCR only because I chose it, and file names are never sent."

*Click **Clear**.*

> "We uploaded these earlier."

## 0:50 [DAN] What happens behind the upload

> "Each upload becomes a durable job in Postgres, so a receipt survives restarts and a retry can't create a duplicate. Separate workers handle local reading, OCR and search indexing. Every line we read keeps its page or cell, and that's what makes the rest of the demo possible."

## 1:10 [GAUTAM] A Spanish scan, read (open the invoice)

> "Here's a Spanish invoice read by OCR: part PL-204, lot LT-8821, CAD 250, origin Canadá. Nathan, can we check a claim against it?"

## 1:25 [NATHAN] The LLM auditor (Documents → Search and indexing tools; Gautam types)

Claim 1: **"The steel plate PL-204 on invoice DEMO-1042 is of Mexican origin."** → **Run audit**

> "Mismatch, citing the exact line from the scan: 'País de origen declarado, Canadá'."

Claim 2: **"Invoice DEMO-1042 from Metales Prisma Demo totals CAD 300.00."** → **Run audit**

> "It catches wrong numbers too: mismatch, citing 'Total facturado, CAD 250'."

> "It searches the indexed transcripts, sends only the relevant passages to the model, and our code drops any finding that doesn't cite a real passage, so it can't invent evidence. Everything it says is advisory: the AI suggests, a person decides."

## 2:15 [GAUTAM] Open problems (`#/problems`)

> "And here's where people decide. Found automatically and ranked: four high-priority problems."

*Click the source link on the Alumarel ISO 9001 finding.*

> "The supplier's ISO 9001 certificate expired June 30th. One click lands on the French certificate with 'Date d'expiration' highlighted. It caught the same certificate in a separate supplier letter too."

*Go back.*

> "Bayline: origin unknown. AMB-240: a CUSMA certification with no HS code for this part. Each has a next step. Dan, what does this mean for a whole product?"

## 3:00 [DAN] Why we don't guess (Dashboard → choose SYNTH-FRAME-301 · Rev B)

> "This bill of materials totals 100 dollars, and 100% shows as unknown origin. One line even says 'United States' in the spreadsheet. But a country typed into your own BOM isn't proof. Until a supplier document backs it, we count it as unknown. Most tools would show a green checkmark. We show what you can actually prove."

## 3:35 [DAN] Passport (Passports → SYNTH-FRAME-301 → View passport)

> "Once the evidence is there, it becomes a product passport. The manufacturer picks which fields a buyer sees, each still tied to its source cell, and shares a private link or QR code."

## 4:00 [NATHAN] Close

> "Rules extract and check, AI reads scans and audits claims with citations, and a person approves everything before it counts. Origin Vault: evidence, never a verdict."

**[GAUTAM]** "Thanks. We're happy to take questions."

---

## Who takes which questions

- **Gautam:** the interface, upload consent, citations, three languages.
- **Nathan:** the audit agent, the models, how hallucinations are prevented.
- **Dan:** architecture, data storage and security, deployment, the value tracker and CUSMA logic.

## If something goes wrong

- **Audit is slow:** Nathan says "It usually takes a few seconds." If it fails, skip to claim 2.
- **Don't audit spreadsheets.** Staging currently indexes only OCR transcripts.
- **Skip Cost recovery.** It is empty for these documents.
- **"Is it compliant?"** Dan: "We show evidence, never a verdict. The company makes the claim with the evidence in hand."
