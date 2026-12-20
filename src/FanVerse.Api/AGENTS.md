# FanVerse API instructions

Apply root `AGENTS.md` first.

- Put each feature's HTTP endpoints, transport contracts, and framework-specific policies in `Features/<Feature>/`. Keep a feature's Razor templates in its `Views/` folder and return them with explicit application-relative `.cshtml` paths. Verify rendered routes through their normal MVC entry points.
- Keep HTTP validation, response mapping, and dependency registration in API. Delegate use-case orchestration and business rules to the appropriate project.
- Keep `Program.cs`, project configuration, `OpenApi/`, and `Versioning/` at the project boundary. Route and response contracts follow `docs/conventions/CODE.md`.
