const start = document.getElementById("start");
const exchange = document.getElementById("exchange");
const cancel = document.getElementById("cancel");
const status = document.getElementById("status");
const inference = document.getElementById("inference");
const model = document.getElementById("model");
let attempt = null;

function randomValue() {
  const bytes = crypto.getRandomValues(new Uint8Array(32));
  return base64url(bytes);
}
function base64url(bytes) {
  return btoa(String.fromCharCode(...bytes)).replaceAll("+", "-").replaceAll("/", "_").replaceAll("=", "");
}
function reset(message) {
  if (attempt?.timer) clearTimeout(attempt.timer);
  attempt = null;
  start.disabled = false;
  exchange.disabled = true;
  inference.disabled = true;
  cancel.disabled = true;
  status.textContent = message;
}
start.addEventListener("click", async () => {
  if (attempt) return;
  if (!window.isSecureContext || location.origin === "null") {
    status.textContent = "A secure, non-opaque browser origin is required.";
    return;
  }
  // Open synchronously while the click still grants popup permission.
  const popup = window.open("about:blank", "_blank", "popup,width=640,height=720");
  if (!popup) {
    status.textContent = "Popup blocked. No provider request was made.";
    return;
  }
  const current = { popup, state: randomValue(), verifier: randomValue(), code: null, timer: null };
  attempt = current;
  start.disabled = true;
  cancel.disabled = false;
  status.textContent = "Preparing sign-in. Inference requires a separate action.";
  try {
    const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(current.verifier));
    if (attempt !== current) return;
    const callback = new URL("callback.html", location.href);
    const authorization = new URL("https://openrouter.ai/auth");
    authorization.searchParams.set("callback_url", callback.href);
    authorization.searchParams.set("code_challenge", base64url(new Uint8Array(digest)));
    authorization.searchParams.set("code_challenge_method", "S256");
    authorization.searchParams.set("state", current.state);
    authorization.searchParams.set("key_label", "Scryer browser test");
    authorization.searchParams.set("expiration", "1-hour");
    authorization.searchParams.set("limit", "1");
    current.timer = setTimeout(() => {
      if (attempt === current) reset("Sign-in timed out. Close the popup and inspect OpenRouter for any test key.");
    }, 600000);
    popup.location.replace(authorization.href);
    status.textContent = "OpenRouter authorization opened. You can decline or set a short expiry and spending limit there.";
  } catch {
    popup.close();
    if (attempt === current) reset("Could not start sign-in. Inspect OpenRouter for any test key before retrying.");
  }
});

window.addEventListener("message", event => {
  const current = attempt;
  if (!current || current.code || event.origin !== location.origin || event.source !== current.popup) return;
  const data = event.data;
  if (!data || data.type !== "scryer-openrouter-callback" || data.state !== current.state ||
      typeof data.code !== "string" || data.code.length === 0 || data.code.length > 4096) {
    current.popup.close();
    reset("Callback rejected. Inspect OpenRouter for any test key before retrying.");
    return;
  }
  current.code = data.code;
  current.popup.close();
  exchange.disabled = false;
  status.textContent = "Matching callback received. No key has been exchanged yet. Choose whether to exchange the code.";
});

exchange.addEventListener("click", async () => {
  const current = attempt;
  if (!current?.code) return;
  const code = current.code;
  current.code = null;
  if (current.timer) clearTimeout(current.timer);
  current.timer = null;
  exchange.disabled = true;
  cancel.disabled = true;
  status.textContent = "Exchanging with OpenRouter. Do not close this page yet.";
  const controller = new AbortController();
  const deadline = setTimeout(() => controller.abort(), 30000);
  try {
    const response = await fetch("https://openrouter.ai/api/v1/auth/keys", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ code, code_verifier: current.verifier, code_challenge_method: "S256" }),
      credentials: "omit",
      cache: "no-store",
      redirect: "error",
      signal: controller.signal
    });
    if (!response.ok) throw new Error("Exchange failed");
    const reader = response.body?.getReader();
    if (!reader) throw new Error("Response unavailable");
    const chunks = [];
    let size = 0;
    for (;;) {
      const part = await reader.read();
      if (part.done) break;
      size += part.value.byteLength;
      if (size > 65536) {
        controller.abort();
        throw new Error("Response too large");
      }
      chunks.push(part.value);
    }
    const bytes = new Uint8Array(size);
    let offset = 0;
    for (const chunk of chunks) {
      bytes.set(chunk, offset);
      offset += chunk.byteLength;
    }
    const result = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(bytes));
    if (typeof result.key !== "string" || !result.key) throw new Error("Key missing");
    // Retain only for a separately approved inference; strings cannot be securely erased.
    current.key = result.key;
    result.key = null;
    if (attempt === current) {
      current.timer = setTimeout(() => {
        if (attempt === current) reset("Test session expired. Revoke the test key in OpenRouter.");
      }, 300000);
      inference.disabled = false;
      cancel.disabled = false;
      status.textContent = "Exchange succeeded. The key is held in memory only. Enter an exact model ID and separately choose whether to send one inference, or cancel.";
    }
  } catch {
    if (attempt === current) reset("Exchange failed or was blocked. A key might still have been created: inspect and revoke it in OpenRouter.");
  } finally {
    clearTimeout(deadline);
  }
});

inference.addEventListener("click", async () => {
  const current = attempt;
  if (!current?.key) return;
  const selected = model.value.trim();
  if (!/^[A-Za-z0-9][A-Za-z0-9._:/-]{0,255}$/.test(selected)) {
    status.textContent = "Enter a valid exact OpenRouter model ID before sending.";
    return;
  }
  const key = current.key;
  current.key = null;
  if (current.timer) clearTimeout(current.timer);
  current.timer = null;
  inference.disabled = true;
  cancel.disabled = true;
  status.textContent = "Sending one synthetic streaming request. This can use credits.";
  const controller = new AbortController();
  const deadline = setTimeout(() => controller.abort(), 60000);
  try {
    const response = await fetch("https://openrouter.ai/api/v1/chat/completions", {
      method: "POST",
      headers: { "Content-Type": "application/json", "Authorization": `Bearer ${key}` },
      body: JSON.stringify({ model: selected, messages: [{ role: "user", content: "Reply with OK." }], stream: true, max_tokens: 32 }),
      credentials: "omit",
      cache: "no-store",
      redirect: "error",
      signal: controller.signal
    });
    if (!response.ok || !response.body) throw new Error("Request failed");
    const reader = response.body.getReader();
    const decoder = new TextDecoder("utf-8", { fatal: true });
    let pending = "";
    let bytes = 0;
    let hasText = false;
    let stopped = false;
    let done = false;
    for (;;) {
      const part = await reader.read();
      if (part.done) break;
      bytes += part.value.byteLength;
      if (bytes > 1048576) throw new Error("Stream too large");
      pending += decoder.decode(part.value, { stream: true });
      let newline;
      while ((newline = pending.indexOf("\n")) >= 0) {
        const line = pending.slice(0, newline).replace(/\r$/, "");
        pending = pending.slice(newline + 1);
        if (!line.startsWith("data:")) continue;
        const data = line.slice(5).trim();
        if (data === "[DONE]") { done = true; continue; }
        const payload = JSON.parse(data);
        if (payload.error) throw new Error("Provider stream error");
        if (!Array.isArray(payload.choices)) continue;
        for (const choice of payload.choices) {
          if (typeof choice?.delta?.content === "string" && choice.delta.content.length > 0) hasText = true;
          if (choice?.finish_reason === "stop") stopped = true;
        }
      }
    }
    if (!hasText || !stopped || !done) throw new Error("Incomplete stream");
    if (attempt === current) reset("Streaming inference succeeded with the selected model. The key was not saved. Revoke the test key in OpenRouter now.");
  } catch {
    controller.abort();
    if (attempt === current) reset("Inference failed or the stream was incomplete. No automatic retry was made. Revoke the test key in OpenRouter.");
  } finally {
    clearTimeout(deadline);
  }
});

cancel.addEventListener("click", () => {
  if (!attempt) return;
  attempt.popup.close();
  reset("Cancelled and discarded locally. Inspect OpenRouter for any test key; local cancellation does not revoke one.");
});
