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

## 3. How do table columns cope with a wider font?

**Decision:** the columns that broke size themselves to their content (the owner, 2026-12-25).

**Alternatives**
- **Content-sized columns (chosen):** the columns that broke in the Spending and Transactions tables size to their text, so they fit any font. Those columns shift a little on the two screens. CI stays on Ubuntu, as `20261222-repository-and-ci.md` records.
- The CI build on Windows: no change to the app, and CI runs where the app runs, with its own font. The Linux build that the notes record goes away, and the tests stay tuned to one font.
- One font inside the app: every platform draws the same font, so CI and Windows match. But the font on Windows changes from Segoe UI, away from the approved mockups, and every tuned width needs re-tuning.

**Why:** CI runs on Ubuntu, whose default font (DejaVu Sans) is wider than the Windows font (Segoe UI); two look tests failed there because some columns were tuned to Segoe UI exactly. **Undo:** easy, fixed column widths come back.
