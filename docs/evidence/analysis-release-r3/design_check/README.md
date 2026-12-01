# Design check, round r3 (synthetic database)

* `overflow_check.js`: every analysis screen at 360, 390, 768, 1024 and 1366 px (touch at 768 px and below): no page scroll, no
  table wider than its container, no clipped chart (result file: only screen-reader text and hidden card-table headers listed).
* `phone_notes_check.js` (360 px): notes that are cut off are the only ones marked expandable (`marked` = `clamped` on every
  screen); filters fold into one "Filters: …" line; position of the first chart; no page errors.
* End to end (`verify/e2e_results.json`): `L10` checks that no visible day labels or marks overlap at 360 px; `M9` one active day;
  `M9b` an empty range; `M8` the late Publish answer.
* After the clean-clone run, a clamped warning on phones showed a sliver of its third line in its bottom padding; fixed in CSS
  (the padding became a transparent border band) and re-checked by the end-to-end run (57 / 57).
