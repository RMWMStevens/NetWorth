# Repository and CI

Source: the first design of the app. Only the owner's decisions are here.

## 1. What does CI run when the repository may become public?

**Decision:** two profiles, picked by whether the repository is public, with a repository variable that overrides the pick: fast (build, no tests) and full (build and tests) (the owner, 2026-12-22).

**Alternatives:** not recorded.

**Why:** the repository may become public, and nothing personal goes into code, docs, tests or pull request text. **Undo:** easy, one workflow file.

## 2. How hard must it be to commit a data file?

**Decision:** close to impossible, and the guard is built before the bank import (the owner, 2026-12-22).

**Alternatives:** not recorded.

**Why:** the repository will be public, the data is very sensitive, and a pushed file cannot be taken back. **Undo:** easy, the hooks and the list of allowed files can be changed.

## 3. May made-up test CSVs be committed for the import tests?

**Decision:** yes. One made-up CSV per bank format lives in `tests/NetWorth.Tests/TestData/`, allowed by its exact name in `.gitignore`, one line per file. Any other CSV is still refused, also in that folder. The named files skip the data-row rule of the hooks; the IBAN rule still applies to them, so their accounts have wrong check digits and start with `NL00` (the owner, 2026-12-22).

**Alternatives:**
- **Made-up CSVs in the repository, as chosen.**
- Test data made by code only, no CSV committed: the rule until this decision.

**Why:** not recorded. **Undo:** easy, the lines in `.gitignore` and the exemption in the hook come out.
