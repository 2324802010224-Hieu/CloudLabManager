import copy
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "gitops"))
import render as renderer
from render import render, validate

ENV = dict(classId="class-01", labId="a" * 32, studentRef="student-001", identityRef="student-001",
           quotaProfile="standard", expiresAt="2027-05-20T10:00:00Z", lifecycle="Active",
           retentionPolicy="Delete", template="basics", cpu=500, memory=512, storage=1024, pods=4)


class GitOpsTests(unittest.TestCase):
    def test_five_templates(self):
        for template in ("basics", "web", "resources", "security", "storage"):
            parts = [json.loads(x) for x in render({**ENV, "template": template}).split("\n---\n")]
            kinds = {r["kind"]: r for r in parts}
            self.assertGreaterEqual(kinds.keys(), {"Namespace", "ResourceQuota", "NetworkPolicy",
                                                   "RoleBinding", "Deployment", "Service"})
            self.assertEqual(kinds["Namespace"]["metadata"]["annotations"]
                             ["argocd.argoproj.io/sync-options"], "Prune=confirm")
            if template == "storage":
                self.assertIn("PersistentVolumeClaim", kinds)
            if template == "web":
                self.assertIn("ConfigMap", kinds)

    def test_retirement(self):
        out = render({**ENV, "lifecycle": "Retiring"})
        self.assertNotIn('"kind": "RoleBinding"', out)
        self.assertIn('"replicas": 0', out)
        self.assertEqual(render({**ENV, "lifecycle": "Purging"}), "")

    def test_invalid_values(self):
        for k, v in (("cpu", -1), ("pods", True), ("labId", "../outside"), ("expiresAt", "nowZ")):
            with self.assertRaises(ValueError):
                validate({**ENV, k: v})
        with self.assertRaises(ValueError):
            validate({**ENV, "other": 1})

    def test_stable_render(self):
        self.assertEqual(render(ENV), render(copy.deepcopy(ENV)))

    def test_tombstone_cannot_be_removed_or_reactivated(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            root = repo / "gitops"
            declarations = root / "environments" / ENV["classId"]
            manifests = root / "classes" / ENV["classId"]
            declarations.mkdir(parents=True)
            manifests.mkdir(parents=True)
            declaration = declarations / (ENV["labId"] + ".yaml")
            declaration.write_text(json.dumps({**ENV, "lifecycle": "Retired"}), encoding="utf-8")
            (manifests / "anchor.yaml").write_text(renderer.anchor(ENV["classId"]), encoding="utf-8")

            def git(*args):
                return subprocess.check_output(["git", *args], cwd=repo, text=True).strip()

            git("init", "-q")
            git("add", ".")
            git("-c", "user.email=cloudlab-test@example.invalid", "-c", "user.name=CloudLab test",
                "commit", "-qm", "Retired tombstone")
            with patch.object(renderer, "ROOT", root):
                base = git("rev-parse", "HEAD")
                renderer.inspect(base)
                declaration.write_text(json.dumps(ENV), encoding="utf-8")
                manifest = manifests / declaration.name
                manifest.write_text(render(ENV), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "forbidden lifecycle"):
                    renderer.inspect(base)
                declaration.unlink()
                manifest.unlink()
                (manifests / "anchor.yaml").unlink()
                with self.assertRaisesRegex(ValueError, "declarations cannot be removed"):
                    renderer.inspect(base)


if __name__ == "__main__":
    unittest.main()
