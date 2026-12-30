const { readFileSync } = require("node:fs");
const { join } = require("node:path");
const vm = require("node:vm");
const assert = require("node:assert/strict");
const { webcrypto } = require("node:crypto");

async function main() {
  const elements = Object.fromEntries(["start", "exchange", "cancel", "status", "inference", "model"].map(id => [
    id, { textContent: "", value: "", disabled: false, addEventListener(type, handler) { this[type] = handler; } }
  ]));
  elements.exchange.disabled = true;
  elements.cancel.disabled = true;
  elements.inference.disabled = true;
  const listeners = {};
  const popup = { location: { replace(url) { popup.auth = url; } }, close() { this.closed = true; } };
  const window = {
    isSecureContext: true,
    open() { return popup; },
    addEventListener(type, handler) { listeners[type] = handler; }
  };
  let requests = 0;
  const context = {
    document: { getElementById(id) { return elements[id]; } },
    window,
    location: { href: "https://game.example/html/1/index.html", origin: "https://game.example" },
    crypto: webcrypto, URL, TextEncoder, TextDecoder, AbortController,
    Uint8Array, btoa: input => Buffer.from(input, "binary").toString("base64"),
    setTimeout, clearTimeout,
    fetch: async (url, options) => {
      requests++;
      assert.equal(options.redirect, "error");
      assert.equal(options.credentials, "omit");
      const body = JSON.parse(options.body);
      let payload;
      if (url === "https://openrouter.ai/api/v1/auth/keys") {
        assert.equal(body.code, "dummy-code");
        assert.equal(body.code_challenge_method, "S256");
        payload = JSON.stringify({ key: "dummy-test-key" });
      } else {
        assert.equal(url, "https://openrouter.ai/api/v1/chat/completions");
        assert.equal(options.headers.Authorization, "Bearer dummy-test-key");
        assert.equal(body.model, "example/model");
        assert.equal(body.messages[0].content, "Reply with OK.");
        assert.equal(body.stream, true);
        payload = 'data: {"choices":[{"delta":{"content":"OK"},"finish_reason":null}]}\n\n' +
          'data: {"choices":[{"delta":{},"finish_reason":"stop"}]}\n\ndata: [DONE]\n\n';
      }
      const bytes = new TextEncoder().encode(payload);
      let sent = false;
      return { ok: true, body: { getReader: () => ({ read: async () =>
        sent ? { done: true } : (sent = true, { done: false, value: bytes }) }) } };
    }
  };
  vm.runInNewContext(readFileSync(join(__dirname, "probe.js"), "utf8"), context);
  assert.equal(requests, 0);
  await elements.start.click();
  const auth = new URL(popup.auth);
  assert.equal(auth.origin, "https://openrouter.ai");
  assert.equal(auth.searchParams.get("callback_url"), "https://game.example/html/1/callback.html");
  assert.equal(auth.searchParams.get("code_challenge_method"), "S256");
  const message = { type: "scryer-openrouter-callback", state: auth.searchParams.get("state"), code: "dummy-code" };
  listeners.message({ origin: "https://wrong.example", source: popup, data: message });
  listeners.message({ origin: "https://game.example", source: {}, data: message });
  assert.equal(elements.exchange.disabled, true);
  listeners.message({ origin: "https://game.example", source: popup, data: message });
  assert.equal(elements.exchange.disabled, false);
  assert.equal(requests, 0);
  await elements.exchange.click();
  assert.equal(requests, 1);
  assert.match(elements.status.textContent, /Exchange succeeded/);
  assert.doesNotMatch(elements.status.textContent, /dummy-test-key|dummy-code/);
  elements.model.value = "invalid model";
  await elements.inference.click();
  assert.equal(requests, 1);
  elements.model.value = "example/model";
  await elements.inference.click();
  assert.equal(requests, 2);
  assert.match(elements.status.textContent, /Streaming inference succeeded/);
  await elements.inference.click();
  assert.equal(requests, 2);
  console.log("Synthetic OpenRouter browser probe checks passed.");
}
main().catch(error => { console.error(error); process.exit(1); });
