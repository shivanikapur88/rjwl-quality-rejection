# Design check after the clean-clone run (synthetic database)

`overflow_check.js` opens every analysis screen at 360, 390, 768, 1024 and 1366 px (touch at 768 px and below) and lists any element
whose content is wider than its box, any table wider than its container, and any sideways page scroll.

Result (`overflow_check_result.txt`): no page scroll, no table wider than its container, no clipped chart at any width. The only
entries are intended: screen-reader-only text (`sr-only`) and the visually hidden header row of tables shown as cards (`THEAD`).

Fixed in this check:
* at 1366 px, wide-table headers broke inside words ("REJECTE D") because the card rule "wrap anywhere" applied at every width;
  it now applies only where the table is shown as cards, and model names and figures stay on one line on wide screens;
* the first and last day labels and marks of a month chart ("27", "…") were centred on a 9 px column and clipped by 3–6 px on
  phones; they now align inside the chart;
* the tab strip fades at an edge while tabs are hidden past it (tablet and phone), so the hidden tabs are noticed.
