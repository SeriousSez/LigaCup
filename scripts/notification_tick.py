"""One bounded scheduler invocation. No credentials in arguments, URLs or diagnostic output."""
import argparse
import hashlib
import hmac
import http.cookiejar
import os
import time
import urllib.parse
import urllib.request


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def tick(job, port=None):
    if job not in ("mail", "finance") or port is not None and not 1024 <= port <= 65535:
        raise ValueError("Invalid job or loopback port")
    base = f"http://127.0.0.1:{port}" if port else "https://staging.api.ligacupfodbold.dk"
    key = os.environ["Notifications__TriggerKey"].encode()
    if len(key) < 32:
        raise ValueError("Invalid trigger key")
    cookies = urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar())
    client = urllib.request.build_opener(NoRedirect(), cookies, urllib.request.ProxyHandler({}))
    if not port:
        login = urllib.request.Request(base + "/staging-access",
            urllib.parse.urlencode({"password": os.environ["STAGING_GATE_KEY"]}).encode(),
            {"Origin": "https://staging.ligacupfodbold.dk"})
        with client.open(login, timeout=20) as result:
            if result.status != 204:
                raise RuntimeError("Gate unavailable")
    path = "/api/internal/jobs/" + job
    stamp = str(int(time.time()))
    signature = hmac.new(key, f"LigaCup/jobs/v1\nPOST\n{path}\n{stamp}".encode(), hashlib.sha256).hexdigest()
    request = urllib.request.Request(base + path, b"", {"X-Job-Time": stamp, "X-Job-Signature": signature})
    with client.open(request, timeout=60) as result:
        if result.status != 204:
            raise RuntimeError("Job incomplete")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("job", choices=("mail", "finance"))
    target = parser.add_mutually_exclusive_group(required=True)
    target.add_argument("--loopback-port", type=int)
    target.add_argument("--staging", action="store_true")
    args = parser.parse_args()
    try:
        if not args.staging and not args.loopback_port:
            raise ValueError()
        tick(args.job, args.loopback_port)
    except Exception:
        raise SystemExit("Protected job unavailable, rejected or incomplete.") from None
