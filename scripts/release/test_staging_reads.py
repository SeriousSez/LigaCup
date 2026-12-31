"""Only transient staging reads can reconnect. No mutation is replayed."""
import ftplib
import io
import ssl
import unittest
from unittest.mock import Mock, patch

from bundle import ReleaseError
from transport import StagingRemote


class StagingReadTests(unittest.TestCase):
    def setUp(self):
        self.clients = [Mock() for _ in range(3)]
        self.open = patch("transport.ftplib.FTP_TLS", side_effect=self.clients).start()
        patch("transport.ssl.create_default_context").start()
        self.sleep = patch("transport.time.sleep").start()
        self.addCleanup(patch.stopall)
        self.remote = StagingRemote(dict(FTP_SERVER="staging.invalid", CONFIRMED_FTP_HOST="staging.invalid",
                                         FTP_USERNAME="test", FTP_PASSWORD="test"))

    def test_listing_reconnects_with_protected_data_channel(self):
        first, second, _ = self.clients
        first.mlsd.side_effect = ssl.SSLError()
        second.mlsd.return_value = [("asset", {"type": "file"})]
        self.assertEqual(self.remote.entries("/staging"), {"asset": "file"})
        first.close.assert_called_once()
        second.connect.assert_called_once_with("staging.invalid", 21)
        second.auth.assert_called_once()
        second.login.assert_called_once_with("test", "test")
        second.prot_p.assert_called_once()
        self.sleep.assert_called_once_with(2)

    def test_partial_download_never_reaches_hash_consumer(self):
        def partial(command, write):
            write(b"interrupted")
            raise EOFError()
        self.clients[0].retrbinary.side_effect = partial
        self.clients[1].retrbinary.side_effect = lambda command, write: write(b"complete")
        consumer = Mock()
        self.remote.read("/asset", consumer)
        consumer.write.assert_called_once_with(b"complete")

    def test_three_attempt_limit(self):
        for client in self.clients:
            client.mlsd.side_effect = ftplib.error_temp("421 unavailable")
        with self.assertRaises(ReleaseError):
            self.remote.entries("/staging")
        self.assertEqual(self.open.call_count, 3)
        self.assertEqual(self.sleep.call_count, 2)

    def test_invalid_metadata_fails_immediately(self):
        self.clients[0].mlsd.return_value = [("asset", {})]
        with self.assertRaises(ReleaseError):
            self.remote.entries("/staging")
        self.sleep.assert_not_called()

    def test_certificate_failure_is_final(self):
        self.clients[0].mlsd.side_effect = ssl.SSLCertVerificationError()
        with self.assertRaises(ReleaseError):
            self.remote.entries("/staging")
        self.sleep.assert_not_called()

    def test_writes_are_never_repeated(self):
        self.clients[0].storbinary.side_effect = ConnectionResetError()
        with self.assertRaises(ConnectionResetError):
            self.remote.store("/asset", io.BytesIO(b"content"))
        self.clients[0].storbinary.assert_called_once()
        self.assertEqual(self.open.call_count, 1)
