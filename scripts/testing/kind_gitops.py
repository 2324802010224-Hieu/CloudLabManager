"""End-to-end Git → Argo CD → Kind verification on the project cluster only."""
import argparse
from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import uuid

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "gitops"))
from render import anchor, namespace, render

CONTEXT = "kind-cloudlab"
REFRESH_ANNOTATION = "argocd.argoproj.io/refresh"


def run(*args, cwd=None, data=None, check=True):
    result = subprocess.run(args, input=data, stdout=subprocess.PIPE,
                            stderr=subprocess.STDOUT, cwd=cwd, check=False)
    out = result.stdout.decode("utf-8", "replace")
    if check and result.returncode:
        raise RuntimeError(f"{args[:5]}: {out}")
    return result.returncode, out


def kube(*args, **options):
    return run("kubectl", "--context", CONTEXT, *args, **options)


def apply(value):
    kube("apply", "-f", "-", data=value.encode())


def wait_for(description, check, timeout=210):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        if check():
            print("PASS", description, flush=True)
            return
        time.sleep(4)
    raise RuntimeError(f"timed out: {description}")


def assert_call(label, *args, allowed=True, data=None, expected=None):
    code, out = kube(*args, data=data, check=False)
    if (code == 0) != allowed or (expected and expected.lower() not in out.lower()):
        raise RuntimeError(f"{label}: {out}")
    print("PASS", label, flush=True)


def probe_pod(name, ns, target):
    return {"apiVersion": "v1", "kind": "Pod", "metadata": {"name": name, "namespace": ns},
            "spec": {"restartPolicy": "Never", "automountServiceAccountToken": False,
                     "securityContext": {"runAsNonRoot": True, "runAsUser": 101,
                                         "seccompProfile": {"type": "RuntimeDefault"}},
                     "containers": [{"name": "probe", "image": "nginxinc/nginx-unprivileged:1.28-alpine",
                                     "command": ["/bin/sh", "-c", "wget -T 3 -qO- " + target],
                                     "securityContext": {"allowPrivilegeEscalation": False,
                                                         "capabilities": {"drop": ["ALL"]}}}]}}


def exercise(directory):
    tag = uuid.uuid4().hex[:9]
    class_id = "test-" + tag
    service = "git-" + tag
    app = "cloudlab-" + class_id
    base = Path(directory)
    work = base / "work"
    bare = base / "bare"
    work.mkdir()
    run("git", "init", "-b", "main", cwd=work)
    run("git", "init", "--bare", str(bare))
    run("git", "config", "user.name", "CloudLab integration test", cwd=work)
    run("git", "config", "user.email", "cloudlab-test@example.invalid", cwd=work)
    apply(json.dumps({"apiVersion": "apps/v1", "kind": "Deployment",
                      "metadata": {"name": service, "namespace": "cloudlab-system"},
                      "spec": {"selector": {"matchLabels": {"app": service}},
                               "template": {"metadata": {"labels": {"app": service}},
                                            "spec": {"containers": [{"name": "git", "image": "cloudlab-kind-git:local",
                                                                    "imagePullPolicy": "Never",
                                                                    "command": ["git", "daemon", "--reuseaddr",
                                                                                "--verbose", "--export-all",
                                                                                "--base-path=/tmp", "/tmp"]}]}}}}))
    kube("-n", "cloudlab-system", "expose", "deployment", service, "--port=9418")
    kube("-n", "cloudlab-system", "rollout", "status", "deployment/" + service, "--timeout=55s")
    kube("-n", "cloudlab-system", "exec", "deployment/" + service, "--",
         "mkdir", "-p", "/tmp/repository.git")

    labs = [dict(classId=class_id, labId=uuid.uuid4().hex, studentRef=f"sv-test-{i}",
                 identityRef=f"student-test-{tag}-{i}", quotaProfile="standard",
                 expiresAt=(datetime.now(timezone.utc) + timedelta(hours=1)).isoformat(timespec="seconds").replace("+00:00", "Z"),
                 lifecycle="Active", retentionPolicy="Delete", template="basics" if i == 1 else "storage", cpu=500, memory=512,
                 storage=1024, pods=5) for i in (1, 2)]
    decl = work / "gitops" / "environments" / class_id
    manifests = work / "gitops" / "classes" / class_id
    decl.mkdir(parents=True)
    manifests.mkdir(parents=True)
    (manifests / "anchor.yaml").write_text(anchor(class_id), encoding="utf-8")

    def revision(label):
        for env in labs:
            (decl / (env["labId"] + ".yaml")).write_text(json.dumps(env), encoding="utf-8")
            path = manifests / (env["labId"] + ".yaml")
            output = render(env)
            if output:
                path.write_text(output, encoding="utf-8")
            else:
                path.unlink(missing_ok=True)
        run("git", "add", ".", cwd=work)
        run("git", "commit", "-m", label, cwd=work)
        run("git", "push", str(bare), "main", cwd=work)
        run("git", "--git-dir=" + str(bare), "symbolic-ref", "HEAD", "refs/heads/main")
        run("git", "--git-dir=" + str(bare), "update-server-info")
        import io
        import tarfile
        archive = io.BytesIO()
        with tarfile.open(fileobj=archive, mode="w") as stream:
            stream.add(bare, arcname=".")
        kube("-n", "cloudlab-system", "exec", "-i", "deployment/" + service, "--",
             "tar", "-xf", "-", "-C", "/tmp/repository.git", data=archive.getvalue())
        return run("git", "rev-parse", "HEAD", cwd=work)[1].strip()

    try:
        active_sha = revision("Active")
        source = f"git://{service}.cloudlab-system.svc.cluster.local/repository.git"
        raw = (ROOT / "gitops/applications/classes.yaml.tmpl").read_text(encoding="utf-8")
        raw = raw.replace("cloudlab-classes", class_id).replace("__GITOPS_URL__", source).replace("__GITOPS_BRANCH__", "main")
        apply(raw)
        kube("-n", "argocd", "annotate", "applicationset", class_id, "argocd.argoproj.io/application-set-refresh=true", "--overwrite")

        def app_synced(sha, *, refresh_finished=False):
            code, out = kube("-n", "argocd", "get", "application", app, "-o", "json",
                             "--request-timeout=12s", check=False)
            if code:
                return False
            application = json.loads(out)
            sync = application.get("status", {}).get("sync", {})
            annotations = application.get("metadata", {}).get("annotations", {})
            return (sync.get("revision") == sha and sync.get("status") == "Synced"
                    and (not refresh_finished or REFRESH_ANNOTATION not in annotations))

        def refresh():
            kube("-n", "argocd", "annotate", "application", app, REFRESH_ANNOTATION + "=hard",
                 "--overwrite", "--request-timeout=12s")

        wait_for("Argo CD synced the Active commit", lambda: app_synced(active_sha))
        first, second = map(namespace, labs)
        for ns in (first, second):
            kube("-n", ns, "rollout", "status", "deployment/cloudlab-sample", "--timeout=130s")
        print("PASS workloads Ready", flush=True)
        bound = kube("-n", second, "get", "pvc", "cloudlab-storage",
                     "-o", "jsonpath={.status.phase}{' '}{.spec.volumeName}")[1].strip().split()
        if len(bound) != 2 or bound[0] != "Bound":
            raise RuntimeError("Storage sample did not bind its PVC: " + " ".join(bound))
        volume = bound[1]
        print("PASS Storage template PVC bound", flush=True)
        student = labs[0]["identityRef"]
        assert_call("own namespace allowed", "--as", student, "-n", first, "get", "pods")
        assert_call("cross-namespace RBAC denied", "--as", student, "-n", second, "get", "pods",
                    allowed=False, expected="forbidden")
        assert_call("secret read denied", "--as", student, "-n", first, "get", "secrets",
                    allowed=False, expected="forbidden")
        assert_call("quota edit denied", "--as", student, "-n", first, "patch", "resourcequota", "cloudlab-quota",
                    "--type", "merge", "-p", '{"spec":{"hard":{"pods":"999"}}}', allowed=False, expected="forbidden")
        own_ip = kube("-n", first, "get", "svc", "cloudlab-sample", "-o", "jsonpath={.spec.clusterIP}")[1].strip()
        peer_ip = kube("-n", second, "get", "svc", "cloudlab-sample", "-o", "jsonpath={.spec.clusterIP}")[1].strip()
        for name, ip, expected in (("same-ns", own_ip, "Succeeded"), ("cross-ns", peer_ip, "Failed")):
            pod = probe_pod(name, first, f"http://{ip}:8080/")
            assert_call("create " + name + " network probe", "--as", student, "create", "-f", "-", data=json.dumps(pod).encode())
            wait_for("NetworkPolicy " + name,
                     lambda: kube("-n", first, "get", "pod", name, "-o", "jsonpath={.status.phase}", check=False)[1].strip() == expected)
            if name == "cross-ns":
                logs = kube("-n", first, "logs", name)[1]
                if "timed out" not in logs.lower():
                    raise RuntimeError("Cross-namespace probe failed without a network timeout: " + logs)
        excessive = probe_pod("quota-check", first, f"http://{own_ip}:8080/")
        excessive["spec"]["containers"][0]["resources"] = {"requests": {"cpu": "700m"}, "limits": {"cpu": "700m"}}
        assert_call("CPU quota denied", "--as", student, "create", "--dry-run=server", "-f", "-",
                    data=json.dumps(excessive).encode(), allowed=False, expected="exceeded quota")
        excessive["spec"]["containers"][0]["resources"] = {"requests": {"memory": "800Mi"}, "limits": {"memory": "800Mi"}}
        assert_call("RAM quota denied", "--as", student, "create", "--dry-run=server", "-f", "-",
                    data=json.dumps(excessive).encode(), allowed=False, expected="exceeded quota")
        privileged = probe_pod("privileged-check", first, f"http://{own_ip}:8080/")
        privileged["spec"]["containers"][0]["securityContext"].update(
            privileged=True, allowPrivilegeEscalation=True)
        assert_call("Pod Security denied privileged workload", "--as", student, "create", "--dry-run=server", "-f", "-",
                    data=json.dumps(privileged).encode(), allowed=False, expected="violates podsecurity")
        for lab in labs:
            lab["lifecycle"] = "Retiring"
        retiring_sha = revision("Retiring")
        refresh()
        wait_for("Argo CD synced the Retiring commit", lambda: app_synced(retiring_sha))
        assert_call("access after revocation denied", "--as", student, "-n", first, "get", "pods",
                    allowed=False, expected="forbidden")
        for lab in labs:
            lab["lifecycle"] = "Purging"
        purging_sha = revision("Purging")
        refresh()
        wait_for("Argo CD observed Purging revision before approval", lambda:
                 kube("-n", "argocd", "get", "application", app, "-o", "jsonpath={.status.sync.revision}")[1].strip() == purging_sha)
        kube("-n", "argocd", "annotate", "application", app,
             "argocd.argoproj.io/deletion-approved=" + datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z"),
             "--overwrite")
        refresh()
        wait_for("Namespaces pruned after approval", lambda: all(
            kube("get", "namespace", ns, "--ignore-not-found", "-o", "name")[1].strip() == "" for ns in (first, second)))
        wait_for("Storage PV removed", lambda:
                 kube("get", "pv", volume, "--ignore-not-found", "-o", "name")[1].strip() == "")
        for lab in labs:
            lab["lifecycle"] = "Retired"
        retired_sha = revision("Retired tombstones")
        refresh()
        wait_for("Argo CD synced Retired", lambda: app_synced(retired_sha, refresh_finished=True))
        for cycle in range(1, 4):
            refresh()
            wait_for(f"Argo CD completed hard refresh {cycle}/3 at the Retired revision",
                     lambda: app_synced(retired_sha, refresh_finished=True))
            for kind, name in (("namespace", first), ("namespace", second), ("pv", volume)):
                if kube("get", kind, name, "--ignore-not-found", "-o", "name",
                        "--request-timeout=12s")[1].strip():
                    raise RuntimeError(f"{kind} {name} reappeared after refresh {cycle}/3")
            kube("-n", "cloudlab-system", "get", "configmap", "cloudlab-class-" + class_id,
                 "--request-timeout=12s")
            print(f"PASS refresh {cycle}/3: namespaces and PV absent; class anchor present", flush=True)
        print("PASS no namespace recreation across three refreshes", flush=True)
    except Exception:
        print("Test resources retained for diagnosis:", class_id, app, *(namespace(lab) for lab in labs), flush=True)
        raise
    else:
        kube("-n", "argocd", "delete", "applicationset", class_id, "--ignore-not-found")
        kube("-n", "argocd", "delete", "application", app, "--ignore-not-found")
        kube("-n", "argocd", "delete", "appproject", class_id, "--ignore-not-found")
        kube("-n", "cloudlab-system", "delete", "deployment,service", service, "--ignore-not-found")
        kube("-n", "cloudlab-system", "delete", "configmap", "cloudlab-class-" + class_id, "--ignore-not-found")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", action="store_true", required=True)
    parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="cloudlab-kind-") as directory:
        exercise(directory)
