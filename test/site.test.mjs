import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { test } from "node:test";

test("the starter page identifies the project and includes its assets", async () => {
  const root = new URL("../public/", import.meta.url);
  const html = await readFile(new URL("index.html", root), "utf8");
  assert.match(html, /<title>RailView Switzerland<\/title>/);
  assert.match(html, /href="style.css"/);
  assert.match(html, /src="railview.svg"/);
  await readFile(new URL("style.css", root));
  await readFile(new URL("railview.svg", root));
});
