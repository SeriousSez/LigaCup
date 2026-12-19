import json
import unittest
from unittest.mock import Mock

import mail_headers


class MailHeaderTests(unittest.TestCase):
    def test_only_exact_ids_can_select_read_only_headers(self):
        for invalid in ("", "ALL", "a" * 64, "0" * 32 + "\r\n", ",".join(["0"*32]*4)):
            with self.assertRaises(ValueError):
                mail_headers.identifiers(invalid)
        ids = mail_headers.identifiers("1"*32)
        client = Mock()
        client.select.return_value = ("OK", [])
        raw = (f"From: LIGA CUP <{mail_headers.ACCOUNT}>\r\nTo: {mail_headers.ACCOUNT}\r\n"
               f"Message-ID: {ids[0]}\r\nDKIM-Signature: v=1; d={mail_headers.DOMAIN}; s=simplycom2; b=private\r\n"
               "Authentication-Results: mx.sample; spf=pass; dkim=pass; dmarc=pass\r\n\r\n").encode()
        client.uid.side_effect = [("OK", [b"23"]), ("OK", [(b'(("text" "plain")("text" "html") "alternative")', raw)])]
        result, = mail_headers.review(client, ids)
        client.select.assert_called_once_with("INBOX", readonly=True)
        self.assertIn('"' + ids[0] + '"', client.uid.call_args_list[0].args)
        self.assertIn("BODY.PEEK[HEADER.FIELDS", client.uid.call_args_list[1].args[2])
        self.assertEqual(result["selector"], "simplycom2")
        self.assertTrue(result["dkimAligned"] and result["html"] and result["text"] and result["alternative"])
        self.assertEqual(result["dmarc"], "pass")
        for value in (mail_headers.ACCOUNT, ids[0], "private"):
            self.assertNotIn(value, json.dumps(result))

    def test_no_fetch_on_missing_or_ambiguous_match(self):
        client = Mock()
        client.uid.return_value = ("OK", [b""])
        self.assertIsNone(mail_headers.inspect(client, "id"))
        client.uid.return_value = ("OK", [b"23 24"])
        with self.assertRaises(ValueError):
            mail_headers.inspect(client, "id")
        self.assertTrue(all(call.args[0] == "SEARCH" for call in client.uid.call_args_list))
