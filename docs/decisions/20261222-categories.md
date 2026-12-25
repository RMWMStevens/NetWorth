# Categories

Source: the first design of the app, and own transfers by IBAN and by hand. Only the owner's decisions are here.

## 1. How are costs sorted into categories?

**Decision:** rules that learn from corrections, plus a small model that runs on the PC (the owner, 2026-12-22).

**Alternatives**
- **Rules plus a small local model (chosen):** free, and nothing leaves the PC.
- Rules only.
- Also a local language model.
- Also AI that is hosted in the EU (IONOS): payment descriptions would leave the PC.

**Why:** free, and all on the PC. **Undo:** easy, the steps are separate.

## 2. In what order does a payment get its category?

**Decision:** own transfer first, then the choice made for that one payment, then the rules that corrections learn, tried from the most specific key to the least: creditor ID, counterparty IBAN, name, keyword. The classifier comes last, for what the rules leave open (decisions 9 and 10) (the owner, 2026-12-24).

**Alternatives**
- **Manual choice, then learned rules (chosen):** a correction "only this one" saves a choice for that payment, and it wins over every rule; a correction "always for this payee" saves one rule, keyed on the most specific field the payment has.
- Typed rules rank first: next to the learned rules, a list where you type rules yourself, above them.
- You pick the key per correction: the correction shows the fields the payment has and you choose one.
- Always key on the name: simple, but two payees with the same name share one rule.

**Why:** the design names this order, and the mockup shows the same steps as the "why" of a row. **Undo:** easy, rules are data and a choice sits on its own payment.

**Changed by:** record 11 (2026-12-25), which adds the payee name to a rule on an IBAN or creditor ID.

## 3. What happens on a payment processor's IBAN?

**Decision:** a payment processor's IBAN (Mollie, Adyen, Buckaroo) never keys a rule, because one IBAN serves many shops. The app knows the processor names; when the counterparty name or the description holds one, an "always" correction keys the rule on the shop name, else on the description as a keyword (the owner, 2026-12-24).

**Alternatives**
- **Key on the shop, not the processor (chosen):** as above, with a built-in list of the processor names.
- No "always" on processor payments: the correction offers only "only this one" there.
- You mark the payment: the correction has a choice "this went through a processor".
- Real IBANs with a guard exception: the processors' real IBANs in the app, with an exception in the data guard.

**Why:** one processor IBAN would catch all its shops; real IBANs may not be committed to the repo, the data guard refuses them. **Undo:** easy, the list of names is one place in the code.

**Changed by:** record 11 (2026-12-25), which lengthens the list of services and matches a name as a whole word.

## 4. What shape has the category tree?

**Decision:** three groups after Nibud. Fixed costs: housing, energy and water, insurance and health, phone internet and subscriptions, taxes. Reserve costs: holidays, clothes and personal, gifts. Household costs: groceries, eating out and leisure, transport. Income and own transfer sit outside the tree, and the category filter shows the groups (the owner, 2026-12-24).

**Alternatives**
- **Three Nibud groups (chosen):** as above.
- Flat list as in the mockup: the eleven categories without groups; the split can come later.

**Why:** the plan says the tree follows Nibud's split into fixed costs, reserve costs and household costs. **Undo:** easy, the groups are labels over the same categories.

## 5. What happens to categories at the level Amounts and categories?

**Decision:** that level saves no counterparty texts, so the category is computed when the row is saved and stored with it: at import, from the full row, and for the existing rows when the level becomes stricter. On read it ranks after the manual choice and before the rules, because a rule cannot reach a row whose texts are gone. A new import at a wider level fills the texts in and clears the saved category, so the category is computed on read again; rows that import does not cover keep it (the owner, 2026-12-24).

**Alternatives**
- **Save the computed category with each row (chosen):** as above.
- Keep computing on read and rename the level, so it does not promise categories.
- Leave the level showing amounts without categories.

**Why:** the level's name promises categories, and an own transfer must stay marked on that side too, or a later analysis counts it as income or spending. **Undo:** easy, the saved category is one column and clears when the texts come back.

## 6. How does the app count money moved to an own account it does not know?

**Decision:** both fixes: you can type any own IBAN under Household, so every transfer to it is neutral, and you can mark a single payment as Own transfer by hand (the owner, 2026-12-24).

**Alternatives:** not recorded, to fill in with the owner.

**Why:** such a move is neither income nor spending, and counting it makes the statistics useless. **Undo:** easy, the list is data and a mark sits on its own payment.

## 7. Does "Always for this payee" work for Own transfer too?

**Decision:** yes, both buttons, as for every other category, with the number of payments that change shown first (the owner, 2026-12-24).

**Alternatives**
- **Both buttons (chosen):** a rule on a too general name hides real spending until you correct it.
- Only "Only this one": no rule can hide spending, but a monthly transfer needs a click each month.

**Why:** a monthly savings transfer without an IBAN has only a name. **Undo:** easy, rules are data.

## 8. How are older payments fixed when they were saved without details?

**Decision:** at the level Amounts and categories, importing the same file again also updates the saved category of payments that are already there; your own corrections stay (the owner, 2026-12-24).

**Alternatives**
- **Import the file again (chosen):** it also fixes a transfer saved before the other account was imported.
- Mark them by hand: at this level a row shows only the date and the amount, not who was paid.

**Why:** an IBAN typed later cannot find a payment that no longer holds one. **Undo:** easy in the app; categories already updated stay.

## 9. Does a guess count in the category numbers before you confirm it?

**Decision:** yes, and it is marked as a suggestion until you answer it (the owner, 2026-12-25).

**Alternatives**
- **Counts, marked (chosen):** the numbers are fuller at once; a wrong guess sits in the wrong category until you correct it. A guess is only made for money going out, so income, total spending and the forecast stay the same either way.
- Only after you confirm: the payment counts as No category until then.
- Counts when 75% sure: a less sure guess counts as No category.

**Why:** not recorded. **Undo:** easy, a guess is never saved with a payment.

## 10. How does the app show how often a suggestion was right?

**Decision:** from your answers: each suggested payment you answer counts as right when you save the suggested category, and as wrong when you save another (the owner, 2026-12-25).

**Alternatives**
- **From your answers (chosen):** says nothing until you answered some.
- Test on your own choices: the app guesses payments you already categorized and compares.
- Both numbers.

**Why:** not recorded. **Undo:** easy, two counters.

## 11. How does a rule stay with one shop?

**Decision:** a new "always" rule on an IBAN or creditor ID holds the payee name too, and changes only payments with both the same; the list of known payment services grows, and a name matches as a whole word. When a company writes its name differently, you correct it once more (the owner, 2026-12-25). Changes records 2 and 3.

**Alternatives**
- **IBAN and name together (chosen):** two shops on one unknown service's IBAN keep their own category; a service not on the list keeps the old bug until its shops are corrected.
- Only a longer list of services: a service not on it keeps the bug.
- Always on the name only: two payees with one name share a rule.

**Why:** the app can never know every service. **Undo:** easy, an extra column that is then not used.

## 12. What does "always" look for when the payee is only the payment service?

**Decision:** words you can change: the correction panel shows a text box, filled with the longest run of words in the description without numbers or a service's name, with the count of changing payments while you type (the owner, 2026-12-25).

**Alternatives**
- **Words you can change (chosen).**
- The app picks the words, no text box.
- No "always" there.

**Why:** the whole description holds an order number, so a rule on it never finds the next payment. **Undo:** easy, rules are data.

## 13. How does the app know a payment goes to an investment platform?

**Decision:** you mark it once, with "always" and the category Moved; it works for any platform, also through a payment service (the owner, 2026-12-25).

**Alternatives**
- **You mark it once (chosen).**
- Also a built-in list of names such as Meesman, Bitvavo and DEGIRO: no click, but upkeep, and a wrong match hides spending.

**Why:** works for any platform, also through a payment service. **Undo:** easy.
