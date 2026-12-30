const { readFileSync } = require("node:fs");
const { join } = require("node:path");
const vm = require("node:vm");
const assert = require("node:assert/strict");

const elements = Object.fromEntries(["context", "status", "start", "cancel"].map(id => [
  id, { textContent: "", disabled: false, addEventListener(type, handler) { this[type] = handler; } }
]));
const popup = { close() { this.closed = true; } };
const listeners = {};
const parent = {};
const window = {
  parent,
  open(url) { this.popupUrl = url; return popup; },
  addEventListener(type, handler) { listeners[type] = handler; }
};
const context = {
  document: { getElementById(id) { return elements[id]; } },
  window,
  location: { href: "https://game.example/index.html", origin: "https://game.example" },
  crypto: { randomUUID() { return "synthetic-state"; } },
  URL,
  setTimeout() { return 1; },
  clearTimeout() {}
};
vm.runInNewContext(readFileSync(join(__dirname, "probe.js"), "utf8"), context);
elements.start.click();
assert.match(window.popupUrl, /state=synthetic-state/);
const valid = { type: "scryer-dummy-callback", state: "synthetic-state", code: "synthetic-code" };
listeners.message({ origin: "https://wrong.example", source: popup, data: valid });
listeners.message({ origin: "https://game.example", source: {}, data: valid });
assert.match(elements.status.textContent, /Waiting/);
listeners.message({ origin: "https://game.example", source: popup, data: { ...valid, state: "wrong" } });
assert.match(elements.status.textContent, /rejected/);
elements.start.click();
listeners.message({ origin: "https://game.example", source: popup, data: valid });
assert.match(elements.status.textContent, /passed/);
elements.start.click();
elements.cancel.click();
assert.equal(popup.closed, true);
assert.match(elements.status.textContent, /cancelled/);
console.log("Synthetic callback probe checks passed.");
