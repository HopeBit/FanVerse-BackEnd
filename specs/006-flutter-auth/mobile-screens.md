# Mobile authentication screen review

**Source** The mobile sign-in, sign-up and three password-recovery screenshots shared in the FanVerse conversation. This is the proposed interaction contract for Step 1. [Implementation plan](plan.md#ordered-delivery)

## Screen mapping

| Reference screen | Proposed Flutter behavior | Acceptance on Android and iOS |
| --- | --- | --- |
| **Sign in** | Use native Flutter email and password fields, a visibility toggle and a forgot-password action. Submit sign-in directly to the approved FanVerse endpoint. | Valid credentials reach the same protected profile as web. Invalid credentials show a generic error. Cancelling or interrupting sign-in leaves the app in a coherent signed-out state. |
| **Sign up** | Split the pictured single form into Flutter email entry, check-email confirmation and password selection after verification. The last form keeps password and confirmation inputs. After account creation, prompt the user to sign in. | Submitting email alone leaves the account uncreated. A valid link opens the password form with the intended email bound by the server. Expired, altered and duplicate proofs leave existing accounts unchanged. |
| **Forgot password** | Put email entry in the first screen. Display the same check-email confirmation for every well-formed request accepted by the service. The existing recovery service sends links to eligible accounts with confirmed email. | Confirm that eligible and unknown addresses show the same confirmation, including when the provider is slow. Provide a usable retry path for throttling and temporary service errors. |
| **Recovery OTP** | Adapt the pictured four-digit code screen to a check-email screen with a resend action. The email link opens the password screen and expires after 30 minutes. A numeric OTP and SMS would require a separate contract and review. | Follow a valid link on a running or cold-started app. Check expired, invalid and wrong-purpose links, links opened on another device, and the agreed fallback when the app is absent. |
| **Choose a new password** | Keep password and confirmation. Show requirements matching the server's approved password policy. Completion shows a success state and returns the user to sign-in. | A mismatched password stays on the form. A successful reset rejects the old password and old sessions across the approved web and mobile channels. Opening the link by itself leaves existing credentials valid. |
| **Sign out** | Add an in-app confirmation for the current device. This control is proposed for the session flow. The supplied mobile screenshots cover sign-in, sign-up and recovery. | Cancel leaves the app signed in. On server-confirmed logout, the current device loses access and another device retains its session. Offline logout states that server revocation is unconfirmed. |

## Product details to resolve

- **Full name.** The sign-up screenshot has a full-name field. The current profile supports `displayName`, an editable display value. If Product confirms that the screenshot means display name, collect it after sign-in through `PATCH /v1/me`. A required legal or official name needs its own field and contract. Preferred team and fan interests remain deferred.
- **Terms and privacy.** The sign-up screenshot includes a terms/privacy checkbox. The current registration path has no consent persistence. Confirm the required policy screen, the versioned consent record and its timestamp under `FR-IAM-05` before treating that checkbox as a completed signup obligation. Keep marketing consent separate. [SRS traceability](../../docs/requirements/TRACEABILITY.md)
- **Password hints.** The recovery artwork includes a minimum length and a rule about previous passwords. The current recovery contract delegates password validation to ASP.NET Core Identity. Confirm the approved server policy before putting those rules in Flutter copy. [Recovery specification](../005-account-recovery/spec.md)
- **Guest and social buttons.** The sign-in screenshots show guest, Google and Apple entry points. Guest mode uses only approved public app features and gets no authenticated account session. Provider sign-in is a separate integration. Keep protected profile requests subject to the existing authorization rules.

## Step 1 acceptance

The proposed sequence covers all email-auth screens in the supplied designs. Keep email links for registration and recovery and use verified app links to open the Flutter form. Use the [sign-in handoff](login-profile-handoff.md) for the first mobile integration after approval of session issuance and validation.
