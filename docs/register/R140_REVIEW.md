# R140 | Booking accuracy and reliability

This is a review build. Keep the register and machine assistance disabled and retain two approval levels. All trial examples are synthetic. No change to calculations, approval, database schema, machine selection or open plant decisions.

## Guided booking

A pointer that starts during the first 360 ms of a new step is too early to choose a new answer. This covers a 300 ms second contact even when the next control is elsewhere. Within 48 CSS pixels (one minimum button height), the window is 1,250 ms from the last handled contact or first display, whichever is later. The browser delivered 700 ms and 1,000 ms requests at 818 ms and 1,076 ms under load. Cover the reported one-second range with a quarter-second margin at that location. A press begun on a still-marked target is ignored even if the release timer was delayed. A rejected contact renews the nearby protection. Dotted outlines mark temporarily unavailable targets. Timing is based on the start of contact, including when the browser was busy before delivery. Scroll gaps cannot remove protection. Navigation repeats, a different day, keyboard activation and scanner input have separate handling. These are provisional engineering values. Test them on real tablets with gloves before any trial. Timing alone cannot identify every possible accidental press.

A machine suggestion has reserved space. It does not move the model or cavity grid or replace the buttons when it arrives. Selection remains with the maker. Check every field on Review. The dashboard exercise uses simulated readings only.

## Counter checks

An invalid numeric reading now leaves a timestamped fingerprint. For a pre-upgrade fingerprint with no timestamp only the last recorded clock can be checked. Preserve the journal. A paused counter of unknown validity withholds assistance for that machine and shift. A normal export cannot release an existing reset or remove the need for an approval. These checks confer no authority to release a machine.

## Synthetic verification

Run tools/register/verify.py with its existing environment, including PRACTICE_AXE for guided screen audits. The connected and practice checks run r140.cjs. Compare choices with the stored version, independent of the sent body. R140_CYCLES=100 repeats each pattern. With that setting R140_PATTERN=0 through 9 selects individual supplemental batches (four timing patterns then 25, 32, 40 and 48 pixel offsets, then 818 and 1,000 ms). Retain all recorded intervals and all mismatches. Each target requires the specified count of on-time repetitions. A miss outside 50 ms needs another attempt. The New entry target must meet timing on both paths in the same trial. R140_READS=100 exercises delayed responses per size in r140-reading.cjs. R140_SLOW=1 slows the r124-widths browser sixfold. Run r132-assisted.sh with disposable databases for both HOLD tablet contexts.

The reviewer guide uses 48 current images. Correct, production, transfer, confirmed HOLD and older drafts can still use a longer form. The synthetic booking examples use CAV-1 and CAV-2 to distinguish cavities from shifts. Report examples may have separate historical labels. Windows, IIS, physical devices, source selection and counter semantics require separate validation.
