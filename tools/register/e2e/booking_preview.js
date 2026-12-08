"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const { chromium } = require("playwright");

const FILE = path.resolve(__dirname, "../booking-preview/index.html");
const KEY = "rjwl.synthetic.booking.preview.v2";
// Customer and model names must never appear on the page. The list is the plant's and stays outside Git: pass its file (one
// regular expression) in RJWL_NAME_SCAN. Without it the name check is reported as NOT RUN in the final line.
const BANNED = process.env.RJWL_NAME_SCAN ? new RegExp(fs.readFileSync(process.env.RJWL_NAME_SCAN, "utf8").trim(), "i") : null;
const SHIFT_NOTE = "Shift timings: S1 06:00–18:00, S2 18:00–06:00 (confirmed by the plant; start date awaiting)";
const TRIAL = "As in the live register: each entry is checked again at the version shown, all or none";
const AFTER = "In the live register the Section Incharge records rework PASS/FAIL (who and when), apart from Correct Entry";
const ROLES = ["Maker · Process Engineer", "Verifier · Section Incharge", "Approver · HOD", "Management", "Plant decisions"];
const n = (k, one, many) => k + " " + (k === 1 ? one : many);

(async () => {
  if (BANNED) assert.doesNotMatch(fs.readFileSync(FILE, "utf8"), BANNED, "banned name in page source");
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
  try {
    const page = await browser.newPage({ viewport: { width: 800, height: 1100 } });
    const errors = [],
      network = [];
    page.on("pageerror", (e) => errors.push(e.message));
    page.on("request", (r) => {
      if (/^https?:/.test(r.url())) network.push(r.url());
    });
    const open = (now) => page.goto(pathToFileURL(FILE).href + "?now=" + now);
    const role = (name) => page.getByRole("navigation").getByRole("button", { name, exact: true }).click();
    const msg = () => page.locator("#message").innerText();
    const pick = (id, v) => page.locator("#" + id).selectOption(v);
    const val = (id) => page.locator("#" + id).inputValue();
    const options = (id) => page.locator("#" + id + " option").evaluateAll((o) => o.map((x) => x.value));
    const labelOf = (id) => page.locator("#" + id).evaluate((el) => el.parentElement.firstChild.textContent);
    const card = (id) => page.locator('article[data-entry="' + id + '"]');
    const act = (id, name) => card(id).getByRole("button", { name, exact: true }).click();
    const save = () => page.locator("#saveBtn").click();
    const state = () => page.evaluate((k) => JSON.parse(sessionStorage.getItem(k)), KEY);
    const dd = (metric, k) => page.locator(`[data-metric="${metric}"] [data-k="${k}"] dd`).innerText();
    const row = (scope, ...texts) => {
      let r = (scope ? page.locator(scope) : page.locator("table").first()).locator("tbody tr");
      for (const t of texts) r = r.filter({ hasText: t });
      return r;
    };
    async function screenTextChecks(name) {
      const text = await page.locator("body").innerText();
      if (BANNED) assert.doesNotMatch(text, BANNED, name + " shows a banned name");
      assert.doesNotMatch(text, /wheel reference|\bW-\d{3}\b|Follow-up|Recovered wheels|already has a rejection/i, name + " still shows wheel-number logic");
      assert.equal(await page.locator("#wheel").count(), 0, name + " has a wheel field");
    }

    // 1. Detection date and shift come from the simulated clock, read-only, S1/S2 only.
    for (const [now, date, shift] of [
      ["2026-12-06T02:00", "2026-12-05", "S2"],
      ["2026-12-06T07:00", "2026-12-06", "S1"],
      ["2026-12-05T18:00", "2026-12-05", "S2"],
      ["2026-12-05T05:59", "2026-12-04", "S2"],
      ["2026-12-05T10:15", "2026-12-05", "S1"],
    ]) {
      await open(now);
      assert.equal(await val("detDate"), date, now);
      assert.equal(await val("detShift"), shift, now);
    }
    for (const id of ["detDate", "detShift"]) assert.equal(await page.locator("#" + id).getAttribute("readonly"), "");
    assert.ok((await page.locator("#shiftNote").innerText()).includes(SHIFT_NOTE));
    await page.locator("#clock").fill("2026-12-06T02:00");
    assert.deepEqual([await val("detDate"), await val("detShift")], ["2026-12-05", "S2"]);
    assert.match(await page.locator("#detBasis").innerText(), /2026-12-06 02:00 → production day 2026-12-05 · S2/);
    await page.locator("#clock").fill("2026-12-05T10:15");
    assert.equal(await val("detShift"), "S1");

    // 2. Opening management state: six sheet layouts and reconciliation.
    await role("Management");
    assert.equal(await page.getByRole("link", { name: /All 6 sheet totals agree/ }).count(), 1);
    for (const stage of ["gdc", "post", "mr", "mc", "pt", "fi"]) {
      await pick("reportStage", stage);
      const h = await page.locator("table").first().locator("thead th").allTextContents();
      assert.ok(h.includes(stage === "mr" ? "Rej. Qty" : "Total"));
      assert.equal(h.length, stage === "mr" ? 27 : ["gdc", "post"].includes(stage) ? 32 : 38);
      if (stage === "mr") {
        const r = await page.locator("table").first().locator("tbody tr").first().locator("td").allTextContents();
        assert.deepEqual([r[h.indexOf("SETTING")], r[h.indexOf("Rej. Qty")], r[h.indexOf("%")]], ["1", "1", "1.00%"]);
      }
    }
    const chart = page.locator("#stage-chart");
    assert.equal(await chart.getByRole("button").count(), 6);
    await chart.getByRole("button", { name: /^3A/ }).click();
    assert.equal(await val("reportStage"), "mr");

    // 3. Maker form per stage: no wheel field, Location at Post Ops, casting date/shift at PT/FI.
    await role("Maker · Process Engineer");
    await screenTextChecks("Maker");
    assert.ok((await options("defect")).includes("Warm-Up"));
    await pick("point", "post");
    assert.deepEqual(await options("location"), ["", "Fettling", "Heat Treatment", "Shot Blasting"]);
    assert.equal(await page.locator("#machine").count(), 0);
    assert.ok(!(await options("defect")).includes("Warm-Up"));
    await pick("kind", "Rework");
    assert.equal(await labelOf("operation"), "Operation");
    assert.equal(await page.getByText(/Defect or operation/).count(), 0);
    await pick("point", "ms");
    assert.deepEqual(await options("msClass"), ["", "mr", "mc", "hold"]);
    assert.match(await page.locator("#msClass").innerText(), /Hold – joint check/);
    for (const p of ["pt", "fi"]) {
      await pick("point", p);
      assert.equal(await page.locator("#machine").count(), 0, p + " machine");
      assert.equal(await page.locator("#castDate").count(), 1);
      assert.deepEqual(await options("castShift"), ["", "S1", "S2"]);
    }
    await pick("kind", "Rework");
    assert.deepEqual(await options("afterRework"), ["", "OK", "NG"]);
    assert.equal(await labelOf("afterRework"), "Wheel after rework");
    assert.ok((await page.locator("#punch").innerText()).includes(AFTER));
    const shiftOpts = await page.locator("#punch select option").evaluateAll((o) => o.map((x) => x.value));
    assert.ok(!shiftOpts.some((v) => ["A", "B", "C"].includes(v)), "old A/B/C shift offered");

    // 4. Save clears entry fields but keeps person, stage and shift.
    await pick("point", "pt");
    await pick("kind", "Reject");
    await save();
    assert.match(await msg(), /Complete before saving: Model, Casting cavity, Defect, Casting date, Casting shift/);
    await pick("model", "Demo Rear");
    await pick("cavity", "R1");
    await pick("defect", "POROSITY");
    await page.locator("#castDate").fill("2026-12-04");
    await pick("castShift", "S1");
    await page.locator("#note").fill("Trial note");
    await save();
    assert.match(await msg(), /Entry #25 · Submitted for verification/);
    assert.deepEqual(
      await Promise.all(["person", "point", "detShift", "model", "cavity", "defect", "castDate", "castShift", "note"].map(val)),
      ["Demo PE-1", "pt", "S1", "", "", "", "", "", ""],
    );

    // 5. Offline save keeps the typed entry until it is delivered, under the same number.
    await page.getByRole("button", { name: "Simulate offline" }).click();
    await pick("model", "Demo Front");
    await pick("cavity", "C1");
    await pick("defect", "AIR LEAKAGE");
    await page.locator("#castDate").fill("2026-12-04");
    await pick("castShift", "S2");
    await page.locator("#note").fill("Offline note");
    await save();
    assert.match(await msg(), /Entry #26 · Saved on this tablet – not yet submitted/);
    assert.equal(await val("note"), "Offline note");
    assert.equal(await val("defect"), "AIR LEAKAGE");
    assert.equal(await page.locator("#saveBtn").innerText(), "Save again as #26");
    await page.reload();
    assert.equal(await val("note"), "Offline note");
    for (const a of ["lose", "lose"]) {
      await page.locator(`[data-act="${a}"]`).click();
      assert.equal(await page.locator(":focus").getAttribute("data-act"), a);
      assert.equal(await val("note"), "Offline note");
    }
    await page.getByRole("button", { name: "Lose next delivery answer" }).click();
    await page.getByRole("button", { name: "Reconnect mock tablet" }).click();
    assert.ok(await page.getByText(/Awaiting mock server confirmation/).isVisible());
    assert.equal(await val("note"), "Offline note");
    await page.getByRole("button", { name: "Retry delivery" }).click();
    assert.match(await msg(), /Entry #26 · Submitted for verification\. The form is cleared/);
    assert.deepEqual([await val("note"), await val("defect"), await val("point")], ["", "", "pt"]);
    let st = await state();
    assert.equal(st.next, 27);
    assert.ok(st.entries.find((e) => e.id === 26).audit.some((a) => /Answer lost/.test(a.action)));

    // 6. Maker summary tables.
    const summary = page.locator("#makerSummary");
    for (const caption of ["On this tablet · 0 wheels", "Submitted · 12 wheels", "Returned to me · 0 wheels", "Approved · 5 wheels"]) {
      const t = summary.locator("table").filter({ has: page.locator("caption", { hasText: caption }) });
      assert.deepEqual(await t.locator("thead th").allTextContents(), ["Date", "Model", "Qty"], caption);
    }

    // 7. Verifier summary, filters, drill-down, returns and the group-confirm trial.
    await role("Verifier · Section Incharge");
    await screenTextChecks("Verifier");
    const cold = () => row("", "2026-12-05", "Cold Shot CR", "Demo Front");
    assert.equal(await cold().count(), 1);
    let cells = await cold().locator("td").allTextContents();
    assert.deepEqual(cells.slice(0, 8), ["2026-12-05", "S1", "GDC", "Demo Front", "Cold Shot CR", "10", "wheels", "10 awaiting"]);
    await pick("vModel", "Demo Rear");
    assert.equal(await cold().count(), 0);
    await pick("vModel", "");
    await pick("vDefect", "Cold Shot CR");
    assert.equal(await page.locator("table").first().locator("tbody tr").count(), 1);
    await pick("vDefect", "");
    await pick("vDate", "2026-12-04");
    assert.equal(await cold().count(), 0);
    await pick("vDate", "");
    await cold().getByRole("button", { name: "Open row" }).click();
    assert.equal(await page.locator("#vrow article").count(), 10);
    assert.match(await card(19).innerText(), /gas block/i);
    for (const label of ["Entry time", "Stage · location or machine", "Maker", "Defect", "Qty"])
      assert.ok((await card(15).locator("dt").allTextContents()).includes(label), label);
    await pick("vPerson", "Demo PE-1");
    await act(15, "Correct Entry");
    assert.match(await msg(), /Refused: Demo PE-1 made entry #15/);
    await pick("vPerson", "Demo SI");
    await act(19, "Wrong Entry");
    assert.match(await msg(), /Choose a reason/);
    assert.deepEqual(await options("why19"), ["", "Wrong defect", "Wrong quantity", "Wrong model", "Wrong stage or location", "Wrong date or shift", "Other"]);
    await pick("why19", "Other");
    await act(19, "Wrong Entry");
    assert.match(await msg(), /Type the reason for Other/);
    await pick("why19", "Wrong defect");
    await page.locator("#whytext19").fill("Note says gas block");
    await act(19, "Wrong Entry");
    assert.match(await msg(), /#19 · Wrong Entry · returned to Demo PE-1/);
    cells = await cold().locator("td").allTextContents();
    assert.equal(cells[5], "10");
    assert.equal(cells[7], "9 awaiting · 1 returned");
    assert.match(await page.locator("#vstand").innerText(), /Where these 10 stand: 9 awaiting verification by the Section Incharge · #19 returned to Demo PE-1 \(Wrong defect\)/);
    cells = await row("#queues table >> nth=0", "Returned for correction").locator("td").allTextContents();
    assert.deepEqual(cells.slice(1, 3), ["1", "#19"]);
    cells = await row("#queues table >> nth=0", "Submitted for verification").locator("td").allTextContents();
    assert.equal(cells[1], "13");
    await page.getByRole("button", { name: "Confirm several", exact: true }).click();
    assert.ok((await page.locator("#trialBox").innerText()).includes(TRIAL));
    assert.equal(await card(19).locator("[data-pick]").count(), 0);
    for (const id of [15, 16, 17]) await card(id).locator("[data-pick]").check();
    assert.equal(await page.locator("#trialList").innerText(), "Selected bookings: #15, #16, #17");
    assert.equal(await page.locator("#trialTotal").innerText(), "Total quantity: 3 wheels");
    await page.getByRole("button", { name: "Confirm selected as Correct Entry" }).click();
    assert.match(await msg(), /Confirmed 3 bookings as Correct Entry together: #15, #16, #17 · total 3 wheels/);
    for (const id of [18, 20, 21, 22, 23, 24]) await act(id, "Correct Entry");
    assert.equal((await cold().locator("td").allTextContents())[7], "9 verified · 1 returned");
    const paint = row("", "Paint rework");
    await paint.getByRole("button", { name: "Open row" }).click();
    assert.match(await card(11).innerText(), /Wheel after rework · OK/);
    assert.ok((await card(11).innerText()).includes(AFTER));
    await act(11, "Correct Entry");
    await row("", "Gas Block CR", "Demo Rear").getByRole("button", { name: "Open row" }).click();
    await act(14, "Correct Entry");

    // 8. Approver: separation of duties, single entry, whole row and return.
    await role("Approver · HOD");
    await screenTextChecks("Approver");
    const acold = row("", "Cold Shot CR", "2026-12-05");
    assert.deepEqual((await acold.locator("td").allTextContents()).slice(5, 7), ["9", "0"]);
    await acold.getByRole("button", { name: "Open row" }).click();
    const c15 = await card(15).innerText();
    assert.match(c15, /First detection\s+GDC · 2026-12-05 · S1/);
    assert.match(c15, /Verifier\s+Demo SI/);
    assert.match(c15, /Disposition\s+Rejected wheel/);
    await pick("aPerson", "Demo SI");
    await act(15, "Approve entry");
    assert.match(await msg(), /Refused: Demo SI verified entry #15\. The verifier of an entry cannot approve it/);
    await pick("aPerson", "Demo PE-1");
    await act(15, "Approve entry");
    assert.match(await msg(), /Refused: Demo PE-1 made entry #15/);
    await pick("aPerson", "Demo HOD");
    await page.getByRole("button", { name: "Approve whole row (9 verified)" }).click();
    assert.match(await msg(), /Approved 9 entries in this row: #15, #16, #17, #18, #20, #21, #22, #23, #24\./);
    await row("", "CASTING CRACK").getByRole("button", { name: "Open row" }).click();
    await act(12, "Approve entry");
    assert.match(await msg(), /#12 · Approved/);
    await row("", "Gas Block CR", "Demo Rear").getByRole("button", { name: "Open row" }).click();
    await pick("awhy14", "Wrong date or shift");
    await act(14, "Return to maker");
    assert.match(await msg(), /#14 · returned to Demo PE-2/);

    // 9. Maker corrects the returned entry; the date/shift change needs a reason.
    await role("Maker · Process Engineer");
    assert.match(await summary.locator("caption", { hasText: "Returned to me" }).innerText(), /1 wheel$/);
    assert.match(await card(19).innerText(), /Returned by Demo SI \(Verifier\): Wrong defect · Note says gas block/);
    await act(19, "Correct entry");
    assert.equal(await page.locator("#formPanel h2").innerText(), "Correct returned entry #19");
    assert.equal(await val("fixDate"), "2026-12-05");
    await pick("defect", "Gas Block CR");
    await pick("fixShift", "S2");
    await save();
    assert.match(await msg(), /reason for changing the detection date or shift/);
    await pick("fixShift", "S1");
    await save();
    assert.match(await msg(), /Entry #19 · Submitted for verification/);
    assert.equal(await page.locator("#formPanel h2").innerText(), "Book one wheel");
    assert.equal(await val("point"), "pt");

    // 10. Held machine-shop entry is outside MR and CRAM until reclassified.
    await role("Management");
    await pick("reportStage", "mc");
    assert.ok(!(await page.locator("table").first().innerText()).includes("#13"));
    assert.match(
      await page.locator("table").filter({ has: page.locator("caption", { hasText: "All entries detected in 2026-12" }) }).locator("tbody tr").filter({ hasText: "#13" }).innerText(),
      /Held – not in MR or CRAM/,
    );

    // 11. Management figures and queue split match the underlying entries.
    async function checkFigures() {
      await role("Management");
      st = await state();
      const list = st.entries.filter((e) => e.date.startsWith("2026-12"));
      const q = (f) => list.filter(f).reduce((s, e) => s + (e.qty ?? 1), 0);
      const c = (s) => list.filter((e) => e.status === s).length;
      const rej = (e) => e.kind === "Reject" && e.defect !== "SETTING";   // R59: Warm-Up in the total, setting adds 0
      const rcm = (e) => e.kind === "Rework" && e.operation === "RCM welding";
      const ops = (e) => e.kind === "Rework";   // R59: RCM inside total rework
      const pend = ["submitted", "verified"];
      const expect = {
        "rejected approved": n(q((e) => rej(e) && e.status === "approved"), "wheel", "wheels"),
        "rejected awaiting": n(q((e) => rej(e) && pend.includes(e.status)), "wheel", "wheels"),
        "rejected warmup": n(q((e) => e.defect === "Warm-Up" && e.status === "approved"), "wheel", "wheels"),
        "rework approved": n(q((e) => ops(e) && e.status === "approved"), "operation", "operations"),
        "rework awaiting": n(q((e) => ops(e) && pend.includes(e.status)), "operation", "operations"),
        "rework rcm": n(q((e) => rcm(e) && e.status === "approved"), "operation", "operations"),
        "pending verify": n(c("submitted"), "entry", "entries"),
        "pending approve": n(c("verified"), "entry", "entries"),
        "pending returned": n(c("returned"), "entry", "entries"),
        "pending total": n(c("submitted") + c("verified") + c("returned"), "entry", "entries"),
      };
      for (const [k, v] of Object.entries(expect)) assert.equal(await dd(...k.split(" ")), v, k);
      return { list, c };
    }
    let { list, c } = await checkFigures();
    assert.equal(await dd("rejected", "approved"), "16 wheels");   // R59: 15 + the approved Warm-Up wheel (setting adds 0)
    assert.equal(await dd("rejected", "warmup"), "1 wheel");
    assert.equal(await dd("rework", "rcm"), "1 operation");
    assert.deepEqual([c("submitted"), c("verified"), c("returned"), c("held")], [3, 1, 1, 1]);
    assert.equal(await page.getByRole("link", { name: /2 of 6 sheet totals differ/ }).count(), 1);
    assert.equal(await page.locator("#reconciliation").getByText("Differs by +9", { exact: true }).count(), 1);
    const listed = await page.locator("table").filter({ has: page.locator("caption", { hasText: "All entries detected in 2026-12" }) }).locator("tbody tr").count();
    assert.equal(listed, list.length);

    await role("Maker · Process Engineer");
    await act(13, "Classify after joint check");
    await pick("msClass", "mc");
    await pick("defect", "BORE BLOW HOLE");
    await save();
    assert.match(await msg(), /Entry #13 · Submitted for verification/);
    st = await state();
    const e13 = st.entries.find((e) => e.id === 13);
    assert.equal(e13.stage, "mc");
    assert.equal(e13.original.stage, "hold");
    assert.ok(e13.audit.some((a) => a.action === "Reclassified after joint check" && /stage: hold → mc/.test(a.details)));
    ({ c } = await checkFigures());
    assert.deepEqual([c("submitted"), c("held")], [4, 0]);

    // Correction history visible to the approver.
    await role("Verifier · Section Incharge");
    await row("", "Gas Block CR", "Demo Front").getByRole("button", { name: "Open row" }).click();
    await act(19, "Correct Entry");
    await role("Approver · HOD");
    await row("", "Gas Block CR", "Demo Front").getByRole("button", { name: "Open row" }).click();
    const h19 = await card(19).innerText();
    assert.match(h19, /Original values: .*Cold Shot CR/);
    assert.match(h19, /Corrected · defect: Cold Shot CR → Gas Block CR/);
    await act(19, "Approve entry");
    await checkFigures();

    // 12. Plant decisions and the PT → FI worked example.
    await role("Plant decisions");
    await screenTextChecks("Plant decisions");
    const qs = page.locator("#questions > li");
    assert.equal(await qs.count(), 22);
    for (const li of await qs.all()) assert.match(await li.innerText(), /My assumption for now:/);
    assert.ok((await qs.first().innerText()).includes("S1 06:00–18:00 and S2 18:00–06:00 (confirmed 7 Dec; S2 runs overnight). The start date is still to be named."));
    const res = (k) => page.locator(`#ptfiResult [data-k="${k}"] dd`).innerText();
    assert.equal(await res("Rejected wheels"), "0 rejected wheels so far");
    assert.equal(await res("Rework operations"), "2 operations");
    assert.match(await res("Outstanding decision"), /Section Incharge records rework PASS\/FAIL/);
    await pick("ptfiOutcome", "accepted");
    assert.equal(await res("Rejected wheels"), "0 rejected wheels");
    assert.equal(await res("Rework operations"), "2 operations");
    await pick("ptfiOutcome", "scrap");
    assert.equal(await res("Rejected wheels"), "1 rejected wheel");
    assert.equal(await res("Rework operations"), "2 operations");
    assert.match(await res("First detection"), /^PT · 2026-12-03 · S1 \(the two welds are booked here as rework\)$/);
    assert.match(await res("Final disposition"), /^FI · 2026-12-04 · S1 \(the reject is booked here, on FI's date and shift\)$/);
    await role("Management");
    assert.equal(await page.locator('#ptfiMgmt [data-k="Rejected wheels"] dd').innerText(), "1 rejected wheel");
    await checkFigures();
    await screenTextChecks("Management");

    // 13. Responsive layout, heading contrast in light and dark.
    const hostStyle = await page.addStyleTag({ content: "html, body, main { background-color: #1a1917 !important; }" });
    for (const scheme of ["light", "dark"]) {
      await page.emulateMedia({ colorScheme: scheme });
      for (const width of [360, 800, 1280]) {
        await page.setViewportSize({ width, height: 900 });
        for (const name of ROLES) {
          await role(name);
          assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), name + " overflow at " + width);
          const small = await page.locator("button:visible, select:visible, input:visible").evaluateAll((els) =>
            els.filter((el) => el.getBoundingClientRect().height < 44 && el.type !== "checkbox").map((el) => el.outerHTML.slice(0, 80)),
          );
          assert.deepEqual(small, [], name + " touch targets at " + width);
          const ratios = await page.locator(".viewhead").evaluate((head) => {
            function luminance(rgb) {
              const [r, g, b] = rgb.match(/[\d.]+/g).map(Number).map((v) => {
                const x = v / 255;
                return x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4;
              });
              return 0.2126 * r + 0.7152 * g + 0.0722 * b;
            }
            const bg = getComputedStyle(head).backgroundColor;
            if (!bg.startsWith("rgb(")) throw Error("Heading needs an opaque local background");
            const surface = luminance(bg);
            return ["#screen-title", "#screen-lead"].map((id) => {
              const ink = luminance(getComputedStyle(head.querySelector(id)).color);
              return (Math.max(surface, ink) + 0.05) / (Math.min(surface, ink) + 0.05);
            });
          });
          assert.ok(ratios.every((r) => r >= 7), scheme + " " + width + " " + name + " " + ratios);
        }
      }
    }
    await hostStyle.evaluate((el) => el.remove());
    assert.deepEqual(errors, []);
    assert.deepEqual(network, []);
    console.log(
      "PASS: S1/S2 clock incl. after-midnight S2, no wheel field, Post Ops location, PT/FI casting date+shift, clear-after-save, offline keep-and-retry, maker summary, verifier row of 10 with filters/return/trial group confirm (as live), separation of duties, row approval, correction history, held entry, management figures vs entries, PT→FI outcomes, six sheet layouts, responsive and contrast, no page errors, no network." + (BANNED ? " Name check: run." : " Name check: NOT RUN (set RJWL_NAME_SCAN)."),
    );
  } finally {
    await browser.close();
  }
})().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});
