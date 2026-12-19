"""Manual owner review only. No account requests, tokens, credentials or message content are recorded."""
import hmac
import json
import re
import sys
from playwright.sync_api import sync_playwright

WEB = "https://staging.ligacupfodbold.dk"
API = "https://staging.api.ligacupfodbold.dk"


def authorize(page, key):
    """Sign only a gated session's four account actions. Server enforces both recipient roles."""
    context = page.context
    response = context.request.get(API + "/api/ready", max_redirects=0)
    ready = response.json()
    if not response.ok or ready["environment"] != "Staging" or not re.fullmatch(r"[a-f0-9]{40}-\d+-\d+", ready["release"]):
        raise ValueError("Unverified staging API")
    cookie, = [c["value"] for c in context.cookies(API) if c["name"] == "__Host-LigaCupStageApi" and c["httpOnly"] and c["secure"]]

    def approve(route):
        request = route.request
        if request.method != "POST" or request.frame.url.split("/", 3)[:3] != WEB.split("/"):
            return route.continue_()
        path = request.url[len(API):]
        address = request.post_data_json["email"].strip().lower()
        payload = "\n".join([ready["release"], cookie, path, address]).encode()
        signature = hmac.digest(key, payload, "sha256").hex()
        route.continue_(headers={**request.headers, "X-LigaCup-Mail-Approval": signature})

    page.route(re.compile(re.escape(API) + r"/api/account/(signup|resend|forgot|email)$"), approve)
    return ready


def main():
    owner = json.load(sys.stdin)
    with sync_playwright() as pw:
        browser = pw.chromium.launch(channel="msedge", headless=False)
        page = browser.new_page()
        page.goto(WEB + "/")
        if not page.url.startswith(WEB + "/staging-login.aspx"):
            raise ValueError("Expected protected staging")
        page.locator("#password").fill(owner["gate"])
        page.locator("button").click()
        page.wait_for_url(WEB + "/")
        authorize(page, bytes.fromhex(owner["approval"]))
        print("Owner review active for this tab. Close it when finished.", flush=True)
        page.wait_for_event("close", timeout=0)
        browser.close()


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        raise SystemExit("Stopped staging mail review (" + type(error).__name__ + ")") from None
