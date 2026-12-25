# Bank data

Source: the first design of the app, and own transfers by IBAN and by hand. Only the owner's decisions are here.

## 1. Does the app link to the bank?

**Decision:** no, it reads files only (the owner, 2026-12-22).

**Alternatives**
- **Files only (chosen):** you download a file from the bank and import it.
- A trial of the free service Enable Banking later: it runs in the European Economic Area, on Google and Amazon data centres.
- A bank link in the first version.

**Why:** no third party sees a transaction. **Undo:** easy, a link can be added.

## 2. Where does the value of investments come from?

**Decision:** you type it in (the owner, 2026-12-22).

**Alternatives**
- **By hand (chosen):** a value and its date.
- From the PDF statement of the broker.
- From price data on an EU website: that website sees what you own.

**Why:** the app stays offline. **Undo:** easy.

## 3. Which accounts does the app read besides the current accounts?

**Decision:** Rabobank savings accounts, and the Rabobank accounts of a second household member (the owner, 2026-12-22).

**Alternatives**
- **Savings and a second person (chosen).**
- A credit card: not picked.
- Another bank: not picked.

**Why:** not recorded. **Undo:** easy, each one needs its own file reader.

## 4. What happens to the balance of an own account you import no file for?

**Decision:** you type its balance with a date as a new kind of value, Savings, which counts in net worth (the owner, 2026-12-24).

**Alternatives**
- **Type its balance (chosen):** it is only as fresh as the last time you typed it.
- Only say on the screen that it is not counted: least work, but net worth stays too low.

**Why:** moving € 1,000 to such an account counts as neither income nor spending, but net worth would drop by € 1,000. **Undo:** easy, one kind of typed value; typed balances would go.

## 5. Does moved money count in net worth?

**Decision:** only the value you type: the app shows what was moved and says today's value is not known (the owner, 2026-12-25).

**Alternatives**
- **Only the value you type (chosen).**
- Count what you put in, minus what came back: acts as if it is still worth the same, and counts double next to a typed value.

**Why:** no promise that the amount comes back or that there is profit. **Undo:** easy.
