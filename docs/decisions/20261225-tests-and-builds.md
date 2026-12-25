# Tests and builds

Source: fewer writes to the SSD when the app is built and tested. Only the owner's decisions are here.

## 1. Where do the tests keep their made-up data?

**Decision:** in memory wherever possible (the owner, 2026-12-25).

**Alternatives**
- **In memory wherever possible (chosen):** fewer writes and faster tests. The few tests that are about the file itself keep a file that does not wait for the disk.
- A file that does not wait for the disk, for all tests: one small change, but still files.
- Leave it as it was.

**Why:** spares the SSD. **Undo:** easy.

## 2. Which graphics files does a build copy?

**Decision:** only those for the system that builds, which is Windows on the owner's PC (the owner, 2026-12-25).

**Alternatives**
- **Only Windows (chosen):** about 1.3 GB less per fresh build. The automated build on Linux keeps its own.
- All systems, as the downloaded parts do by default.

**Why:** spares the SSD; the app runs on Windows only. **Undo:** easy, one build rule.
