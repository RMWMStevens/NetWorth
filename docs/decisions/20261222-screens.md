# Screens

Source: the first design of the app, own transfers by IBAN and by hand, the forecast until the next salary, and the look and feel of the app. Only the owner's decisions are here.

## 1. Which extras does the app get?

**Decision:** house, mortgage and pension; balances on 1 January; a forecast until the next salary (the owner, 2026-12-22).

**Alternatives**
- **Those three (chosen).**
- A budget per category: not picked.

**Why:** not recorded. **Undo:** easy.

## 2. Which language is the app in?

**Decision:** Dutch and English from the start (the owner, 2026-12-22).

**Alternatives**
- **Both (chosen).**
- English first.
- Dutch only.

**Why:** not recorded. **Undo:** easy.

## 3. What does the app look like?

**Decision:** dark, with much on one screen (the owner, 2026-12-22).

**Alternatives**
- **More on one screen (chosen).**
- As drawn in the mockups.
- More graphs.

**Why:** not recorded. **Undo:** easy, the colours are in one place.

## 4. What does the list of own accounts without a bank file look like?

**Decision:** a second panel on the Household screen with a name (optional), the IBAN and the number of payments per account, with Add and Remove (the owner, 2026-12-24).

**Alternatives**
- **With the name (chosen):** as above.
- Only IBANs: the same panel without the name field.

**Why:** not recorded. **Undo:** easy.

## 5. How does the forecast know which money coming in is a salary?

**Decision:** the app finds it itself: money that comes in every month or every 4 weeks from the same payer (3 payments needed), and of several only those at least half as large as the largest (the owner, 2026-12-25).

**Alternatives**
- **Found by itself (chosen):** no settings, and a small monthly benefit is not a salary.
- Tick the payers: the app lists the regular money coming in and you tick the salaries. More screen work and a stored setting.
- Type the day: the salary day of the month under Household. Easy to follow, but kept up to date by hand.

**Why:** not recorded. **Undo:** easy.

## 6. With two salaries, how far does the forecast run?

**Decision:** to the first one expected; with one person picked, to that person's salary (the owner, 2026-12-25).

**Alternatives**
- **To the first one (chosen).**
- To the largest one: a smaller salary that comes earlier is added to the balance on its day.

**Why:** not recorded. **Undo:** easy.

## 7. Which accounts make up the expected balance?

**Decision:** those on which the app finds a salary or a fixed cost, named on the panel (the owner, 2026-12-25).

**Alternatives**
- **Those with a salary or fixed cost (chosen):** savings accounts stay out by themselves.
- Tick them: a tick per account under Household, a stored setting and a database change.
- All accounts: savings too, so the number says what there is in total, not what can be spent.

**Why:** not recorded. **Undo:** easy.

Record 22 puts the accounts the forecast counts behind an (i); only the salary line stays in sight.

## 8. Is a regular transfer out of those accounts part of the forecast?

**Decision:** yes, a transfer such as money to savings on the 10th is still to come, like a fixed cost; a move between two counted accounts changes nothing (the owner, 2026-12-25).

**Alternatives**
- **Subtract it (chosen).**
- Leave it out, as in the mockup: only fixed costs and usual spending, so the expected amount is too high by such a transfer.

**Why:** not recorded. **Undo:** easy.

## 9. Where does moved money show?

**Decision:** as drawn: one number on the Overview and a panel per platform on Spending, out and back side by side (the owner, 2026-12-25).

**Alternatives**
- **As drawn (chosen).**
- The panel on Values.
- Only the Overview number.

**Why:** not recorded. **Undo:** easy.

## 10. What is the category called?

**Decision:** "Moved" / "Verplaatst" (the owner, 2026-12-25).

**Alternatives**
- **Moved / Verplaatst (chosen).**
- Moved out / Weggezet.
- Invested / Belegd.
- Moved out / Overgeboekt.

**Why:** not recorded. **Undo:** easy, two texts.

## 11. What does the import screen look like?

**Decision:** as drawn: files on top, then the files to import, then the new accounts, Import last; the report is a table with a list of what still needs you. On a wide window files and new accounts stand side by side (the owner, 2026-12-25).

**Alternatives**
- **As drawn (chosen).**
- Always one column: a clearer order, more scrolling.
- A report without the list: gaps only as a mark in the row.

**Why:** the owner expects an order from top to bottom, and the old report was "just a bunch of text". **Undo:** easy.

## 12. How close must a screen be to its mockup?

**Decision:** not an exact copy (the owner, 2026-12-25). The first build was "WAY off".

**Alternatives:** not recorded.

**Why:** not recorded. **Undo:** easy.

## 13. Does the app keep names?

**Decision:** yes, for accounts and people, typed at import or under Household, kept in the encrypted database (the owner, 2026-12-25).

**Alternatives**
- **Accounts and people (chosen).**
- Only accounts.
- No names, with shortened account numbers.

**Why:** not recorded. **Undo:** easy.

## 14. How does the net worth chart look?

**Decision:** four areas, House, Savings, Current and Investments; you mark an account as savings once, until then it is current (the owner, 2026-12-25).

**Alternatives**
- **Four areas (chosen).**
- One line with the total.
- One area per account: hard to read above about five.

**Why:** not recorded. **Undo:** easy.

## 15. How far back do the screens go?

**Decision:** choices that follow the age of the data, with at least "All" (the owner, 2026-12-25).

**Alternatives**
- **Follow the data (chosen).**
- 24, 12 or 6 months, as before.

**Why:** the owner's data goes back to December 2018. **Undo:** easy.

## 16. Which period is picked at the start?

**Decision:** the one used last, the first time "All" (the owner, 2026-12-25).

**Alternatives**
- **The one used last (chosen).**
- Always "All" (advised).
- Always the last 24 months, as in the mockup.

**Why:** not recorded. **Undo:** easy.

## 17. May the other screens be built like the first one, and do its help texts stay?

**Decision:** yes, and the three help texts stay (the owner, 2026-12-25).

**Alternatives**
- **Keep the texts (chosen):** they say things the screen itself does not show; the screen then scrolls a little.
- Drop the texts: matches the mockup and fits without scrolling.
- Change something first.

**Why:** not recorded. **Undo:** easy, texts.

Record 21 puts the three help texts behind one (i).

## 18. Do controls the mockups do not show stay on the screens?

**Decision:** they stay, and the PR lists each difference next to the pictures (the owner, 2026-12-25).

**Alternatives**
- **Keep them, list the differences (chosen):** the mockup sets layout, order and finish; the controls are working features.
- Remove them: the screens match the mockups part for part; the year picker, Remove newest value, the Of box and the table buttons go, with their features.
- Decide per screen at review: build with them kept, the owner marks in the review which ones go.

**Why:** not recorded. **Undo:** easy, a later PR removes a control.

## 19. May the built pictures become the approved reference for the screens?

**Decision:** yes; the differences from the mockups stay and are listed in the PR (the owner, 2026-12-25).

**Alternatives**
- **Approve the pictures as they are (chosen):** the built pictures become the reference for the review.
- Change the screens first: the owner names what to fix.

**Why:** not recorded. **Undo:** easy, a later PR changes a screen and lists the new difference.

## 20. How does the spending list hold under a wider font?

**Decision:** the bar column's header shortens to "Bar: month, mark: average" (Dutch "Balk en streep: gemiddeld"), and the name and bar columns share the space left over after the month and difference columns, the bar keeping a floor of 60 px (the owner, 2026-12-25, through the autopilot's question).

**Alternatives**
- **Shorter header, name and bar share the width (chosen):** nothing is cut at 1920; at 1360 long category names trim with an ellipsis, which was already accepted; the three panels keep their widths, the bars get narrower.
- A wider spending panel, all texts kept: the accounts and To-look-at panels get narrower at every width, account names trim at 1360 and To look at wraps taller.
- Move the bar explanation out of the table: a note under the title costs about 20 px of height and may break the exact 1080p fit; a tooltip is invisible until hover.

**Why:** on Linux (CI) the app draws with a wider font than on Windows; at 1920 the spending panel's grid has about 730 px while its texts need about 820 px under a wide font, so the header row grew to 36 px and the bars shrank to 15 px at 1360. **Undo:** easy, a later PR restores the header text and the column widths.

## 21. Where does a longer explanation go, and how does it look?

**Decision:** as in the four pictures of 2026-12-25: one short line stays in sight, the rest opens in the panel after a click on the (i) behind the title; loose text gets a panel, errors are always red (the owner, 2026-12-25, through the autopilot's question).

**Alternatives**
- **Build it like this (chosen):** the same (i) as in RSipe and RSVP, and a test stops new texts over 80 characters in sight.
- Change something first: the owner names what to fix before the build.

**Why:** the owner's rule that text on screen stays short. **Undo:** easy. It replaces the part of record 17 that keeps the three help texts in sight: they go behind one (i).

## 22. May the accounts the forecast counts go behind the (i)?

**Decision:** yes, with what is still to pay and what is left out; only the salary line stays in sight (the owner, 2026-12-25, through the autopilot's question).

**Alternatives**
- **Behind the (i) (chosen):** 1 line instead of 5, but you don't see at a glance that an account is left out.
- Keep the accounts in sight: two lines.

**Why:** not recorded. **Undo:** easy. It changes record 7, where the panel names the accounts.

## 23. What is in sight before Save deletes data at a stricter level?

**Decision:** one amber line, "Save deletes the details this level hides.", and behind the (i) that the learned rules go too and that older backups keep both (the owner, 2026-12-25, through the autopilot's question).

**Alternatives**
- **One amber line (chosen).**
- Also a second amber line about the learned rules, which work on every account.

**Why:** not recorded. **Undo:** easy, texts.
