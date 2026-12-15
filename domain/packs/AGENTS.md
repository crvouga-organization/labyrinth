One pack directory per change. See brook/clay for a fixture discovered by
the build script. Use a namespaced lowercase ID. The key after id is a capability
from Kind in domain/src/lib.rs. Use explicit SI units. Include pack.json alone
in a unit test via crate::Rules::read. No references to branches in progress.
Never teach the mechanism about the identity of a load. Test using ordinary
mass, a generic fruit or the isolated bounds of the gadget.
Run cargo test --locked -p domain with the directory basename as filter.

Give an alternative to an installed capability a unique ID and set
`"variant": true`. The default world stays unchanged. Test the selected definition via
`Rules::select(&rows, Some("namespace.name"))`. Keep validation rules and
new kinds in the domain owner’s task. Do not change a sibling’s pack to
make yours take priority.

- `cargo xtask sim 7 fruit namespace.name` runs the fruit route with your
  variant. Use `barrel` for the weight route.
- `cargo xtask replay 7` reselects the recorded ID and checks each tick.
  Run it before another sim replaces the trace for this seed. Rerun sim
  after changing the pack to establish a new trace.
- `cargo xtask preview 7 namespace.name` starts an interactive, unsaved
  expedition with the selected variant. Escape exits. Without a variant,
  preview still captures the entry and exits.
