# Repository and CI

Source: the first design of the app, for record 3 the choice to make the repository public, and for record 4 the owner's request for test CSVs. Only the owner's decisions are here.

## 1. What does CI run when the repository may become public?

**Decision:** two profiles, picked by whether the repository is public, with a repository variable that overrides the pick: fast (build, no tests) and full (build and tests) (the owner, 2026-12-22).

**Alternatives:** not recorded.

**Why:** the repository may become public, and nothing personal goes into code, docs, tests or pull request text. **Undo:** easy, one workflow file.

## 2. How hard must it be to commit a data file?

**Decision:** close to impossible, and the guard is built before the bank import (the owner, 2026-12-22).

**Alternatives:** not recorded.

**Why:** the repository will be public, the data is very sensitive, and a pushed file cannot be taken back. **Undo:** easy, the hooks and the list of allowed files can be changed.

## 3. May others reuse the code once the repository is public?

**Decision:** no open licence. A `LICENSE` file at the root says: "Copyright (c) 2026 Roel Stevens. All rights reserved. You may view and fork this repository on GitHub. Third-party parts keep their own licences." One line in the README points to it and says code from others is not merged, and `LICENSE` sits on the allowlist of `.gitignore` (the owner, 2026-12-22).

**Alternatives:**
- No open licence, as chosen.
- An open licence such as MIT: others could reuse the code.

**Why:** the owner wants the repository public for the free GitHub Actions minutes, but no reuse of its code. **Undo:** easy, an open licence can be added later. That step cannot be undone for copies people already have.

## 4. May made-up test CSVs be committed for the import tests?

**Decision:** yes, one made-up file per bank format, each allowed by its exact name. Any other CSV is still refused. The named files may hold data rows, but never a real account number (the owner, 2026-12-22).

**Alternatives:**
- **Made-up files in the repository (chosen):** the tests read a whole file as the bank writes it; the guard no longer checks these files for data rows.
- Made by code only: the guard needs no exception, but no whole file is tested.

**Why:** not recorded. **Undo:** easy, the lines in `.gitignore` and the exemption in the hook come out.
