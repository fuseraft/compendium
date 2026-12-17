## Summary

<!-- What does this PR do and why? One short paragraph is enough for most changes. -->

## Related issues

<!-- Closes #, Fixes #, or "No related issue" -->

## Testing

- [ ] Added or updated unit tests
- [ ] All tests pass locally (`./build.sh --target=Test`)
- [ ] Tried it end to end (CLI, Web UI or API)
- [ ] Docs updated where relevant (`docs/src/content/docs/`)

## Invariants

<!-- For changes to the agent, its tools, or how concepts are written — confirm these hold. -->

- [ ] Agent writes are still saved as `status: draft`, attributed to the agent, and logged in `log.md`
- [ ] The agent's file tools still read only inside the bundle and the directories opened to them
- [ ] Concept files still conform to OKF (readable without Compendium)

<!-- Not applicable to most PRs — remove the section if so. -->
