# FanVerse Application instructions

Apply root `AGENTS.md` first.

- Use `Features/<Feature>/` for use cases and their input/output models, validation rules, and interfaces needed by those use cases. Let the feature own the contracts it consumes.
- Coordinate business operations and call the relevant Domain behavior when it exists. Keep ASP.NET Core, EF Core, persistence implementation, and transport concerns in their owning projects.
