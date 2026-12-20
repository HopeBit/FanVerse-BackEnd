# SRS reference and version control

**Working reference** `docs/requirements/FanVerse_SRS.pdf` is the supplied engineering draft, document ID **FV-SRS-001**. Apply the accepted amendment below to `FR-IAM-01`. `FanVerse_SRS_extracted.txt` is a searchable helper for the supplied draft.

**Known source-version conflict:** The PDF cover/document-control section says **v1.0 Draft, dated 22 October 2026**, while most footers and Section 17's Team Implementation Annex say **v2.0 / 25 October 2026**. Do **not** silently modify the PDF, call it an approved v2.0, or infer that the annex supersedes signed decisions. Refer to it as `FV-SRS-001 (supplied draft with v1.0/v2.0 labels)` until the document owner publishes a corrected signed revision.

**Source of authority:** The original PDF is authoritative for what the submitted draft says; product/technical approvals are independently tracked in `docs/architecture/DECISIONS.md` and requirement-specific sign-off records. Requirements marked proposed or OPEN are not approved implementation choices.

**Change control:** Record the corrected version, revision date, approval owner, diff/CR IDs, and impact before replacing this PDF. Update `TRACEABILITY.md` and affected feature specs. No agent may assign a new version number to the PDF by itself.

## Accepted amendment for native Flutter authentication

The [FR-IAM-01 amendment](FanVerse_SRS_FR-IAM-01_amendment.pdf) replaces the wording and verification for that requirement in Section 5.1, PDF page 3. The [feature specification](../../specs/006-flutter-auth/spec.md#approval-record) records the team acceptance reported by the backend developer on 26 November 2026. The amendment addresses the authentication portion of DEC-04. Tenant roles and invite policy remain separate decisions.

## Successor DEC-04 direction — unified issuer

On 20 December 2026 the backend developer relayed the Tech Lead's decision to keep the web's Authorization Code + PKCE flow and replace the separate mobile issuer with a restricted Flutter custom grant on the same OpenIddict issuer. The mobile initial exchange is an explicit first-party exception to standard OIDC. [ADR-007](../architecture/DECISIONS.md#adr-007--unified-openiddict-issuance-for-flutter) records the decision and [FR-IAM-01 replacement text](../../specs/007-mobile-openiddict/spec.md#dec-04-and-fr-iam-01-amendment) provides the draft normative wording and verification for the next controlled SRS revision. Preserve both supplied PDFs as historical records. Implementation is authorized; document-owner publication of the revised SRS text and release verification remain pending. [Verification](../../specs/007-mobile-openiddict/verification.md).

**Finding relevant sections efficiently:**
- `rg -n 'FR-IAM-03|NFR-04|SEC-01' docs/requirements/TRACEABILITY.md docs/requirements/FanVerse_SRS_extracted.txt`
- Read matching lines and relevant surrounding section only; check PDF when exact wording/format affects the decision.
