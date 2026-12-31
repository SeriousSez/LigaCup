"""Synthetic checks for the one-run recovery, with no network or credentials."""
import json
import ssl
import unittest
import base64
import zlib
from contextlib import ExitStack, chdir
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import Mock, patch

import resume_account_nav1 as resume
from bundle import ReleaseError
from test_release import LocalFiles


class ResumeTests(unittest.TestCase):
    def test_partial_rollback_to_verified_pair(self):
        r = resume
        with TemporaryDirectory() as work, chdir(work), ExitStack() as stack:
            root = Path.cwd()
            tree = root / "payload"
            host = root / "fixture"
            (root / "incident").mkdir()
            original = "a"*40 + "-1-1"
            binding = {"control":"b"*40}
            env = dict(JWT_KEY="test"*12, GITHUB_REPOSITORY="SeriousSez/LigaCup",
                       GITHUB_REF="refs/heads/feature/ligacup-2.0", GITHUB_EVENT_NAME="workflow_dispatch",
                       PRODUCTION_ENABLED="false", STAGING_ENABLED="true", APPROVED_STAGING_COMMIT=r.CANDIDATE,
                       GITHUB_SHA=binding["control"], REQUESTED=r.RELEASE, GITHUB_RUN_ATTEMPT="1",
                       GITHUB_RUN_ID="300", STAGING_GATE_KEY="synthetic")
            previous = {}
            for part in r.PARTS:
                target = host / r.TARGET.roots[part][1:]
                target.mkdir(parents=True)
                (tree/part).mkdir(parents=True)
                files = {"web.config":b"<configuration/>","release-id.txt":original.encode()}
                files.update({r.MAIL:b"old", "LigaCup.API.dll":b"old"} if part=="api" else {"index.html":b"old"})
                for name, value in files.items():
                    (target/name).write_bytes(value)
                    (tree/part/name).write_bytes(value if name=="web.config" else b"candidate")
                (target/"ligacup-target.txt").write_text(r.TARGET.marker(part))
                raw = r.canonical(dict(release=original,target=r.TARGET.marker(part),
                                       files={n:r.sha(v) for n,v in files.items()}))
                (target/r.RECORD).write_bytes(raw)
                previous[part] = dict(inventory=r.sha(raw),release=original)
                binding[part] = base64.b64encode(zlib.compress(raw)).decode()
            api, web = host/"staging.api", host/"staging"
            (api/"LigaCup.API.dll").write_bytes(b"candidate")
            for marker in ("app_offline.htm","release-readonly.flag"):
                (api/marker).write_bytes(r.MARKER)
            (web/r.LOCK).write_bytes(r.OPERATION)
            (web/r.maintenance.PAGE).write_bytes(r.maintenance.marker(r.RELEASE))
            signed = r.installed.sign(dict(environment="Staging",database=r.TARGET.database,smoke="passed",
                components=previous,retained={},history=r.rr.HISTORY), env)
            (web/r.RECEIPT).write_bytes(signed)
            plan = dict(previous=previous,receipt=r.sha(signed),retained={},contract="c"*64,candidate=r.CANDIDATE,
                        mode="full",pending=[],externalJobsOnly=False,history=r.rr.HISTORY)
            failure = dict(phase="verifying",candidate=r.CANDIDATE,baseline=plan,smoke="not certified",seconds={})
            (root/"incident/evidence.json").write_bytes(r.canonical(failure))
            (root/"incident/recovery.age").write_bytes(b"local")
            env["RESUME_BINDING"]=json.dumps(binding)
            manifest = dict(release=r.RELEASE,contract=plan["contract"],migrations=r.rr.HISTORY,
                            archives={p:"d"*64 for p in r.PARTS})
            stack.enter_context(patch.object(r,"BACKUP",r.sha(b"local")))
            stack.enter_context(patch.object(r,"PLAN",r.sha(r.canonical(plan))))
            stack.enter_context(patch.object(r,"Reader",side_effect=lambda e:LocalFiles(host)))
            for obj, name, output in [(r.bundle,"verify",manifest),(r.deploy,"validate",None),
                    (r.deploy,"overlays",None),(r.deploy,"get",(503,r.MARKER,{})),
                    (r,"frozen_receipt",dict(environment="Staging",database=r.TARGET.database)),
                    (r,"sealed_mail",None),(r.deploy,"smoke",None),(r.rollout,"verify_job_freeze",None),
                    (r.rollout.Rollout,"verify_pair",None),(r.maintenance,"probe",None),(r.maintenance,"check_idle",None)]:
                stack.enter_context(patch.object(obj,name,return_value=output))
            r.resume(env,tree)
            self.assertEqual((web/"index.html").read_bytes(),b"candidate")
            self.assertEqual(r.installed.decode((web/r.RECEIPT).read_bytes(),env)["smoke"],"passed")
            for path in (web/r.LOCK,web/r.maintenance.PAGE,api/"app_offline.htm",api/"release-readonly.flag"):
                self.assertFalse(path.exists())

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
