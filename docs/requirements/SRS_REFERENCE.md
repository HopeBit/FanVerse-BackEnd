# SRS reference and version control

**Single working reference:** `docs/requirements/FanVerse_SRS.pdf`, document ID **FV-SRS-001**, engineering draft supplied with this repository. `FanVerse_SRS_extracted.txt` mirrors its contents only as a searchable helper; do not treat it as an independently approved revision.

**Known source-version conflict:** The PDF cover/document-control section says **v1.0 Draft, dated 22 October 2026**, while most footers and Section 17's Team Implementation Annex say **v2.0 / 25 October 2026**. Do **not** silently modify the PDF, call it an approved v2.0, or infer that the annex supersedes signed decisions. Refer to it as `FV-SRS-001 (supplied draft with v1.0/v2.0 labels)` until the document owner publishes a corrected signed revision.

**Source of authority:** The original PDF is authoritative for what the submitted draft says; product/technical approvals are independently tracked in `docs/architecture/DECISIONS.md` and requirement-specific sign-off records. Requirements marked proposed or OPEN are not approved implementation choices.

**Change control:** Record the corrected version, revision date, approval owner, diff/CR IDs, and impact before replacing this PDF. Update `TRACEABILITY.md` and affected feature specs. No agent may assign a new version number to the PDF by itself.

**Finding relevant sections efficiently:**
- `rg -n 'FR-IAM-03|NFR-04|SEC-01' docs/requirements/TRACEABILITY.md docs/requirements/FanVerse_SRS_extracted.txt`
- Read matching lines and relevant surrounding section only; check PDF when exact wording/format affects the decision.
