# Categories

Source: the first design of the app. Only the owner's decisions are here.

## 1. How are costs sorted into categories?

**Decision:** rules that learn from corrections, plus a small model that runs on the PC (the owner, 2026-12-22).

**Alternatives**
- **Rules plus a small local model (chosen):** free, and nothing leaves the PC.
- Rules only.
- Also a local language model.
- Also AI that is hosted in the EU (IONOS): payment descriptions would leave the PC.

**Why:** free, and all on the PC. **Undo:** easy, the steps are separate.

## 2. In what order does a payment get its category?

**Decision:** own transfer first, then the choice made for that one payment, then the rules that corrections learn, tried from the most specific key to the least: creditor ID, counterparty IBAN, name, keyword. The classifier comes in a later version (the owner, 2026-12-24).

**Alternatives**
- **Manual choice, then learned rules (chosen):** a correction "only this one" saves a choice for that payment, and it wins over every rule; a correction "always for this payee" saves one rule, keyed on the most specific field the payment has.
- Typed rules rank first: next to the learned rules, a list where you type rules yourself, above them.
- You pick the key per correction: the correction shows the fields the payment has and you choose one.
- Always key on the name: simple, but two payees with the same name share one rule.

**Why:** the design names this order, and the mockup shows the same steps as the "why" of a row. **Undo:** easy, rules are data and a choice sits on its own payment.

## 3. What happens on a payment processor's IBAN?

**Decision:** a payment processor's IBAN (Mollie, Adyen, Buckaroo) never keys a rule, because one IBAN serves many shops. The app knows the processor names; when the counterparty name or the description holds one, an "always" correction keys the rule on the shop name, else on the description as a keyword (the owner, 2026-12-24).

**Alternatives**
- **Key on the shop, not the processor (chosen):** as above, with a built-in list of the processor names.
- No "always" on processor payments: the correction offers only "only this one" there.
- You mark the payment: the correction has a choice "this went through a processor".
- Real IBANs with a guard exception: the processors' real IBANs in the app, with an exception in the data guard.

**Why:** one processor IBAN would catch all its shops; real IBANs may not be committed to the repo, the data guard refuses them. **Undo:** easy, the list of names is one place in the code.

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
