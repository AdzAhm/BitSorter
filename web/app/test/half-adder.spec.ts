import { expect, type Page, test } from "@playwright/test";

// The first thing a student does in the web version, done as a student does it: with the mouse, on the page as built.

type Point = { x: number; y: number };

async function open(page: Page) {
  const wrong: string[] = [];
  page.on("pageerror", (error) => wrong.push(error.message));
  page.on("console", (message) => { if (message.type() === "error") wrong.push(message.text()); });
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "Half adder" })).toBeVisible();
  return wrong;
}

async function at(page: Page, across: number, down: number): Promise<Point> {
  const box = (await page.locator("#circuit").boundingBox())!;
  return { x: box.x + box.width * across, y: box.y + box.height * down };
}

async function place(page: Page, part: string, across: number, down: number) {
  const to = await at(page, across, down);
  await page.locator("#parts button", { hasText: part }).click();
  await page.mouse.move(to.x, to.y);
  await page.mouse.click(to.x, to.y);
}

/** The pins of a gate or a port, from left to right and top to bottom. */
async function pins(page: Page, name: string): Promise<Point[]> {
  const found = await page.locator(`.lead[data-of="${name}"]`).evaluateAll((leads) => leads.map((lead) => {
    const path = lead as SVGPathElement, start = path.getPointAtLength(0).matrixTransform(path.getScreenCTM()!);
    return { x: start.x, y: start.y };
  }));
  return found.sort((a, b) => a.x - b.x || a.y - b.y);
}

async function wire(page: Page, from: Point, to: Point) {
  await page.mouse.move(from.x, from.y);
  await page.mouse.down();
  await page.mouse.move((from.x + to.x) / 2, (from.y + to.y) / 2, { steps: 4 });
  await page.mouse.move(to.x, to.y, { steps: 4 });
  await page.mouse.up();
}

async function halfAdder(page: Page, swapped = false) {
  await place(page, "AND", 0.45, 0.3);
  await place(page, "XOR", 0.45, 0.72);
  for (const gate of ["AND", "XOR"]) {
    await wire(page, (await pins(page, "a"))[0], (await pins(page, gate))[0]);
    await wire(page, (await pins(page, "b"))[0], (await pins(page, gate))[1]);
  }
  await wire(page, (await pins(page, "AND"))[2], (await pins(page, swapped ? "sum" : "carry"))[0]);
  await wire(page, (await pins(page, "XOR"))[2], (await pins(page, swapped ? "carry" : "sum"))[0]);
  await expect(page.locator(".pin")).toHaveCount(0);
}

const check = (page: Page) => page.getByRole("button", { name: "Check my circuit" }).click();

test("a half adder is drawn, run and solved", async ({ page }) => {
  const wrong = await open(page);
  await halfAdder(page);
  await expect(page.locator(".junction")).toHaveCount(2);   // a and b each go to both gates

  await page.locator("#steps tbody tr").nth(3).click();
  for (const [port, value] of [["sum", "0"], ["carry", "1"]])
    await expect(page.locator(".port", { has: page.getByText(port, { exact: true }) }).locator(".value")).toHaveText(value);
  await expect(page.locator("#waves .now")).toHaveText(["1", "1", "0", "1"]);

  await check(page);
  await expect(page.locator("#verdict")).toContainText("Solved");
  await expect(page.locator("#verdict")).toContainText("2 gates. The outputs settle 1 ns");
  await expect(page.locator("#steps .right")).toHaveCount(8);
  expect(wrong).toEqual([]);
});

test("a wrong circuit is told which inputs show it", async ({ page }) => {
  await open(page);
  await halfAdder(page, true);
  await check(page);
  await expect(page.locator("#verdict")).toContainText("6 of 8 checks failed");
  await expect(page.locator("#verdict")).toContainText("When a is 0 and b is 1, sum should be 1, but it is 0.");
  await expect(page.locator("#steps .wrong")).toHaveCount(6);
  await expect(page.locator("#waves .failed")).toHaveCount(6);
});

test("an empty circuit says what is missing", async ({ page }) => {
  await open(page);
  await check(page);
  await expect(page.locator("#verdict")).toContainText("nothing is wired to it yet");
});

test("Run plays the run, with a gate's delay seen on the wires", async ({ page }) => {
  await open(page);
  await halfAdder(page);
  await page.getByLabel("Speed").selectOption("1");
  await page.locator("#waves").focus();
  for (let i = 0; i < 10; i++) await page.keyboard.press("ArrowRight");
  await page.getByRole("button", { name: "Run" }).click();
  await expect(page.locator(".changes circle").first()).toBeVisible();   // b has risen, and sum is on its way
  await page.getByRole("button", { name: "Pause" }).click();
  await expect(page.getByRole("button", { name: "Run" })).toBeVisible();
});

test("the circuit is kept, and undo, redo and delete work", async ({ page }) => {
  await open(page);
  await halfAdder(page);
  await page.reload();
  await expect(page.locator(".part")).toHaveCount(2);
  await expect(page.locator(".pin")).toHaveCount(0);

  const and = (await pins(page, "AND")), middle = { x: (and[0].x + and[2].x) / 2, y: and[2].y };
  await page.mouse.click(middle.x, middle.y);
  await page.keyboard.press("Delete");
  await expect(page.locator(".part")).toHaveCount(1);
  await page.keyboard.press("Control+z");
  await expect(page.locator(".part")).toHaveCount(2);
  await page.getByRole("button", { name: "Redo" }).click();
  await expect(page.locator(".part")).toHaveCount(1);
});

test("a part can be dragged from the strip", async ({ page }) => {
  await open(page);
  const button = (await page.locator("#parts button").first().boundingBox())!, to = await at(page, 0.5, 0.5);
  await page.mouse.move(button.x + 20, button.y + 20);
  await page.mouse.down();
  await page.mouse.move(to.x, to.y, { steps: 6 });
  await page.mouse.up();
  await expect(page.locator(".part")).toHaveCount(1);
});

for (const [width, height] of [[1366, 768], [1280, 600], [1920, 1080]])
  test(`everything fits at ${width} by ${height}, in type of 13 px or more`, async ({ page }) => {
    await page.setViewportSize({ width, height });
    await open(page);
    await halfAdder(page);
    await check(page);
    const small = await page.evaluate(() => {
      const doc = document.documentElement;
      const sizes = [...document.querySelectorAll<SVGElement | HTMLElement>("#app *")]
        .filter((e) => [...e.childNodes].some((n) => n.nodeType === 3 && n.textContent!.trim()))
        .map((e) => parseFloat(getComputedStyle(e).fontSize) * (e instanceof SVGTextElement ? e.getScreenCTM()!.a : 1));
      return { least: Math.min(...sizes), over: doc.scrollHeight > doc.clientHeight || doc.scrollWidth > doc.clientWidth };
    });
    expect(small.over).toBe(false);
    expect(small.least).toBeGreaterThanOrEqual(13);
  });
