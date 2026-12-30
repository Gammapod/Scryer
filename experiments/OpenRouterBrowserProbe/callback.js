const parameters = new URL(location.href).searchParams;
const states = parameters.getAll("state");
const codes = parameters.getAll("code");
// Remove the query before sending anything. Never display or log callback values.
history.replaceState(null, "", location.pathname);
const status = document.getElementById("status");
if (window.opener && location.origin !== "null" && states.length === 1 && codes.length === 1 &&
    states[0].length <= 256 && codes[0].length > 0 && codes[0].length <= 4096) {
  window.opener.postMessage({ type: "scryer-openrouter-callback", state: states[0], code: codes[0] }, location.origin);
  status.textContent = "Callback sent. Return to the original experiment page.";
} else {
  status.textContent = "Callback could not be returned. Close this page and inspect your OpenRouter keys.";
}
