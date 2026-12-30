const appKey = "opspilot.theme";
const websiteKey = "starlight-theme";

function copy(from: string, to: string): void {
  try {
    const choice = localStorage.getItem(from);
    if (choice !== null) {
      localStorage.setItem(to, choice === "system" ? "" : choice);
    }
  } catch {
    // Without storage, both follow the system.
  }
}

copy(websiteKey, appKey);
window.addEventListener("pagehide", () => {
  copy(appKey, websiteKey);
});
