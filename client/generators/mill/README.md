# The quay mill

Start with `python3 tools/content.py bake millrace` after changing the inlet
or town. Then run `python3 tools/content.py bake mill`. One release supplies
both the authority and the standalone client.

- [Millrace](../../../wire/generators/millrace/compile.rs) samples the
  swept width on the bed, leaves 45 mm working clearance and solves entry
  and exit against the sloping water surface. Its small record supplies
  the shaft height, wheel dimensions and contact clock to physics, view
  and sound. The building and door belong to the settlement.
- [Mill](compile.rs) fits the stone feet on each surveyed bank. Reuse the
  same oak stock, bronze and copper hardware wherever dimensions agree.
  Damaged clearance, disconnected water, differing stock or an oversized
  result must fail the bake. Fix the survey or stock rule.
- `cargo test --locked -p wire port::current` checks both audible contacts
  to 2 mm on each installed reach. `cargo test --locked -p physics voyage`
  covers cargo drift, replay and dry bridge decks. Compare the mill from
  both banks at walking speed with audio. Watch a paddle enter, shed
  water and leave, then trace the turning shaft to the house.

[Free-stream water wheel experiments and modelling](https://www.sciencedirect.com/science/article/pii/S0360544218319844)
informed the use of immersion and relative blade speed. The 18% radius
immersion target and 64% tip-speed ratio are art-directed approximations.
This model assumes constant load. The axle collider is stationary and the
wheel clearance is a solid envelope. The mill does not simulate individual
paddle impacts, transient backwater or changing grinding torque.
