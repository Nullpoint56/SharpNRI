# patches/

Empty on master: every package is built from the pinned NRI tag, unmodified (`AGENTS.md`: Rules). The `next` branch
keeps real bug fixes and features NRI's main lacks here, each a `git diff` of `nri/` against the commit
`next` pins, with a prose header, numbered in application order. The build and the generator apply
whatever is here, in name order, and skip a patch already applied.
