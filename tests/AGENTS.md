# FanVerse test-specific instructions

Apply root `AGENTS.md` first. These rules add test detail only for `tests/`.
- Under a test project, group feature tests in `Features/<Feature>/` using the production feature name. Put reusable test-host infrastructure in `Fixtures/` and shared schema checks in `Persistence/`.
- Write meaningful tests that assert externally observable behavior. The current Identity model/migration metadata test does not exercise HTTP or PostgreSQL behavior.
- Name test cases for the condition and expected result. Keep test cases independent, deterministic, and safe to rerun.
- Cover happy path, invalid input, missing/invalid authentication, forbidden role/tenant/owner access, edge cases and regressions where relevant.
- Assert status codes and response bodies for API tests. Authentication/authorization tests must prove both allowed and denied cases and no cross-tenant data exposure.
- Do not call a mocked persistence test a real PostgreSQL integration test. Real DB tests need an isolated test database and explicit setup/cleanup; never use local development or production data.
- Tests requiring unavailable Docker/Postgres/credentials should be reported as NOT RUN. Do not silently skip them or claim CI verifies them.
- Never weaken or delete a failing test simply to get green CI; report real causes and fixes.
