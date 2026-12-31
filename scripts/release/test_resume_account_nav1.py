"""Synthetic checks for the one-run recovery, with no network or credentials."""
import json
import ssl
import unittest
from unittest.mock import Mock, patch

import resume_account_nav1 as resume
from bundle import ReleaseError


class ResumeTests(unittest.TestCase):
    def test_only_exact_frozen_operation(self):
        plan = {"receipt": resume.sha(b"signed")}
        state = {resume.LOCK: resume.OPERATION, resume.maintenance.PAGE: resume.maintenance.marker(resume.RELEASE),
                 resume.RECEIPT: b"signed", "app_offline.htm": resume.MARKER, "release-readonly.flag": resume.MARKER}
        site = Mock()
        site.read.side_effect = state.__getitem__
        dirs = dict(api=site, web=site)
        resume.checked_pair(dirs, plan)
        for key in state:
            with self.subTest(key=key), patch.dict(state, {key:b"foreign"}):
                with self.assertRaises(ReleaseError):
                    resume.checked_pair(dirs, plan)
        site.put.assert_not_called()
        site.remove_marker.assert_not_called()

    def test_mixed_files_and_iis(self):
        old = {"index.html":"a", "web.config":"c"}
        for actual in ("a","b"):
            resume.admissible("web","index.html",actual,old,"b",{})
        resume.admissible("web","main-new.js",None,old,"d",{})
        for name, actual, desired, retained in (("index.html","x","b",{}),("index.html",None,"b",{}),
               ("web.config","c","x",{}),("main-new.js","x","d",{}),("main-new.js",None,"d",{"main-new.js":"d"})):
            with self.subTest(name=name), self.assertRaises(ReleaseError):
                resume.admissible("web",name,actual,old,desired,retained)

    def test_foreign_inventory(self):
        item = dict(release=resume.RELEASE, target=resume.TARGET.marker("web"), files={"index.html":"a"})
        plan = {"previous":{"web":{"inventory":resume.sha(b"old")}}}
        resume.check_record("web",b"old",item["files"],plan)
        resume.check_record("web",json.dumps(item).encode(),item["files"],plan)
        for change in (dict(release="foreign"),dict(target="Production/web"),dict(files={"index.html":"x"})):
            with self.assertRaises(ReleaseError):
                resume.check_record("web",json.dumps({**item,**change}).encode(),item["files"],plan)

    def test_interrupted_reads_are_not_appended(self):
        def read(_, path, output):
            output.write(b"content")
            if not attempts:
                attempts.append(path)
                raise ssl.SSLError("synthetic")
        attempts = []
        with patch.object(resume.Remote,"__init__",return_value=None), patch.object(resume.Remote,"close"), \
             patch.object(resume.Remote,"read",read), patch.object(resume.time,"sleep"):
            output = resume.io.BytesIO()
            resume.Reader({}).read("file",output)
            self.assertEqual(output.getvalue(),b"content")
            self.assertIs(resume.Reader.store, resume.Remote.store)

    def test_control_cannot_install_different_run(self):
        with self.assertRaises(ReleaseError):
            resume.resume({"RESUME_BINDING":"{}", "GITHUB_REPOSITORY":"foreign"},None)
