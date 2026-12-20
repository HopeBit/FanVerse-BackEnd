# FanVerse Domain instructions

Apply root `AGENTS.md` first.

- Put business entities, value objects, and their rules in `Features/<Feature>/`. Give each state change a named operation that protects the corresponding business invariant.
- Use an aggregate root when related state has to change together to preserve an invariant. Model the root as the entry point for changes to the aggregate and keep its children within that boundary. Keep aggregate boundaries as small as their rules allow.
- Keep framework models, persistence mappings, and HTTP DTOs in their owning projects. Simple features can use plain Application models until there is domain behavior to model.
