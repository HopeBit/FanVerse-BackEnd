# Traceability — complete source ID index and evidence register

**Canonical source:** `docs/requirements/FanVerse_SRS.pdf` (document **FV-SRS-001**, *draft*; version labels conflict — see `SRS_REFERENCE.md`). This index is generated from the first occurrences of identifiable IDs in the supplied extraction; descriptions are **search hints, not authoritative quotations**. Verify precise wording/priority in the original PDF before implementation or acceptance.

**Status interpretation:** `NOT_ASSESSED` = no implementation claim; `FOUNDATION_ONLY` = partial structural evidence only; `PENDING` = targeted behavior not verified; `OPEN` = requires decision. All statuses require links to code, tests, reviewer/approval and runtime evidence before marking VERIFIED. The page column refers to the **PDF page (1-based)**, not necessarily its printed footer page.

**Find an ID quickly:** `rg -n 'FR-IAM-03|SEC-01' docs/requirements/TRACEABILITY.md docs/requirements/FanVerse_SRS_extracted.txt`.

**Inventory totals:** 79 FR + 20 NFR + 18 BR + 10 SEC + 12 UC + 6 UAT + 10 DEC = **155 IDs** in the supplied draft. The RTL-encoded DEC-10 was checked directly against the last PDF page because the text extraction did not match the usual Latin-ID pattern.

**Current verified baseline** is in `docs/architecture/BASELINE.md` and relevant decisions are in `docs/architecture/DECISIONS.md`. For each implemented feature, replace generic status with evidence link (test path, PR, CI run, API contract, signed change record). Merely mentioning an ID does not constitute acceptance.

## Functional requirements (FR) — 79 IDs
| ID | PDF page | Search hint (check source) | Evidence status | Evidence / owner |
|---|---:|---|---|---|
| FR-ADS-01 | 5 | Admin shall create sponsor and advertising campaign with title, approved creative, CTA, | NOT_ASSESSED | — |
| FR-ADS-02 | 5 | App and fan web shall show a limited sponsored placement with clear advertisement labeling. | NOT_ASSESSED | — |
| FR-ADS-03 | 5 | System shall track eligible impression and click events with anti-duplication guardrails. | NOT_ASSESSED | — |
| FR-ADS-04 | 5 | Sponsor manager shall access only aggregate performance data for owned campaign. | NOT_ASSESSED | — |
| FR-ADS-05 | 5 | Admin shall pause/unpublish a campaign immediately. | NOT_ASSESSED | — |
| FR-ADS-06 | 5 | Sponsor may submit creative for organizer approval through portal. | NOT_ASSESSED | — |
| FR-ADS-07 | 5 | Campaign targeting shall use consent-based, non-sensitive segments with frequency capping. | NOT_ASSESSED | — |
| FR-ADS-08 | 5 | Billing/reporting shall reconcile campaign delivery against contract obligations. | NOT_ASSESSED | — |
| FR-ADS-09 | 5 | Attribution models shall separate view, click, conversion and booking data. | NOT_ASSESSED | — |
| FR-AI-01 | 7 | AI assistant shall answer event, venue, travel and transport questions from approved knowledge. | NOT_ASSESSED | — |
| FR-AI-02 | 7 | Assistant shall avoid inventing booking availability and official privileges. | NOT_ASSESSED | — |
| FR-AI-03 | 7 | Assistant shall provide translation with language-quality validation. | NOT_ASSESSED | — |
| FR-AI-04 | 7 | Assistant shall control prompt injection, PII exposure, model usage and costs. | NOT_ASSESSED | — |
| FR-AI-05 | 7 | Supported Asian fan languages shall be prioritized from validated demand. | NOT_ASSESSED | — |
| FR-BILL-01 | 7 | Organizer shall choose entitlement plan with bounded seats/features. | NOT_ASSESSED | — |
| FR-BILL-02 | 7 | Invoices and payment states shall reconcile licensed payment provider records. | NOT_ASSESSED | — |
| FR-BILL-03 | 7 | Refund/cancellation obligations shall follow partner agreements and consumer rules. | NOT_ASSESSED | — |
| FR-BILL-04 | 7 | White-label settings shall configure branding, domains and permissions per tenant. | NOT_ASSESSED | — |
| FR-BILL-05 | 7 | Admin may export aggregated/anonymized reports subject to policies. | NOT_ASSESSED | — |
| FR-COM-01 | 6 | Platform shall render Arabic RTL and English LTR on core channels. | NOT_ASSESSED | — |
| FR-COM-02 | 6 | Platform shall provide user-visible loading, empty, error and offline-safe states. | NOT_ASSESSED | — |
| FR-COM-03 | 6 | Fan/volunteer shall subscribe to optional push alerts and edit preferences. | NOT_ASSESSED | — |
| FR-COM-04 | 6 | Platform shall display policy and partner disclaimers clearly. | NOT_ASSESSED | — |
| FR-COM-05 | 6 | Support requests shall have ticket status, priority, assignment and history. | NOT_ASSESSED | — |
| FR-COM-06 | 6 | Email/SMS/push templates shall support localization and retries. | NOT_ASSESSED | — |
| FR-FAN-01 | 4 | Each registered fan shall have one non-governmental digital fan passport. | NOT_ASSESSED | — |
| FR-FAN-02 | 4 | Passport shall list basic achievements and points balance from immutable transaction ledger. | NOT_ASSESSED | — |
| FR-FAN-03 | 4 | Admin shall configure at least one server-verifiable challenge and its reward value. | NOT_ASSESSED | — |
| FR-FAN-04 | 4 | Completion API shall prevent duplicate grants via unique idempotency rule. | NOT_ASSESSED | — |
| FR-FAN-05 | 4 | Fan shall see earned points and chronological ledger entries. | NOT_ASSESSED | — |
| FR-FAN-06 | 4 | System may provide coupon redemption with authorized partner inventory. | NOT_ASSESSED | — |
| FR-FAN-07 | 4 | Passport shall integrate externally verified visits/tickets when authorized. | NOT_ASSESSED | — |
| FR-FAN-08 | 4 | System shall support points expiry, reversals, reward stock and partner settlement. | NOT_ASSESSED | — |
| FR-IAM-01 | 3 | Web uses Authorization Code + PKCE. Flutter uses a restricted first-party custom grant on the same OpenIddict issuer and shared Identity account. | FOUNDATION_ONLY | Shared issuance implemented and 111 local integration/regression tests passed with zero skips. Production configuration, complete release acceptance, legacy issuer cutover and device verification remain open. [Historical amendment](FanVerse_SRS_FR-IAM-01_amendment.pdf) · [Successor wording](../../specs/007-mobile-openiddict/spec.md#dec-04-and-fr-iam-01-amendment) · [Verification](../../specs/007-mobile-openiddict/verification.md) |
| FR-IAM-02 | 3 | User shall select role/fan interests, preferred team and interface language. | FOUNDATION_ONLY | Locale persists across access tokens. Preferred team, fan interests, and onboarding selection remain open. [Profile verification](../../specs/002-user-profile/verification.md) |
| FR-IAM-03 | 3 | Platform shall enforce RBAC and organization scope on the server for every protected operation. | FOUNDATION_ONLY | Profile ownership verified and role identifiers defined. Tenant enforcement and cross-tenant tests remain open. [Authorization specification](../../specs/003-role-authorization/spec.md) |
| FR-IAM-04 | 3 | User shall be able to view and update permitted profile fields. | PENDING | The Sprint 01 fields, HTTP validation, and owner isolation passed on isolated PostgreSQL. Sprint acceptance remains pending. [Profile verification](../../specs/002-user-profile/verification.md) |
| FR-IAM-05 | 3 | System shall record policy/marketing consent separately with timestamp and version. | PENDING | Not implemented; next: policy decision, consent tests |
| FR-IAM-06 | 3 | System shall support support-assisted or self-service deletion/export workflow according to | PENDING | Not implemented; next: approved policy and demonstrable request handling |
| FR-IAM-07 | 3 | Organization administrator shall invite, suspend and revoke team members. | NOT_ASSESSED | — |
| FR-IAM-08 | 3 | Support multiple identity providers and MFA for privileged accounts. | NOT_ASSESSED | — |
| FR-ORG-01 | 6 | Platform admin shall set up one pilot organization with designated staff roles. | NOT_ASSESSED | — |
| FR-ORG-02 | 6 | Organizer shall use dashboard to manage events, venues and associated content. | NOT_ASSESSED | — |
| FR-ORG-03 | 6 | Organizer shall view volunteer applications and assignments in bounded permissions. | NOT_ASSESSED | — |
| FR-ORG-04 | 6 | Admin shall approve tourism offers and sponsored placements. | NOT_ASSESSED | — |
| FR-ORG-05 | 6 | Dashboard shall show aggregate basic activity counts and data freshness. | NOT_ASSESSED | — |
| FR-ORG-06 | 6 | Admin actions shall be captured in immutable audit trail with actor/time/object/change. | NOT_ASSESSED | — |
| FR-ORG-07 | 6 | Multi-tenant organization self-onboarding shall support plans, quotas and billing. | NOT_ASSESSED | — |
| FR-ORG-08 | 6 | Operational dashboards may show attendance/occupancy where verified data exist. | NOT_ASSESSED | — |
| FR-SOC-01 | 7 | Fans may create/join groups according to moderation policy. | NOT_ASSESSED | — |
| FR-SOC-02 | 7 | Fans may post approved photos, plan trips and share events. | NOT_ASSESSED | — |
| FR-SOC-03 | 7 | Users shall report abuse; moderators shall triage, hide and appeal. | NOT_ASSESSED | — |
| FR-SOC-04 | 7 | Private messaging shall have opt-outs, blocking and child-safety controls. | NOT_ASSESSED | — |
| FR-SPORT-01 | 3 | System shall display competitions, seasons and participating teams from an authorized data | NOT_ASSESSED | — |
| FR-SPORT-02 | 3 | System shall show match fixtures filtered by date and preferred team. | NOT_ASSESSED | — |
| FR-SPORT-03 | 3 | Match detail shall include teams, kickoff, status and venue if available. | NOT_ASSESSED | — |
| FR-SPORT-04 | 3 | Venue detail shall show city, address/location and external map link. | NOT_ASSESSED | — |
| FR-SPORT-05 | 3 | Authorized organizers shall create/edit/publish owned events. | NOT_ASSESSED | — |
| FR-SPORT-06 | 4 | Event lists shall filter by city/date/type and show published details. | NOT_ASSESSED | — |
| FR-SPORT-07 | 4 | Source freshness and correction metadata shall accompany imported content. | NOT_ASSESSED | — |
| FR-SPORT-08 | 4 | Live scores and richer statistics shall use licensed provider updates. | NOT_ASSESSED | — |
| FR-SPORT-09 | 4 | Support additional tournament types and sports without code-specific IDs. | NOT_ASSESSED | — |
| FR-TRAVEL-01 | 4 | Fan shall browse destination guides and categorized accommodation, transport and tours | NOT_ASSESSED | — |
| FR-TRAVEL-02 | 4 | Fan shall filter offers by city, category and availability period if data exist. | NOT_ASSESSED | — |
| FR-TRAVEL-03 | 4 | Offer detail shall disclose provider, conditions, expiry and external booking responsibility. | NOT_ASSESSED | — |
| FR-TRAVEL-04 | 4 | Approved booking action shall redirect only to allowlisted partner destinations. | NOT_ASSESSED | — |
| FR-TRAVEL-05 | 4 | Referral clicks shall be logged with campaign/offer ID and consent-aware attribution. | NOT_ASSESSED | — |
| FR-TRAVEL-06 | 5 | Admin shall manage partner offer draft, approval, publishing and expiry. | NOT_ASSESSED | — |
| FR-TRAVEL-07 | 5 | Partner conversion callbacks may reconcile confirmed bookings if supported by contract. | NOT_ASSESSED | — |
| FR-TRAVEL-08 | 5 | Platform shall support live price/room search through contracted APIs. | NOT_ASSESSED | — |
| FR-TRAVEL-09 | 5 | In-app reservation state shall reconcile booking changes, cancellations and refunds. | NOT_ASSESSED | — |
| FR-TRAVEL-10 | 5 | Transport, guided tours, family programs and VIP itineraries shall have partner-specific | NOT_ASSESSED | — |
| FR-VOL-01 | 5 | Fan may apply to an open volunteer role with necessary fields and eligibility disclosures. | NOT_ASSESSED | — |
| FR-VOL-02 | 5 | Organizer shall review, approve or reject applications for own organization. | NOT_ASSESSED | — |
| FR-VOL-03 | 5 | Organizer shall create volunteer shifts and assign approved volunteers. | NOT_ASSESSED | — |
| FR-VOL-04 | 6 | Volunteer shall view shifts, status and organizer instructions. | NOT_ASSESSED | — |
| FR-VOL-05 | 6 | Volunteer attendance may be checked in via controlled QR/organizer confirmation. | NOT_ASSESSED | — |
| FR-VOL-06 | 6 | Organizer shall score participation and issue verified certificates. | NOT_ASSESSED | — |
| FR-VOL-07 | 6 | Support conflict checks, capacity quotas, waitlists and reminders. | NOT_ASSESSED | — |

## Nonfunctional requirements (NFR) — 20 IDs
| ID | PDF page | Search hint (check source) | Evidence status | Evidence / owner |
|---|---:|---|---|---|
| NFR-01 | 7 | Availability: Target 99.5% monthly for public MVP API once defined hosting SLA is funded. | NOT_ASSESSED | — |
| NFR-02 | 7 | Latency: Target p95 <500ms for own API cached reads at a documented test load; vendor calls measured | NOT_ASSESSED | — |
| NFR-03 | 8 | Security: TLS in transit; secrets manager; dependency scanning; OWASP ASVS based verification. | PENDING | Development-only HTTP localhost; next: release security controls and evidence |
| NFR-04 | 8 | Authorization: Deny by default; role and tenant scope on server; no reliance on hidden Flutter widgets. | PENDING | Not implemented; next: negative tests |
| NFR-05 | 8 | Privacy: Data minimization, notice, consent/version, retention, deletion/export processes, appropriate | NOT_ASSESSED | — |
| NFR-06 | 8 | Localization: Arabic/English, RTL/LTR, date/currency, time zones, long text and fallback fonts. | NOT_ASSESSED | — |
| NFR-07 | 8 | Accessibility: WCAG 2.2 AA as a product target for core paths; screen reader and focus testing. | NOT_ASSESSED | — |
| NFR-08 | 8 | Recovery: Daily backups minimum, documented RPO/RTO to be agreed; staging restoration drill before | PENDING | Open; next: agreed objectives, restore evidence |
| NFR-09 | 8 | Auditability: Tamper-evident admin and money/points changes with actor and timestamp. | NOT_ASSESSED | — |
| NFR-10 | 8 | Observability: Request IDs, error logs without raw PII, traces/metrics, crash reporting, alert threshold. | PENDING | Open; next: instrumentation and alert tests |
| NFR-11 | 8 | Performance testing: Capacity baseline at documented concurrent users, representative devices/network. | NOT_ASSESSED | — |
| NFR-12 | 8 | Maintainability: Modular monolith, API-first, migration discipline, lint, code reviews and automated CI. | FOUNDATION_ONLY | Solution and CI configuration exist; no hosted CI run or feature-level test coverage verified. See BASELINE.md. |
| NFR-13 | 8 | Compatibility: Current supported Android/iOS target decided before implementation; responsive | NOT_ASSESSED | — |
| NFR-14 | 8 | Resilience: Timeout/retry/backoff on provider calls, stale-data labels and graceful degradation. | NOT_ASSESSED | — |
| NFR-15 | 8 | Disaster response: Runbook for vendor outage, security incident, restore and on-call escalation. | NOT_ASSESSED | — |
| NFR-16 | 8 | Release controls: Separate dev/staging/prod; protected branches; migration rollback analysis; feature | PENDING | Open; next: environments, approvals, rollback plan |
| NFR-17 | 8 | Content provenance: Sports data, travel offers, ad creatives and partner rights logged and time-bounded. | NOT_ASSESSED | — |
| NFR-18 | 8 | Fraud defense: Unique keys/rate limits/server checks for reward grants and ad/click analytics. | NOT_ASSESSED | — |
| NFR-19 | 8 | Scalability: Load test around event traffic; queues/cache introduced only for proven workload. | NOT_ASSESSED | — |
| NFR-20 | 8 | Support: Help/contact and incident triage channels available at commercial beta; policy owner named. | NOT_ASSESSED | — |

## Business requirements (BR) — 18 IDs
| ID | PDF page | Search hint (check source) | Evidence status | Evidence / owner |
|---|---:|---|---|---|
| BR-01 | 2 | Market validation: Document fan and B2B pain points and willingness to pilot. | NOT_ASSESSED | — |
| BR-02 | 2 | B2B2C commercial model: Fan use grows organizer, sponsor and partner demand. | NOT_ASSESSED | — |
| BR-03 | 2 | Tourism monetization: Track attributable outbound referrals under partner contracts. | NOT_ASSESSED | — |
| BR-04 | 2 | Advertising monetization: Sell/manage approved sponsorship placements and measure eligible | NOT_ASSESSED | — |
| BR-05 | 2 | Organizer operations: Reduce organizer content/volunteer coordination effort. | NOT_ASSESSED | — |
| BR-06 | 2 | Fan retention: Encourage repeat use through trusted content, passport and challenges. | NOT_ASSESSED | — |
| BR-07 | 2 | Data/content rights: Publish only licensed or owned sports, travel, ad and branding assets. | NOT_ASSESSED | — |
| BR-08 | 2 | Volunteer coordination: Enable recruitment, assignments and attendance verification. | NOT_ASSESSED | — |
| BR-09 | 2 | Enterprise sales: Support tenant-specific access and future SaaS subscription contracts. | NOT_ASSESSED | — |
| BR-10 | 2 | Tourism & ticket partners: Keep referrals distinct from reservation/ticket fulfillment liability. | NOT_ASSESSED | — |
| BR-11 | 2 | Compliance: Adhere to applicable privacy, advertising, travel and payment rules. | NOT_ASSESSED | — |
| BR-12 | 2 | Analytics: Define event taxonomy, consent, KPI semantics and attribution. | NOT_ASSESSED | — |
| BR-13 | 2 | Multiple sports/events: Not hardcode AFC tournament; support other competitions and events. | NOT_ASSESSED | — |
| BR-14 | 2 | Investability: Track usage, trials, costs, retention, commercial evidence and contracts. | NOT_ASSESSED | — |
| BR-15 | 2 | Reliability: Operate during spikes around events with recoverability and customer support. | NOT_ASSESSED | — |
| BR-16 | 2 | Localization: Start Arabic/English; plan additional languages based on demand. | NOT_ASSESSED | — |
| BR-17 | 3 | User safety: Moderation and abuse reporting in social/volunteer flows. | NOT_ASSESSED | — |
| BR-18 | 3 | Transparent commerce: Disclose external provider, sponsored nature, and actual booking status. | NOT_ASSESSED | — |

## Security negative-test scenarios (SEC) — 10 IDs
| ID | PDF page | Search hint (check source) | Evidence status | Evidence / owner |
|---|---:|---|---|---|
| SEC-01 | 18 | Organizer A requests Organizer B 403/404; no private metadata | PENDING | Not implemented; next: automated negative tests |
| SEC-02 | 18 | Sponsor X fetches Sponsor Y 403/404; no cross-sponsor counts | NOT_ASSESSED | — |
| SEC-03 | 18 | Member forges organizationId in Server ignores/rejects; membership | NOT_ASSESSED | — |
| SEC-04 | 18 | Unauthenticated user tries to credit 401 and zero ledger entries | NOT_ASSESSED | — |
| SEC-05 | 18 | Replay same challenge request Single committed credit | NOT_ASSESSED | — |
| SEC-06 | 18 | Referral target changed to Reject and audit suspicious target | NOT_ASSESSED | — |
| SEC-07 | 18 | Ad event sent in bulk from bot Bounded accepted records and | NOT_ASSESSED | — |
| SEC-08 | 18 | Unapproved ad asset requested by Never returned | NOT_ASSESSED | — |
| SEC-09 | 18 | Revoked admin token attempts Request denied according to | PENDING | Not implemented; next: automated tests and threat review |
| SEC-10 | 18 | PII contained in raw logs or export Scrubbed or restricted with audit | NOT_ASSESSED | — |

## Use cases (UC) — 12 IDs
| ID | PDF page | Search hint (check source) | Evidence status | Evidence / owner |
|---|---:|---|---|---|
| UC-01 | 10 | Fan registration → choose team → IAM-01; IAM-02; SPORT-02 | NOT_ASSESSED | — |
| UC-02 | 10 | Browse authorized event and map SPORT-05; SPORT-06; SPORT-04 | NOT_ASSESSED | — |
| UC-03 | 10 | Browse hotel offer → partner TRAVEL-01 through 06 | NOT_ASSESSED | — |
| UC-04 | 10 | Organizer creates event draft → ORG-02; SPORT-05; ORG-06 | NOT_ASSESSED | — |
| UC-05 | 10 | Sponsor campaign create → ADS-01 through 05 | NOT_ASSESSED | — |
| UC-06 | 10 | Volunteer apply → organizer VOL-01 through 04 | NOT_ASSESSED | — |
| UC-07 | 10 | Fan completes challenge twice FAN-03 through 05 | NOT_ASSESSED | — |
| UC-08 | 10 | Unauthorized cross-org API call IAM-03; ORG-03 | NOT_ASSESSED | — |
| UC-09 | 10 | Ad pause removes creative ADS-05 | NOT_ASSESSED | — |
| UC-10 | 10 | External partner unavailable TRAVEL-03; NFR-14 | NOT_ASSESSED | — |
| UC-11 | 10 | Privacy marketing opt-out keeps IAM-05; NFR-05 | NOT_ASSESSED | — |
| UC-12 | 10 | Release restore/rollback drill NFR-08; NFR-16 | NOT_ASSESSED | — |

## Acceptance / UAT scenarios (UAT) — 6 IDs
| ID | PDF page | Search hint (check source) | Evidence status | Evidence / owner |
|---|---:|---|---|---|
| UAT-01 | 19 | — Fan discovers event | NOT_ASSESSED | — |
| UAT-02 | 19 | — Commercial travel loop | NOT_ASSESSED | — |
| UAT-03 | 19 | — Sponsor loop | NOT_ASSESSED | — |
| UAT-04 | 19 | — Volunteers | NOT_ASSESSED | — |
| UAT-05 | 19 | — Loyalty | NOT_ASSESSED | — |
| UAT-06 | 19 | — Failure modes | NOT_ASSESSED | — |

## Open decisions (DEC) — 10 IDs
| ID | PDF page | Search hint (check source) | Evidence status | Evidence / owner |
|---|---:|---|---|---|
| DEC-01 | 20 | Exact booking partner Business manager | OPEN | Approval/decision record required |
| DEC-02 | 20 | Rights/license and refresh Business manager | OPEN | Approval/decision record required |
| DEC-03 | 20 | Express + TypeScript Tech lead + Backend | OPEN | Approval/decision record required |
| DEC-04 | 20 | OIDC provider, tenant Tech lead | OPEN | The Tech Lead direction selects one OpenIddict issuer and a first-party mobile extension-grant exception; the backend implementation has passed local verification. Production issuer operations, release acceptance, tenant roles and invites remain open. [Decision](../architecture/DECISIONS.md#adr-007--unified-openiddict-issuance-for-flutter) |
| DEC-05 | 20 | How advertising Product + Sponsor owner | OPEN | Approval/decision record required |
| DEC-06 | 20 | Pilot Business manager | OPEN | Approval/decision record required |
| DEC-07 | 20 | Data hosting region, Business manager + legal | OPEN | Approval/decision record required |
| DEC-08 | 20 | Exact tested Android/iOS Mobile lead | OPEN | Approval/decision record required |
| DEC-09 | 20 | Campaign and offer approval owners and escalation | OPEN | Approval/decision record required |
| DEC-10 | 21 | Minimum business metrics and reporting definitions (RTL/mixed-direction extraction) | OPEN | Approval/decision record required |
