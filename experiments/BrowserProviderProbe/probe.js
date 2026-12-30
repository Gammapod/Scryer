const context = document.getElementById("context");
const status = document.getElementById("status");
const start = document.getElementById("start");
const cancel = document.getElementById("cancel");
let attempt = null;

context.textContent = `Context: ${window.parent === window ? "top-level page" : "embedded frame"}. Origin: ${location.origin}.`;

function clearAttempt(message) {
  if (attempt?.timer) clearTimeout(attempt.timer);
  attempt = null;
  start.disabled = false;
  cancel.disabled = true;
  status.textContent = message;
}

start.addEventListener("click", () => {
  if (attempt) return;
  const state = crypto.randomUUID();
  const popupUrl = new URL("popup.html", location.href);
  popupUrl.searchParams.set("state", state);
  const popup = window.open(popupUrl.href, "_blank", "popup,width=520,height=400");
  if (!popup) {
    status.textContent = "Popup blocked or unavailable. Check browser popup settings and try again.";
    return;
  }
  attempt = { state, popup, timer: setTimeout(() => clearAttempt("Test timed out. You can close the popup and try again."), 120000) };
  start.disabled = true;
  cancel.disabled = false;
  status.textContent = "Waiting for the simulated callback. Complete the action in the popup.";
});

cancel.addEventListener("click", () => {
  if (!attempt) return;
  attempt.popup.close();
  clearAttempt("Test cancelled. No provider was contacted.");
});

window.addEventListener("message", event => {
  if (!attempt || event.origin !== location.origin || event.source !== attempt.popup) return;
  const message = event.data;
  if (!message || message.type !== "scryer-dummy-callback" || message.state !== attempt.state || message.code !== "synthetic-code") {
    clearAttempt("Simulated callback rejected: state or message did not match.");
    return;
  }
  clearAttempt("Simulated callback passed: popup, origin, source, and dummy state matched. No provider was contacted.");
});
