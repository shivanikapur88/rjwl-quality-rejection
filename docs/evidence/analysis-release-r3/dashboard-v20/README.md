# Dashboard page v20 (store version 22): chart labels

Owner request (1 Dec 2026): "label the graphs better" on Daily rejection rate against target.

* Each panel title names the rate and what it divides by: Overall rejection (CR + MR + CRAM) ÷ GDC production; CR casting rejects
  ÷ GDC production; MR machining rejects ÷ net machining production; CRAM casting defects found after casting ÷ net machining production.
* The target is written on its dashed line ("Target 5.0%"); a "% rejected" caption names the vertical axis; the day axis reads
  "1 Nov, 5 Nov…" when there is room.
* The month's highest day is labelled above its point ("Highest x% · date"); the latest day's value and date sit in a right margin
  beside the last point, so no label crosses the line.
* Check (`chart_label_check.js`, local preview with synthetic or the published month): 1366 and 390 px, light and dark: no page
  errors, no sideways scroll; the only touching labels are the latest value and its date, stacked by design.
