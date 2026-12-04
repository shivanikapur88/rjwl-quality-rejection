# Tablet trial kit (Stages B3 to B10)

This is the script for the **supervised one-tablet synthetic trial** that Astra's B2 review allowed. It runs on one shared Android tablet against a **test server** that holds only synthetic data (`Register:SyntheticData=true`). It does not connect to the live plant, and it does not replace any sheet: the plant's DPR sheets stay in use throughout, and the register is reconciled with them (see *After the trial*).

Live capture stays on hold until a release-signed handset passes the save, recovery and handover tests below. The plant's sheets stay in use beside the register; they are reconciled with it, not retired.

## Before the day

| Step | Who | How | Done when |
|---|---|---|---|
| 1. Test server | IT | A **separate test instance**: its own fresh databases (`tools/create-test-databases.sh`), its own credentials and its own address, never the plant databases. API with `Register:SyntheticData=true`, `Register:Enabled=true` and `Register:Participants` set to the trial's synthetic accounts (B7: the register is off unless enabled, and limited to the listed people). HTTPS on the plant Wi-Fi | `https://<test-server>/register/` opens on the tablet and shows the "Synthetic data – not plant figures" badge |
| 2. Accounts | Administrator | One account per person: two operators, one Quality Manager, the plant QM. Nobody shares a login | Each person signs in with their own ID |
| 3. Stations and machines | Administrator | `tools/register/setup.js` with an operators CSV and a stations CSV (below), **dry run first**, then `--apply` | The dry run lists the changes with no problems; the apply says APPLIED |
| 4. Synthetic dies | Administrator | `POST /api/register/admin/dies` with synthetic model and cavity names | The operator's model list shows them |
| 5. Tablet | IT | Chrome, open the register over HTTPS, *Add to home screen*, open it from the home screen once | "This tablet" shows *Opens without the network: Yes* |
| 6. Storage | IT | In "This tablet", tap *Ask the browser to keep the saved entries* | *Storage kept by the browser: Yes* |
| 7. Hindi | Plant | A Hindi-speaking reviewer fills `docs/register/hindi_review.csv` (columns `reviewer_ok`, `reviewer_hindi`, `comment`) | Corrections are back in `i18n.js` |

Set-up lists (synthetic names only):

```
operators.csv                     stations.csv
username,stations                 station,machines
trial.op.gdc,GDC-CAST             GDC-CAST,"SYN-G1;SYN-G2"
trial.op.mc,"MC-LINE;REWORK"      MC-LINE,"SYN-M1;SYN-M2"
```

```bash
REGISTER_TOKEN=<administrator token> node tools/register/setup.js https://<test-server> --operators operators.csv --stations stations.csv
```

```bash
REGISTER_TOKEN=<administrator token> node tools/register/setup.js https://<test-server> --operators operators.csv --stations stations.csv --apply
```

The script refuses the whole list on any problem: an unknown account, an account that is not an operator, a station of a shop the operator is not assigned to, an unknown or inactive machine code, or a machine at two stations. Each machine move is recorded with who made it and when.

## The trial (one shift)

Read "This tablet" at the start and after every reload, and write down what it says.

| # | Test | Steps | Pass when |
|---|---|---|---|
| T1 | Save | Operator 1 starts the shift with two machines, punches a production count and a reject for each | Each entry shows *Submitted for approval*; nothing is *Saved on this tablet* |
| T2 | Save offline | Turn Wi-Fi off. Punch two entries. Turn Wi-Fi on | Both show *Saved on this tablet*, then *Submitted for approval* once online; the QM sees each one once |
| T3 | Recovery after a reload | Wi-Fi off, punch one entry, close the app from Android's recent apps, reopen it from the home screen | The app opens offline, the operator carries on from the kept shift, the entry is still there; online again, it reaches the server once |
| T4 | Recovery after a restart | Wi-Fi off, punch one entry, restart the tablet, reopen the app | As T3 |
| T5 | Two people, one tablet | Operator 1 signs out with an entry waiting (confirms "Sign out anyway"); operator 2 signs in | Operator 2 sees none of operator 1's entries; the sign-in screen says entries of another person wait; operator 1's entry is sent only when operator 1 signs in again |
| T6 | Close blocked | With an entry still on the tablet, the operator taps *Close my shift* | Refused: the entries on the tablet are named |
| T7 | Handover | All sent; the operator closes their shift; the QM closes the shop-shift | The QM's close is *Closed*, with no "Handover not confirmed" |
| T8 | Review | The QM returns one entry with a note; the operator corrects it; the QM approves | The change is shown field by field; the decision carries the QM's name |
| T9 | Hindi | Switch to हिन्दी and repeat T1 for one machine | Every label is in Hindi; defect, model, die and machine names stay as on the sheets |
| T10 | Killed during a send (B5) | Online. Operator punches a reject and, the moment *Save* is tapped, swipes the app away from Android's recent apps. If the IT person can, take the server's look-up down (stop the test API) before reopening. Reopen the app | The entry shows *Awaiting server confirmation*, never *Not accepted* and never a correction to retype. Once the server answers again, it shows *Submitted for approval* and the QM sees it **once** |
| T11 | Dashboard installed or updated, then the register offline (B5) | With the register installed (step 5), open the Quality web dashboard in Chrome on the same tablet (or update it to a new version) and let it load. Turn Wi-Fi off, open the register from the home screen | The register opens offline; *This tablet* still says *Opens without the network: Yes*; saved entries are still there |
| T12 | Handover with a second supervisor tab (B5) | The QM signs in to the dashboard, opens *Handover & close* (register tab), and opens the dashboard again in a second Chrome tab. In the first tab, the QM signs out. Switch to the second tab, then press Back in the first | Both tabs show the sign-in screen ("You were signed out on this device"); Back shows no screen of the earlier session; the next person who signs in sees only their own work |
| T13 | Second tab retries before the first send arrives (B6) | Operator signs in and, with the IT person slowing the network (or the test API paused), punches a reject. Before it shows *Submitted for approval*, open the register in a second Chrome tab and tap *Send now* there. Then let the network through | The second tab never shows *Not accepted* or *Correct and send again*; the entry shows *Awaiting server confirmation* until the first send arrives, then *Submitted for approval*. The QM sees it **once**. Write down the entry's id from *This tablet* and the server's id for it |
| T14 | Sign out while the queue cannot be read (B6) | The IT person blocks the site's storage in Chrome (*Site settings*, *Cookies and site data*) or fills the tablet's storage, then the operator taps *Sign out* | The tablet says it could not check its saved entries; *Sign out anyway* signs out; the sign-in screen says it could not check whether entries wait (never "nothing waiting"). With storage blocked, a sign-in is refused with the storage message. Restore storage and confirm saved entries are still there |
| T15 | Handover while an answer or a question is outstanding (B6) | Operator 1 signs in with the network slowed and, before the shift screen appears, the QM signs out from a second tab; operator 2 signs in. Repeat with operator 1's *Sign out anyway* question left open while the QM signs out in the second tab | Operator 1's name, station and entries never appear for operator 2; the open question is gone; operator 2 stays signed in. Write down the name shown at the top of the screen at each step |
| T16 | A late answer body across a handover (B7) | The IT person slows the network so that answers trickle in (or holds the test API's answers). Operator 1 opens *Hand over / close my shift*; before the screen appears, the QM signs out in a second tab and operator 2 signs in on the first. Repeat with operator 1's session expired on the server (a 401 that arrives late) | Operator 2's screen and the name at the top stay operator 2's; operator 1's handover summary never appears; the late 401 does not sign operator 2 out. Write down the name shown at each step |
| T17 | A held refresh does not stall the next person's sends (B7) | Operator 1 punches a reject with the network slowed so that the screen refresh after it is still loading; operator 1 signs out and operator 2 signs in; operator 2 punches a reject in a second Chrome tab | Operator 2's entry shows *Submitted for approval* within a minute; it never stays *Saved on this tablet* with no send. Record both server ids |
| T18 | A send that arrives more than two minutes late (B7) | The IT person holds operator 1's send at the network (or the test API) for more than two minutes while the tablet shows *Awaiting server confirmation*; the next try is refused (for example the QM has closed the shift) | The tablet asks the server to settle the entry number: either it is found (*Submitted for approval*) or its number is retired and only then is *Correct and send again* or *Discard* offered. If operator 1 discards and re-enters it, then the held send is let through: the QM sees the entry **once**. Write down the entry number shown on the card and the server's id |
| T19 | Sign-in under way while another tab signs out and cannot write its sign-out note (B7) | The IT person fills the tablet's storage (or blocks site data for the second tab only). Operator 2 starts signing in on tab 1 with the network slowed; operator 1 signs out on tab 2. Then: operator 1 signs out normally, operator 2 signs in, and the tablet clock is set five seconds back | The first sign-in is not completed ("…signed out on this device while signing in"); tab 2 says it could not tell its other tabs. In the second part operator 2 stays signed in: an earlier sign-out never ends a later session, whatever the clock |
| T20 | An entry refused by the earlier app, still on the tablet at the upgrade (B8) | Before installing B8, with the B6/B7 app: hold operator 1's send at the network (or the test API) so it shows *Awaiting server confirmation*, then let the next try be refused so the entry shows *Not accepted*. Install the B8 app (open it once online so it updates). With the settle call blocked (test API stopped), tap *Correct and send again*; then with it working, tap it again and save. Then let the held send through | While the server cannot answer, nothing opens and the entry stays as it is. Then the correction opens, is sent under a new number, and the held send is refused when it arrives: the QM sees the entry **once**. Write down both entry numbers and the server's id |
| T21 | One retired entry corrected in two tabs (B8) | Get an entry to *Not accepted* with its number closed (T18). Open the register in a second Chrome tab. Tap *Correct and send again* in both tabs, save in the first, then save in the second | The second tab says the correction was already saved and saves nothing (Save stays off); the QM sees the entry **once**. Write down the entry number and the server's id |
| T22 | A late queue read after the next operator opens a form (B8) | With an entry of operator 1 on the tablet (for example one *Not accepted*) and the tablet slowed (IT person), operator 1 punches a reject; while the screen is still refreshing, operator 1 is signed out from a second tab, operator 2 signs in on the first, opens a punch form and taps *Cancel* | Operator 2's list shows only operator 2's entries and the name at the top is operator 2's; operator 1's entry never appears. Operator 1 finds their entry again after signing in |
| T23 | A correction form of the older app left open (B9) | Before updating, with the B8 app in tab 1: punch one reject with Wi-Fi off, then get another entry to *Not accepted* with its number closed (T18) and tap *Correct and send again* (leave the form open). Update the register and open it in tab 2 (online); correct the same entry there and save. Then tap Save in tab 1 | Tab 1 shows *Not saved* and stores nothing. The reject punched on the B8 app is refused as *older version* until tab 2 opens, then sent once. The QM sees the corrected entry **once**, under a new number. Write down the tablet's entry numbers and the server's ids after each step |
| T24 | A *Discard* question left open while another tab corrects the entry (B9) | Get an entry to *Not accepted* (T6). In tab 1 tap *Discard* and leave the question open. Turn Wi-Fi off. In tab 2 correct the entry (change the quantity) and save. Confirm *Discard* in tab 1. Turn Wi-Fi on | Tab 1 says the entry changed and was not discarded; the corrected entry stays on the tablet and is sent once with the new quantity. Write down the entry number and the server's id |
| T25 | A Save completing after the next operator opened a form (B9) | With the tablet slowed (IT person), operator 1 taps Save on a reject; before it finishes, operator 1 is signed out from tab 2, operator 2 signs in on tab 1, opens a punch form and types a value | Operator 2's form and value stay; the name at the top is operator 2's. Operator 1's entry is on the tablet as operator 1's and is sent when operator 1 signs in. Write down the entry number and the server's id |
| T26 | A second tab punches after the handover screen opened (B9) | Operator 1 opens *Hand over / close my shift* in tab 1 (nothing waiting). With the IT person holding entry sends at the test API (the close itself still reaches it), punch one reject in tab 2, so it stays *Saved on this tablet*. Tap *Close my shift* in tab 1. Then release the sends, let it send, and close again | The first close is refused (*1 entry of this shift is still on this tablet*); nothing reaches the QM's handover. After the entry is sent the shift closes. Write down the entry number, the server's id and the handover's *unsynced* figure |
| T27 | Two corrections of one entry, both saved before the upgrade (B10) | Before updating, with the older app (B8 or earlier) and Wi-Fi off: save two copies of one reject on the same machine, day and shift with different quantities (for example 9 and 11; two tabs, or a correction form in each of two tabs). Close those tabs. Update the register, turn Wi-Fi on and open it | Neither copy is sent on its own: both show *Check before sending* with their entry numbers and the note that another entry has the same action, machine, day and shift. Discard the wrong one and *Send* the right one: the QM sees **one** entry, with the right quantity, under that entry's number. Write down both tablet entry numbers, which one was sent, and the server's id |
| T28 | Two Closes at once (B10) | Operator 1 opens *Hand over / close my shift* in tab 1 and tab 2 (nothing waiting). With the IT person holding the close request at the test API, tap *Close my shift* in tab 1, then in tab 2. While tab 1's close is held, try to save a reject of the shift in tab 3; then set the tablet's clock back by three minutes and try again. Release the close | Tab 2 sends no close and says the shift is already being closed in another tab. Tab 3's saves are refused (*being closed in another tab*) with the values kept, also with the clock moved back. Tab 1 ends on the start screen. Write down the number of close requests the test API received (one) and the handover record |
| T29 | A form saved after the handover (B10) | Operator 1 opens a reject form in tab 2 and types a quantity, without saving. In tab 1, close the shift. Tap Save in tab 2 | Tab 2 shows *You handed over this shift at this station* and stores nothing; the values stay. Nothing reaches the QM. (With the IT person: a punch sent to the test API for that stint after the handover is refused `stint_ended`, or `shift_closed` once the whole shift is closed.) Write down the form's values, the handover time and the server's rows for the shift |
| T30 | A stored POST answered with an incomplete receipt (B10) | With the IT person: the test API's proxy answers the next submit with `201` and an empty body **after** passing it to the server. Punch one reject | The entry stays *Awaiting server confirmation* under its own number, with no *Correct* button; the next send (*Send now*, or automatically) is answered with the stored entry and the copy leaves the tablet. The QM sees it **once**, under that number. Write down the tablet entry number and the server's id |

Alongside T1–T30, reproduce the outages from Astra's B3 review: the id look-up down while an entry awaits confirmation, a QM download held across a sign-out, and an unreadable queue (*Could not check waiting entries*).

For every entry in T10–T30, record the tablet's entry number, the number it replaces (if it is a correction) and the server's id and row for it (QM review, entry details), and the name shown at the top of the screen when the step ends.

Stop the trial and write down what happened if an entry is lost, appears twice, or is shown under the wrong person.

## Cutover checklist (plant-server install, B10)

Astra's B9 review holds the plant-server install until each tablet's old queue is accounted for. Before the register on the plant server is updated, and again on each tablet when it is first opened with the new version:

1. **Each tablet's old queue.** On every tablet, before updating, open *This tablet* and write down *Waiting to be sent* for each person who used it. Ask each person to sign in and send what is waiting (Wi-Fi on). Write down what is still left (entry numbers).
2. **Open correction forms.** Close every register tab on every tablet. A correction form left open on an older version cannot save once the new version opens, but its values are lost with it: write them down first.
3. **After the update, held entries.** Open the register on each tablet. Each entry the older version left shows *Check before sending*. The operator and the Quality Manager check each against the QM's list of the shift: *Send* only an entry that is not already there (also not as a correction of another entry); discard second copies and older corrections. Where two held entries share action, machine, day and shift, decide which one is right **before** sending either. Write down every decision with the entry numbers.
4. **Active version.** *This tablet* shows *App version* `B10 · qr-register-v11` on every tablet. An entry sent from an older screen is refused (`app_out_of_date`) and stays on that tablet.
5. **One receipt per punch.** For the first shift after cutover, compare the QM's list with the punches made: each punch appears once, under its own number; no entry stays *Awaiting server confirmation* while the network works.
6. **Ambiguous entries.** Anything the operator and the Quality Manager cannot settle stays on the tablet (it is never sent on its own) and is recorded for the plant QM, who decides it in the register (entry, amendment, or nothing).

## After the trial: reconciliation with the plant's sheets

The plant's sheets stay in use. The register is checked against them:
1. The plant QM confirms each shift that did not run (*Handover & close*, "not worked"), so the trial day is complete.
2. In the register's **Sheets** tab, the **plant QM** chooses the month, uploads the plant's DPR workbook for that month and taps *Reconcile with the register* (a workbook for another month is refused). The figures are compared day by day (Rej. Trends), model by model and defect by defect (stage sheets), and by rework operation (Detailed Rework Data). Every date of the month is listed with its coverage. While any date is not final in the register the result is an **Interim result**; a month that starts before cutover reconciles its register-covered period and lists the other dates as *Workbook only*, never complete; only a month with every date final can be a complete monthly reconciliation, and any failed workbook check withholds the all-clear.
3. Each run is kept: file name, SHA-256 fingerprint, the compared figures and who ran it. The workbook itself is not stored.
4. The plant QM or Management can download the register month as a DPR workbook (*For the morning dashboard*). The morning dashboard's *Upload sheets* reads it unchanged. The administrator can also publish the register month to the app's Analysis screens (dashboard, *Analysis data*, *From the shop-floor register*), dry run first.

## What the trial does not do

- It does not use plant data, plant workbooks or the live plant server.
- It does not retire any sheet.
- It does not merge, deploy or publish anything; each of those needs separate authorization.
