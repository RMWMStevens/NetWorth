# Wiki from the docs

Source: the owner's request of 2026-12-23 to couple the wiki to the docs. Only the owner's decisions are here.

## 1. Does the wiki hold pages written by hand?

**Decision:** no, the wiki is generated from the README and the docs and follows them on each push to `main` that changes them (the owner, 2026-12-23).

**Alternatives:**
- **Generated from the docs (chosen):** the docs are the one text; on the next run a hand edit in the wiki is overwritten and a page added there is deleted.
- Pages written by hand: the wiki can say more than the docs, but the two drift apart and the work is done twice.

**Why:** "I do want the wiki to be coupled on the docs" and "i don't think it makes sense to do the work twice". **Undo:** easy, stop the workflow; the wiki keeps its last generated pages.
