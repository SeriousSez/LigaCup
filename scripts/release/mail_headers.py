"""Manually dispatched, read-only inspection of specific staging deliveries. Never fetch message bodies."""
import imaplib
import json
import os
import re
import ssl
import sys
from email import policy
from email.parser import BytesHeaderParser
from email.utils import parseaddr

DOMAIN = "ligacupfodbold.dk"
ACCOUNT = "info@" + DOMAIN
FIELDS = "(BODYSTRUCTURE BODY.PEEK[HEADER.FIELDS (MESSAGE-ID FROM TO REPLY-TO RETURN-PATH DKIM-SIGNATURE AUTHENTICATION-RESULTS RECEIVED-SPF)])"


def identifiers(value):
    if not re.fullmatch(r"[a-f0-9]{32}(,[a-f0-9]{32}){0,2}", value):
        raise ValueError()
    return [f"<liga-staging-{item}@{DOMAIN}>" for item in value.split(",")]


def inspect(client, identifier):
    status, hits = client.uid("SEARCH", None, "HEADER", "Message-ID", '"' + identifier + '"',
                              "FROM", ACCOUNT, "TO", ACCOUNT)
    if status != "OK":
        raise RuntimeError()
    if not hits[0]:
        return None
    if not re.fullmatch(rb"[0-9]+", hits[0]):
        raise ValueError()
    status, data = client.uid("FETCH", hits[0], FIELDS)
    if status != "OK":
        raise RuntimeError()
    (structure, raw), = [v for v in data if isinstance(v, tuple)]
    msg = BytesHeaderParser(policy=policy.default).parsebytes(raw)
    name, sender = parseaddr(str(msg["From"]))
    if (str(msg["Message-ID"]) != identifier or sender.lower() != ACCOUNT or
            parseaddr(str(msg["To"]))[1].lower() != ACCOUNT):
        raise ValueError()
    auth = str(msg.get("Authentication-Results", "")).lower()
    dkim = str(msg.get("DKIM-Signature", "")).lower()

    def verdict(method):
        match = re.search(r"\b" + method + r"\s*=\s*(pass|fail|softfail|neutral|none|temperror|permerror|policy)\b", auth)
        return match[1] if match else "unreported"

    spf = re.match(r"(pass|fail|softfail|neutral|none|temperror|permerror)\b", str(msg.get("Received-SPF", "")).lower())
    selector = re.search(r"\bs=(simplycom[12])(?:;|\s|$)", dkim)
    mime = structure.upper()
    return dict(displayNameMatches=name == "LIGA CUP", fromMatches=True,
                reply="from" if not msg["Reply-To"] else "explicit",
                envelopeAligned=parseaddr(str(msg.get("Return-Path", "")))[1].lower().endswith("@" + DOMAIN),
                dkimAligned=bool(re.search(r"\bd=" + re.escape(DOMAIN) + r"(?:;|\s|$)", dkim)),
                selector=selector[1] if selector else "unreported",
                spf=verdict("spf"), receivedSpf=spf[1] if spf else "unreported",
                dkim=verdict("dkim"), dmarc=verdict("dmarc"),
                text=b'"TEXT" "PLAIN"' in mime, html=b'"TEXT" "HTML"' in mime,
                alternative=b'"ALTERNATIVE"' in mime)


def review(client, ids):
    results = [None] * len(ids)
    for folder in ("INBOX", "Junk", "Spam", "INBOX.Spam", "INBOX.Junk"):
        if all(results):
            break
        if client.select(folder, readonly=True)[0] != "OK":
            continue
        for index, identifier in enumerate(ids):
            if results[index] is None:
                found = inspect(client, identifier)
                if found:
                    results[index] = dict(folder=folder, **found)
    return [item or dict(folder="unconfirmed") for item in results]


def main():
    ids = identifiers(os.environ["REVIEW_IDS"])
    with imaplib.IMAP4_SSL("mail.simply.com", 993, ssl_context=ssl.create_default_context(), timeout=15) as client:
        client.login(ACCOUNT, os.environ.pop("MAIL_PASSWORD"))
        results = review(client, ids)
    print("Staging header evidence", json.dumps(results))
    if any(item["folder"] == "unconfirmed" for item in results):
        sys.exit("Not all selected messages were found.")


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        sys.exit("Header check unavailable (" + type(error).__name__ + ")")
