# BE-03 pilot API contracts

**Status** Proposed for review. The route names, response fields, and operation boundaries below are candidates for the features that will own these resources. The existing profile and authentication endpoints provide the account identity and credential validation. [Authorization specification](spec.md) · [Implementation plan](plan.md) · [BE-03 Validate RBAC & Organization Isolation](https://app.clickup.com/t/z8rctey0xg)

## Shared request and response rules

- Accept the pilot's OpenIddict web bearer and resolve the active account ID from its verified subject. Apply the operation permission and look up current grants on the server. A Flutter bearer on these staff routes receives `401` under the proposed channel policy.
- Treat `organizationId`, `applicationId`, and `campaignId` as GUID selectors. For organization-scoped routes, authorize the requested organization and filter by the resource's persisted owner. Use the same `404` response for an absent resource and a resource outside the caller's organization scope. Use `403` for a missing operation permission within a visible organization or a missing explicit platform permission.
- Return `400` for malformed inputs and prohibited ownership fields on write contracts. Use the versioned API's existing error conventions and omit private resource details from denials. Scope projections and aggregate queries before building the response. [HTTP and contracts](../../docs/conventions/CODE.md#http-and-contracts)

## Read an organization's volunteer application

`GET /v1/organizations/{organizationId}/volunteer-applications/{applicationId}`

- **Use case** An `OrganizerManager` with an active grant in the owning organization reviews one application. The lookup requires both the application ID and its persisted organization ID. Any later list must apply the same scope before paging, searching, or counting.
- **Success** `200` with `applicationId`, `opportunityId`, and `status`. The volunteer feature defines the status vocabulary. The proposed response limits the first slice to fields needed for the scoped lookup. Additional applicant data needs a reviewed field contract.
- **Verification** A manager in A receives A's application. Requests by that manager for B's application and for an absent application both return the same public `404` shape. An editor who can see A but lacks the review permission receives `403`. Proof covers `FR-ORG-03`, `FR-VOL-02`, `SEC-01`, and `UC-08`.

## Read an owned campaign's performance

`GET /v1/organizations/{organizationId}/campaigns/{campaignId}/metrics?from={from}&to={to}`

- **Use case** A `SponsorManager` with an active grant in the sponsor organization reads aggregates for a campaign that belongs to that organization. The query aggregates only eligible events attributed to that campaign. The reporting feature owns event eligibility and its freshness rules.
- **Input and success** Supply `from` and `to` as UTC timestamps in a half-open interval `[from, to)`, with `from` earlier than `to`. Return `200` with `campaignId`, `from`, `to`, `impressions`, and `clicks`. An authorized campaign with zero matching events returns zero counts. The payload is aggregate-only.
- **Verification** Seed known events inside and on both sides of the requested interval, plus events for a second sponsor. Assert the requested campaign's exact counts and interval boundaries. The second sponsor's campaign is concealed and its events cannot change the response. An invalid interval receives `400`. Proof covers `FR-ADS-04` and `SEC-02`. Eligible counters depend on the tracking rules in `FR-ADS-03`.

## Publish an approved campaign

`POST /v1/admin/campaigns/{campaignId}/publish`

- **Use case** This is the proposed real write for `SEC-09`. The caller needs an active web grant and explicit platform permission to publish a sponsored campaign. The campaign feature owns approval, eligible states, and scheduled delivery rules. Publication uses a persisted approved content version and the stored campaign owner.
- **Input and success** The operation takes a campaign ID in the route and rejects a request body with `400`. Return `204` on successful publication. Repeating the operation for the same already-published approved version returns `204` with one published state and one audit entry for the transition. Return `409` when the transition conflicts with campaign state or the current content version is awaiting approval. Return `404` for an absent campaign after platform permission is confirmed.
- **Atomicity and audit** Apply the approved transition and its audit entry in the same transaction. Record actor, time, campaign, approved version, and the change. When grant or permission revocation commits first, publication has no effect. Verify ordering and duplicate requests against isolated PostgreSQL.
- **Verification** Exercise an authorized admin, a revoked web grant, a removed platform permission, and an unapproved version. Expect successful publication only for the allowed case. Assert campaign and audit state in every case. `FR-ORG-04` covers approval, `FR-ORG-06` covers the audit trail, and `SEC-09` requires the revoked-credential denial. The dedicated publish route is a design proposal.

## Verification required to close the pilot

| Requirement | Automated evidence to add after approval |
| --- | --- |
| `FR-IAM-03`, `NFR-04` | Exercise the accepted credential, the wrong credential channel, an absent credential, and the wrong operation permission. Prove role grants in A have independent effects from grants in B. |
| `SEC-01`, `SEC-02` | Exercise the two proposed read operations on test organizations with known records. Compare concealed and absent responses. Assert exact visible data and aggregate counts. |
| `SEC-03` | Exercise mismatched route and resource owners on the reads. Attach the write case to a real organization-scoped mutation, such as editing an event draft. A conflicting ownership field or cross-organization child reference is denied, with zero unintended writes. |
| `SEC-09`, `FR-ORG-06` | Exercise a legitimate publish operation before and after revocation, both transaction orderings, and duplicate delivery. Verify published state and immutable audit history. |
| Profile and auth regressions | Run the existing HTTPS/PostgreSQL suite for profile ownership, sign-in, refresh, recovery, and sign-out. |

The volunteer, campaign reporting, and campaign publication contracts still need confirmed owners and resource work-item references. Before implementing, record the accepted operations, fields, actors, channel, and membership policy in the [decision and approval record](spec.md#decision-and-approval-record). Once the real operations are delivered, link tests and the CI report for the same revision.
