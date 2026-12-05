# Repository guidance

Before changing Scryer behavior or architecture, read
[`docs/invariants.md`](docs/invariants.md) and the relevant sections of
[`docs/manual.md`](docs/manual.md). Read
[`docs/backlog.md`](docs/backlog.md) before choosing or planning work.

- Update `docs/invariants.md` when invariants, associated tests or their
  verification status change. Trace each invariant to actual named tests, or
  explicitly mark it untested; do not treat model quality as proven by mocks.
- Update `docs/manual.md` when implemented commands, options, states,
  transitions or operational limitations change.
- Update `docs/backlog.md` when priorities or dependencies change, and at each
  checkpoint or commit boundary. `Previous` describes the latest existing
  commit, not an uncreated commit.
- The four documents in `docs/design_spec/` are draft product specifications.
  Resolve conflicts with the maintained operational documents explicitly.
  Other documentation is transitory unless the user directs otherwise.
- Do not modify setting canon or unrelated work without authorization.
