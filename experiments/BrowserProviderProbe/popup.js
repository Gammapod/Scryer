const state = new URL(location.href).searchParams.get("state");
history.replaceState(null, "", location.pathname);
document.getElementById("complete").addEventListener("click", () => {
  if (!window.opener || !state || location.origin === "null") {
    document.getElementById("status").textContent = "Cannot return: opener, state, or same-origin context unavailable.";
    return;
  }
  window.opener.postMessage({ type: "scryer-dummy-callback", state, code: "synthetic-code" }, location.origin);
  document.getElementById("status").textContent = "Dummy callback sent. Return to the original page.";
});
