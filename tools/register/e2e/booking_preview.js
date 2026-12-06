"use strict";
const assert = require("node:assert/strict");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const { chromium } = require("playwright");

(async () => {
  const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_PATH || undefined,
  });
  try {
    const page = await browser.newPage({
      viewport: { width: 800, height: 1100 },
    });
    const errors = [],
      network = [];
    page.on("pageerror", (e) => errors.push(e.message));
    page.on("request", (r) => {
      if (/^https?:/.test(r.url())) network.push(r.url());
    });
    await page.goto(
      pathToFileURL(path.resolve(__dirname, "../booking-preview/index.html"))
        .href,
    );
    const role = (name) =>
      page
        .getByRole("navigation")
        .getByRole("button", { name, exact: true })
        .click();
    const act = (id, name) =>
      page
        .locator("article")
        .filter({
          has: page.getByRole("heading", {
            name: new RegExp("^#" + id + " ·"),
          }),
        })
        .getByRole("button", { name, exact: true })
        .click();
    const msg = () => page.locator("#message").innerText();
    const count = async (label) =>
      Number(
        await page
          .locator(".metric")
          .filter({ hasText: label })
          .locator("b")
          .innerText(),
      );
    const pick = (id, v) => page.locator("#" + id).selectOption(v);
    const wheel = page.locator("#wheel");
    for (const [reference, valid] of [["W-201", true], ["W 201", false]]) {
      await wheel.fill(reference);
      assert.equal(await wheel.evaluate(input => input.checkValidity()), valid);
    }
    await wheel.fill("W-234");
    for (const action of ["network", "retry", "lose", "lose", "network"]) {
      await page.locator(`[data-act="${action}"]`).click();
      assert.equal(await wheel.inputValue(), "W-234");
      assert.equal(await page.locator(":focus").getAttribute("data-act"), action);
    }
    await role("Management");
    assert.equal(
      await page
        .getByRole("link", { name: /All 6 sheet totals agree/ })
        .count(),
      1,
    );
    assert.equal(await count("Rework operations"), 3);
    assert.equal(await count("Recovered wheels"), 2);
    assert.equal(await count("Rejected wheels"), 7);
    assert.equal(await page.getByText("Agrees", { exact: true }).count(), 6);
    assert.equal(
      await page
        .getByRole("button", { name: "Approve and post", exact: true })
        .count(),
      0,
    );
    for (const stage of ["gdc", "post", "mr", "mc", "pt", "fi"]) {
      await pick("reportStage", stage);
      const sheet = page.locator("table").first();
      const h = await sheet.locator("thead th").allTextContents();
      assert.ok(h.includes(stage === "mr" ? "Rej. Qty" : "Total"));
      assert.equal(
        h.length,
        stage === "mr" ? 27 : ["gdc", "post"].includes(stage) ? 32 : 38,
      );
      if (stage === "mr") {
        const row = await sheet
          .locator("tbody tr")
          .first()
          .locator("td")
          .allTextContents();
        assert.equal(row[h.indexOf("SETTING")], "1");
        assert.equal(row[h.indexOf("Rej. Qty")], "1");
        assert.equal(row[h.indexOf("%")], "1.00%");
      }
    }
    const chart = page.locator("#stage-chart");
    const stages = chart.getByRole("button");
    assert.equal(await stages.count(), 6);
    for (const stage of await stages.all()) {
      const title = await stage.locator("span").first().innerText();
      const quantity = await stage.locator("b").innerText();
      const button = chart.getByRole("button", { name: title + " " + quantity, exact: true });
      assert.equal(await button.count(), 1);
      assert.equal(await button.getAttribute("aria-description"), "Rejected wheels");
    }
    await chart.getByRole("button", { name: /^3A/ }).click();
    assert.equal(await page.locator("#reportStage").inputValue(), "mr");
    assert.equal(await page.locator(".barrow[aria-pressed=true]").count(), 1);
    await role("Verifier");
    await act(4, "Verify");
    await role("Approver");
    await act(4, "Approve and post");
    await role("Management");
    assert.equal(await count("Rejected wheels"), 8);
    assert.equal(await count("Rework operations"), 3);
    assert.equal(await count("Recovered wheels"), 2);
    assert.equal(
      await page.getByText("Differs by +1", { exact: true }).count(),
      1,
    );
    await role("Approver");
    assert.match(
      await page
        .locator("article")
        .filter({ has: page.locator("#note8") })
        .innerText(),
      /Posting to 2026-11/,
    );
    await act(8, "Approve and post");
    await role("Management");
    await page.locator("#period").fill("2026-11");
    await pick("reportStage", "mc");
    assert.equal(await count("Rejected wheels"), 1);
    assert.ok((await page.locator("table").first().innerText()).includes("#8"));
    await role("Maker");
    await pick("stage", "post");
    assert.ok(!(await page.locator("#defect").innerText()).includes("Warm-Up"));
    await pick("stage", "fi");
    await page.locator("#wheel").fill("W-103");
    await page.getByRole("button", { name: "Save punch" }).click();
    assert.match(await msg(), /already has a rejection/);
    await pick("kind", "Follow-up");
    await page.getByRole("button", { name: "Save punch" }).click();
    assert.match(await msg(), /#15/);
    await page.getByRole("button", { name: "Simulate offline" }).click();
    await page.locator("#wheel").fill("W-200");
    await page.getByRole("button", { name: "Save punch" }).click();
    assert.match(await msg(), /#16.*Saved/);
    await page
      .getByRole("button", { name: "Lose next delivery answer" })
      .click();
    await page.getByRole("button", { name: "Reconnect mock tablet" }).click();
    assert.ok(
      await page.getByText(/Awaiting mock server confirmation/).isVisible(),
    );
    await page.reload();
    await page.getByRole("button", { name: "Retry delivery" }).click();
    await page.getByRole("button", { name: "Retry delivery" }).click();
    await role("Verifier");
    assert.equal(await page.locator("#note16").count(), 1);
    await act(11, "Verify");
    assert.match(await msg(), /Choose OK or NG/);
    await page.locator('input[name="outcome11"][value="OK"]').check();
    await act(11, "Verify");
    await page.locator("#note16").fill("Confirm cavity");
    await act(16, "Return");
    await role("Maker");
    await act(16, "Correct entry");
    await pick("cavity", "C2");
    await page.getByRole("button", { name: "Save punch" }).click();
    assert.match(await msg(), /#16/);
    await pick("stage", "mr");
    await pick("kind", "Receipt");
    await page.locator("#received").fill("0");
    await page.locator("#date").fill("2026-12-06");
    await page.getByRole("button", { name: "Save punch" }).click();
    assert.match(await msg(), /#17/);
    await role("Verifier");
    await act(17, "Verify");
    await role("Approver");
    await act(17, "Approve and post");
    await role("Management");
    await page.locator("#period").fill("2026-12");
    await pick("reportStage", "mr");
    assert.ok(
      (await page.locator("table").first().innerText()).includes("Unassessed"),
    );
    await role("Verifier");
    await page
      .locator("summary")
      .filter({ hasText: /^\d+ posted entries$/ })
      .click();
    await page.locator("#reason7").fill("Synthetic recode");
    await pick("proposalDefect7", "DENT");
    await act(7, "Request amendment");
    await role("Approver");
    await act(7, "Accept request");
    await role("Management");
    await pick("reportStage", "mr");
    const sheet = page.locator("table").first(),
      cols = await sheet.locator("thead th").allTextContents(),
      vals = await sheet
        .locator("tbody tr")
        .first()
        .locator("td")
        .allTextContents();
    assert.equal(vals[cols.indexOf("DENT")], "1");
    assert.equal(vals[cols.indexOf("CHATTERING")], "0");
    await role("Verifier");
    await page
      .locator("summary")
      .filter({ hasText: /^\d+ posted entries$/ })
      .click();
    await page.locator("#reason7").fill("Training reversal");
    await act(7, "Request reversal");
    await role("Approver");
    await act(7, "Accept request");
    await role("Management");
    assert.equal(await count("Rejected wheels"), 7);
    for (const w of [360, 800, 1280]) {
      await page.setViewportSize({ width: w, height: 900 });
      for (const name of [
        "Maker",
        "Verifier",
        "Approver",
        "Management",
        "Plant decisions",
      ]) {
        await role(name);
        assert.ok(
          await page.evaluate(
            () => document.documentElement.scrollWidth <= innerWidth,
          ),
          name + " overflow at " + w,
        );
      }
    }
    await role("Plant decisions");
    const trace = page.locator("#trialTrace");
    assert.match(await trace.innerText(), /awaits Quality/);
    await pick("trialOutcome", "Scrap approved");
    assert.match(await trace.innerText(), /Choose both/);
    for (const stage of ["PT", "FI"]) for (const day of ["1", "2"]) {
      await pick("trialStage", stage);
      await pick("trialDay", day);
      const text = await trace.innerText(), r = day === "1" ? 5 : 44;
      assert.ok(text.includes(stage + "!E" + r) && text.includes(stage + "!G" + r));
      assert.ok(text.includes("Rej. Trends!K" + (day === "1" ? 41 : 42)));
      assert.ok(text.includes("1 / 200 = 0.50%") && text.includes("Detailed Rework Data!J6"));
    }
    await pick("trialOutcome", "Accepted after rework");
    assert.ok(await page.locator("#trialRules").isHidden());
    assert.match(await trace.innerText(), /0 rejected wheels, 2 welding operations/);
    await pick("case2", "2");
    assert.match(
      await page.locator("#answer2").innerText(),
      /1 final rejected wheel/,
    );
    await role("Management");
    assert.equal(await count("Rejected wheels"), 7);
    await role("Maker");
    await pick("stage", "pt");
    await pick("kind", "Rework");
    await pick("cause", "POROSITY");
    await page.locator("#wheel").fill("W-300");
    await page.getByRole("button", { name: "Save punch" }).click();
    assert.match(await msg(), /#18/);
    await role("Verifier");
    assert.ok(
      (
        await page
          .locator("article")
          .filter({ has: page.getByRole("heading", { name: /^#18 ·/ }) })
          .innerText()
      ).includes("POROSITY"),
    );
    // Reproduce a preview that paints a dark outer canvas behind the role heading.
    const hostStyle = await page.addStyleTag({
      content: "html, body, main { background-color: #1a1917 !important; }",
    });
    for (const scheme of ["light", "dark"]) {
      await page.emulateMedia({ colorScheme: scheme });
      for (const width of [360, 800, 1280]) {
        await page.setViewportSize({ width, height: 900 });
        for (const name of ["Maker", "Verifier", "Approver", "Management", "Plant decisions"]) {
          await role(name);
          const ratios = await page.locator(".viewhead").evaluate(head => {
            function luminance(rgb) {
              const [r,g,b] = rgb.match(/[\d.]+/g).map(Number).map(n => {
                const c = n / 255;
                return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
              });
              return 0.2126*r + 0.7152*g + 0.0722*b;
            }
            const bg = getComputedStyle(head).backgroundColor;
            if (!bg.startsWith("rgb(")) throw Error("Heading needs an opaque local background");
            const surface = luminance(bg);
            return ["#screen-title", "#screen-lead"].map(id => {
              const ink = luminance(getComputedStyle(head.querySelector(id)).color);
              return (Math.max(surface,ink)+0.05)/(Math.min(surface,ink)+0.05);
            });
          });
          assert.ok(ratios.every(r => r >= 7), scheme+" "+width+" "+name+" "+ratios);
        }
      }
    }
    await hostStyle.evaluate(el=>el.remove());
    assert.deepEqual(errors, []);
    assert.deepEqual(network, []);
    console.log(
      "PASS: six sheet layouts, formula exclusions, late leak, rework and FI, offline retry, return, zero exposure, amendment, reversal, read-only view and responsive layout.",
    );
  } finally {
    await browser.close();
  }
})().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});
