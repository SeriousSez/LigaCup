"""Private, local-only Stripe test client and CLI listener. Never emit provider responses."""
import ctypes
import hashlib
import http.client
import json
import os
import queue
import re
import subprocess
import tempfile
import threading
from contextlib import contextmanager
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
VERSION = "2026-12-16.endive"
CLI = ROOT / "artifacts/liga6b1-cli/stripe.exe"
# Executable from Stripe's published 1.57.0 Windows x86_64 zip.
CLI_HASH = "dca96b8885298468f6f6c75513a7e5d59fef01856d70d43fe4ce0b376621bd19"
HOOK = "/api/payments/events/Development/stripe"
EVENTS = ("checkout.session.completed,checkout.session.expired,checkout.session.async_payment_failed,"
          "checkout.session.async_payment_succeeded,payment_intent.succeeded,payment_intent.payment_failed,"
          "payment_intent.canceled,refund.created,refund.updated,refund.failed")


class CheckFailed(Exception):
    """Only fixed, non-sensitive diagnostic messages go to the console."""


def check(ok, message):
    if not ok:
        raise CheckFailed(message)


def local_key():
    class Blob(ctypes.Structure):
        _fields_ = [("length", ctypes.c_uint32), ("data", ctypes.c_void_p)]

    path = Path(os.environ["LOCALAPPDATA"]) / "LigaCup/LIGA6B1-sandbox.dpapi"
    check(path.is_file(), "Run scripts/stripe-sandbox-key.ps1 first.")
    encrypted = path.read_bytes()
    buf = ctypes.create_string_buffer(encrypted)
    source, result = Blob(len(encrypted), ctypes.addressof(buf)), Blob()
    check(ctypes.windll.crypt32.CryptUnprotectData(ctypes.byref(source), None, None, None, None, 1,
                                                ctypes.byref(result)), "Windows credential unavailable.")
    try:
        key = ctypes.string_at(result.data, result.length).decode("ascii")
        check(re.fullmatch(r"sk_test_[A-Za-z0-9_]{16,220}", key), "Sandbox secret required.")
        return key
    finally:
        ctypes.memset(result.data, 0, result.length)
        ctypes.windll.kernel32.LocalFree(ctypes.c_void_p(result.data))


class Sandbox:
    def __init__(self, account_digest):
        self._key = local_key()
        account = self.get("account")
        self.account = account["id"]
        check(self.get("balance").get("livemode") is False, "Sandbox balance mode not verified.")
        if account_digest is None:
            message = (f"Does {self.account} match the dedicated LIGA CUP sandbox?\n\n"
                       "Continue with synthetic test payments and refunds only in this sandbox?")
            check(ctypes.windll.user32.MessageBoxW(None, message, "LIGA CUP | Stripe sandbox", 0x124) == 6,
                  "Cancelled before creating Checkout Sessions.")
        else:
            check(hashlib.sha256(self.account.encode()).hexdigest() == account_digest,
                  "Sandbox account differs from the selected account.")
        check(account.get("charges_enabled") is True or (account.get("type") == "standard" and
              account.get("charges_enabled") is False and account.get("details_submitted") is False),
              "Unexpected sandbox account eligibility.")
        print("PASS  Selected sandbox identity and test mode.", flush=True)

    def get(self, path):
        conn = http.client.HTTPSConnection("api.stripe.com", timeout=15)
        try:
            conn.request("GET", "/v1/" + path, headers={"Authorization": "Bearer " + self._key,
                                                        "Stripe-Version": VERSION})
            response = conn.getresponse()
            check(response.status == 200, f"Stripe verification GET returned HTTP {response.status}.")
            data = json.load(response)
            check(data.get("livemode", False) is False, "Unexpected Stripe mode.")
            return data
        finally:
            conn.close()

    def session(self, sid):
        check(re.fullmatch("cs_test_[a-zA-Z0-9]+", sid), "Sandbox Session required.")
        s = self.get("checkout/sessions/" + sid + "?expand[]=payment_intent.latest_charge&expand[]=line_items")
        check(s["id"] == sid and s["livemode"] is False and s["mode"] == "payment", "Invalid Session.")
        return s

    @contextmanager
    def listen(self, relay):
        check(hashlib.sha256(CLI.read_bytes()).hexdigest() == CLI_HASH, "Verify Stripe CLI 1.57.0 first.")
        with tempfile.TemporaryDirectory() as work:
            args = [str(CLI), "listen", "--skip-update", "--config", str(Path(work) / "config.toml"),
                    "--events-from", "@self", "--events", EVENTS, "--color", "off",
                    "--forward-to", relay.address]
            env = dict(os.environ, STRIPE_API_KEY=self._key)
            ready = queue.Queue()

            def consume(stream):
                # Drain the entire process privately, including signing secrets and event identifiers.
                for line in stream:
                    match = re.search(rb"whsec_[A-Za-z0-9_]{16,160}", line)
                    if match:
                        ready.put(match[0].decode("ascii"))
                ready.put(None)

            proc = subprocess.Popen(args, cwd=work, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                    stdin=subprocess.DEVNULL, env=env)
            thread = threading.Thread(target=consume, args=(proc.stdout,), daemon=True)
            thread.start()
            try:
                secret = ready.get(timeout=25)
                check(secret and proc.poll() is None, "Stripe CLI did not start a sandbox listener.")
                print("PASS  Stripe CLI listener ready, limited to own account events.", flush=True)
                yield json.dumps([dict(Organization=1, Version=1, Account=self.account,
                                       SecretKey=self._key, SigningSecret=secret)])
            finally:
                proc.terminate()
                proc.wait(timeout=10)
                thread.join(timeout=3)
                proc.stdout.close()


def deliver(raw, signature):
    conn = http.client.HTTPConnection("127.0.0.1", 52611, timeout=40)
    try:
        conn.request("POST", HOOK, raw, {"Stripe-Signature": signature, "Content-Type": "application/json"})
        return conn.getresponse().status
    finally:
        conn.close()


class Relay:
    """Hold original CLI requests in RAM to test delay and replay without ever re-signing a body."""
    def __init__(self):
        self.inbox = queue.Queue()
        self.pending = []

    @contextmanager
    def start(self):
        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *_):
                pass

            def do_POST(handler):
                size = int(handler.headers.get("Content-Length", 0))
                signature = handler.headers.get("Stripe-Signature")
                if handler.path != HOOK or not 0 < size <= 262144 or not signature:
                    handler.send_error(400)
                    return
                self.inbox.put((handler.rfile.read(size), signature))
                handler.send_response(202)
                handler.end_headers()

        with ThreadingHTTPServer(("127.0.0.1", 0), Handler) as server:
            self.address = f"http://127.0.0.1:{server.server_port}" + HOOK
            thread = threading.Thread(target=server.serve_forever, daemon=True)
            thread.start()
            try:
                yield self
            finally:
                server.shutdown()
                thread.join()

    def take(self, kind, resource):
        while True:
            for index, (raw, signature) in enumerate(self.pending):
                event = json.loads(raw)
                if event["type"] == kind and event["data"]["object"]["id"] == resource:
                    self.pending.pop(index)
                    check(event["livemode"] is False and event["api_version"] == VERSION,
                          "CLI snapshot version or test mode differs from the API pin.")
                    return event["id"], raw, signature
            try:
                self.pending.append(self.inbox.get(timeout=25))
            except queue.Empty:
                raise CheckFailed("Missing CLI event " + kind) from None
