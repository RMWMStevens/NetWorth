# Household

Source: the first design of the app, the build of the Shared account screen, and the look and feel of the app. Only the owner's decisions are here.

## 1. What does the household see of a second person's account?

**Decision:** everything, by default (the owner, 2026-12-22).

**Alternatives**
- **Everything (chosen):** all fields of each payment are saved.
- Amounts and categories (advised): payee and description are not saved.
- Only the balance per month: no payment is saved.

The second person can pick another level per account. **Why:** not recorded. **Undo:** easy per account; older backups keep the details.

## 2. How does a second person take part?

**Decision:** their files are imported on the owner's PC (the owner, 2026-12-22).

**Alternatives**
- **On the owner's PC (chosen):** they bring their file to that PC.
- The app on their own PC from the start: they send only what they share.

**Why:** the household view is useful sooner. **Undo:** easy, the app on their own PC can come later.

## 3. How is the joint account split?

**Decision:** the app shows both ways, half each and by income (the owner, 2026-12-22).

**Alternatives**
- **Both ways (chosen).**
- Half each only.
- By income only.

**Why:** not recorded. **Undo:** easy.

## 4. How does the app know who paid into the joint account?

**Decision:** say whose each own account without a bank file is (the owner, 2026-12-25).

**Alternatives**
- **Say whose IBAN it is (chosen):** each own IBAN on the Household screen gets "Me", "Partner" or "Both". Other money in shows as its own line, "From others".
- Only imported accounts count.
- Assign payers on the Shared account screen.

**Why:** it works before the second person's files are imported. **Undo:** easy; the database keeps one column that is then not used.

## 5. Which income splits the costs "by income"?

**Decision:** all income (the owner, 2026-12-25): what the Spending screen counts as income on each person's own accounts, so also holiday pay, bonuses, and money in without a category.

**Alternatives**
- **All income (chosen).** Both people are measured over the same months. A person without payments in the app shows a dash, with the reason.
- Only the salary that is found.
- Type the income by hand.

**Why:** not recorded. **Undo:** easy.

## 6. Does one of the two splits count as the agreed one?

**Decision:** no, both stand side by side and nothing is stored (the owner, 2026-12-25).

**Alternatives**
- **Leave it out (chosen).**
- Store the agreed split, picked on the screen.

**Why:** not recorded. **Undo:** easy.

## 7. What if the app cannot tell whose file it is?

**Decision:** you must choose: nothing is filled in, the app shows the name it found and Import waits, once per new account (the owner, 2026-12-25).

**Alternatives**
- **You must choose (chosen).**
- Start at Me with a warning.
- Also type names once under Household.

**Why:** a partner's file never lands with the wrong person without a choice. **Undo:** easy.

## 8. Do file names matter?

**Decision:** no: the app works out whose file it is, and nobody renames a download (the owner, 2026-12-25).

**Alternatives**
- **File names decide nothing (chosen).**
- Not recorded.

**Why:** not recorded. **Undo:** easy.

## 9. Where does the period "All" start for the household?

**Decision:** at the date from which both people have payments, counting own accounts only (the owner, 2026-12-25).

**Alternatives**
- **Both people, own accounts (chosen).**
- A payment on the joint account counts for both: longer, but the first years miss the partner's own account.

**Why:** else the total jumps when the partner's account starts. **Undo:** easy.

## 10. And while only one person has payments?

**Decision:** "All" starts at that person's first payment (the owner, 2026-12-25).

**Alternatives**
- **From that person's first payment (chosen).**
- At most 24 months until both have payments.

**Why:** not recorded. **Undo:** easy.
