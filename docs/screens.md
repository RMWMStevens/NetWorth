# The screens

NetWorth has eight screens. This page holds what each one does, and the rules that hold on all of them. The README tells you how to run and check the app.

## All screens

A bar on top holds the filters (person, account, category and period), a button that hides every amount until you turn it off, and the language. On Import and Household the filters are away.

The period list holds "All", with the date it starts, and then 5 years, 3 years, 24, 12 and 6 months, each only when it is shorter than "All". The app starts on the period you picked last. "All" starts at the first payment of the picked account or person, and for the household at the later of the two people's first payments on their own accounts.

A joint account counts for half when one person is picked.

How a payment counts. One without a category counts by its direction: money in is income, money out is spending. A move between own accounts counts as neither, and so does the category Moved (money sent to an investment platform, still yours), in both directions. Only euro accounts count, and an account that shares only the balance per month adds no payments.

A euro account whose data stops more than 14 days behind the newest euro account shows amber on its account. The Overview, Spending, Fixed costs and Shared account screens say how far the payments go when that is before the end of the month shown.

Texts on screen stay short: a longer explanation opens behind an (i) button, whose text key in `Texts.cs` ends in `More`.

## Overview

A strip on top holds the main numbers: the net worth now and against 12 months ago, what was left over in the last full month, the savings rate over the last 12 full months, the fixed costs per month, the expected balance before the next salary and, when money moved to an investment platform, what went out.

Under it sit three charts in a row: the net worth per month as stacked areas for House, Savings, Current and Investments, with their names and amounts beside the plot and the same numbers in a table; income against spending per month; and the expected balance until the next salary. Under them sit three lists: the accounts with their balances, that month's spending per category, and what to look at.

On this screen the period changes only the net worth chart and which waiting payments count, and the category only the spending per category.

When there is something to look at, a list shows it: payments that wait for a category, a price rise, a category at least € 50 and 25% above its average, or a euro account whose data stops more than 14 days behind the newest euro account, with the month to import its file from. When you gave a platform the category Moved, the overview also shows what you moved in the last full month.

The expected balance until the next salary shows per day, as a chart and a table. A salary is money in every month or 4 weeks, at least half as large as the largest such money in of the last two months, and the forecast runs to the first one expected. Holiday pay, a bonus or early December pay do not break it, and a salary paid into the joint account counts whoever is picked. The forecast counts the accounts with a salary or a fixed cost, subtracts the fixed costs and regular transfers to other accounts that are still to come, and the usual spending per day of the last 13 weeks. An account whose data stops more than 14 days before the newest one is left out, an account that saves no payee shows no salary or fixed cost, and when the salary should already be there, it asks for newer files. The filters pick the accounts and shares; the period and category filters change nothing on it.

## Spending

The Spending screen shows the last full month per category against the average of the 12 months before, the picked category per month with its payments, and 12 months per category in a table. A month the payments do not reach shows a dash.

When you gave platforms the category Moved, this screen lists per platform what went out and what came back.

## Import

The Import screen reads Rabobank CSV exports (a Dutch or English header, UTF-8 or Windows-1252, several accounts in one file) and Trade Republic CSV exports into the database. It skips rows that are already there and reports where a Rabobank balance does not add up.

An import also saves how far the file's data goes for each account it holds, and an account's data counts up to the later of that date and its newest row. Importing a file again also saves the category anew for payments already there, on an account that keeps only amounts and categories; a choice you made stays.

The app works out whose a new account is from what the files hold, never from their names: an IBAN of one person, or a name it knows for one person in the transfers of a Trade Republic file, or on the payments to a new Rabobank account. It fills that owner in, with the reason, and you can change it. Without proof you choose the owner, and Import waits until you have.

A Trade Republic file names no account and no balance: each person has one account, and the balance is the sum of all rows, so export from the day the account was opened. Its trades count as a move between own accounts, its dividends and interest as income.

## Household

The Household screen sets for each account a name (also asked at import; without one it is the bank and the last four digits), its kind (current or savings), the owner and what the household sees of it. It takes the names of the two people, which then replace "Me" and "Partner". A stricter level deletes what it hides from the rows already saved, and the rules learned from that account's payments (those rules work on every account).

It also takes the IBAN of a Trade Republic account, so money sent to it is not spending. A second list there takes own IBANs of accounts you import no file for, each with a name if you like and the number of payments to or from it: every such payment is an own transfer, also one imported before (on an account that keeps only amounts and categories, after you import its file again).

The data lives in an encrypted database on this PC, and this screen makes and restores its backups.

## Transactions

The Transactions screen lists the payments under the filters, with the category of each and the step that gave it: an own transfer, a choice you made, a rule, or the category saved with the row (from a Trade Republic row type, or computed at a level that hides the texts). A rule never changes a saved category.

Where none of those steps gives a category to money going out, a small classifier on this PC may suggest one. It learns from the payments of all accounts that do have a spending category, and reads the words of the payee and the description. A suggestion counts in the category numbers, is marked Suggestion on this screen until you answer it, and is never saved with the payment. Only euro accounts get one.

The payments that wait are listed with how sure the app is. Their number shows next to Transactions and on the overview, and the list says how many of the suggestions you answered were right.

A correction sets the category for one payment or makes a rule for its payee, after showing how many payments the rule changes, and a rule never overrules a choice you made. Where two rules of the same sort match a payment, the one you saved last wins. A rule on an IBAN or creditor ID also holds the payee name, so two shops on one IBAN keep their own rule. When the payee is only a payment service, the rule keys on words of the description, which you can change in a text box.

To mark an investment platform, give one of its payments the category Moved, with Always for the later ones. Own transfer is one of the categories you can pick; a payment found by its IBAN cannot be corrected.

## Values

The Values screen takes the value of a house, a mortgage, investments, savings (one total per owner, for accounts without a file) and a pension by hand, each with its date, and lists the balances on 1 January of a chosen year. Typed values count in the net worth when all accounts are picked; a pension is an amount per year and stays out.

Money in the category Moved counts in the net worth only once you type today's value as Investments on this screen.

On this screen the period and category filters change nothing, and a picked account changes only the 1 January table.

## Fixed costs

The Fixed costs screen lists the costs the app finds itself: the same payee on the same account, about the same amount, every month, 4 weeks, quarter, half year or year (3 payments, 2 for a yearly one), with what each costs per month and per year and how it compares with a year ago. It needs an account that saves payees, and the period filter changes nothing on it.

## Shared account

The Shared account screen shows, for the accounts in euro that both own, what they paid for per category, who paid in, and each person's fair share, half each and by income side by side.

Money from a person's own account counts as paid in by that person, minus what goes back to it; for an account you import no file of, say whose it is in that list on the Household screen. Money in from anyone else is its own line, unless it has a spending category: then it lowers that cost. Money in the category Moved is no cost, and what comes back from a platform is not in that line.

By income uses what the Spending screen counts as income on each person's own accounts, over the months both have payments, and shows a dash with the reason when it cannot. The period filter picks the full months, the account filter picks one joint account, and the category filter narrows only the costs; the person filter only moves where "All" starts there.
