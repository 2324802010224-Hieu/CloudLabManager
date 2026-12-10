"""Render declarative YAML (JSON subset) and validate a GitOps working tree."""
import argparse
from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parent
SCHEMA = json.loads((ROOT / "schemas/environment.schema.json").read_text())
ORDER = ("Active", "Retiring", "Purging", "Retired")
IMAGE = "nginxinc/nginx-unprivileged:1.28-alpine"


def namespace(env):
    return "cl-" + env["labId"]


def validate(env):
    if not isinstance(env, dict) or set(env) != set(SCHEMA["required"]):
        raise ValueError("environment fields differ from the schema")
    for key, field in SCHEMA["properties"].items():
        value = env[key]
        if field.get("type") == "string" and (
            not isinstance(value, str) or not re.fullmatch(field["pattern"], value)
        ):
            raise ValueError(f"invalid {key}")
        if field.get("type") == "integer" and (
            type(value) is not int or not field["minimum"] <= value <= field["maximum"]
        ):
            raise ValueError(f"invalid {key}")
        if "enum" in field and value not in field["enum"]:
            raise ValueError(f"invalid {key}")
    datetime.fromisoformat(env["expiresAt"])


def render(env):
    validate(env)
    if env["lifecycle"] in ("Purging", "Retired"):
        return ""
    ns = namespace(env)
    label = {"app": "cloudlab-sample"}
    common = {"cloudlab.io/lab-id": env["labId"], "cloudlab.io/class": env["classId"]}

    def obj(api, kind, name, body, wave="0", cluster=False):
        meta = {"name": name, "labels": common,
                "annotations": {"argocd.argoproj.io/sync-wave": wave}}
        if cluster:
            meta["annotations"]["argocd.argoproj.io/sync-options"] = "Prune=confirm"
        else:
            meta["namespace"] = ns
        return {"apiVersion": api, "kind": kind, "metadata": meta, **body}

    selector = {"matchLabels": label}
    requests = {"cpu": "50m", "memory": "32Mi"}
    limits = {"cpu": "100m", "memory": "64Mi"}
    quota = {"requests.cpu": f'{env["cpu"]}m', "limits.cpu": f'{env["cpu"]}m',
             "requests.memory": f'{env["memory"]}Mi', "limits.memory": f'{env["memory"]}Mi',
             "requests.storage": f'{env["storage"]}Mi', "persistentvolumeclaims": "2",
             "pods": str(env["pods"]), "services": "4", "services.loadbalancers": "0",
             "services.nodeports": "0", "count/deployments.apps": "5", "count/jobs.batch": "5",
             "count/configmaps": "10"}
    rules = [
        {"apiGroups": [""], "resources": ["pods", "pods/log", "services", "configmaps",
         "persistentvolumeclaims"], "verbs": ["get", "list", "watch"]},
        {"apiGroups": [""], "resources": ["pods", "services", "configmaps", "persistentvolumeclaims"],
         "verbs": ["create", "update", "patch", "delete"]},
        {"apiGroups": ["apps"], "resources": ["deployments"],
         "verbs": ["get", "list", "watch", "create", "update", "patch", "delete"]},
        {"apiGroups": ["batch"], "resources": ["jobs"],
         "verbs": ["get", "list", "watch", "create", "delete"]},
        {"apiGroups": [""], "resources": ["resourcequotas", "limitranges"], "verbs": ["get", "list"]},
        {"apiGroups": ["networking.k8s.io"], "resources": ["networkpolicies"], "verbs": ["get", "list"]},
        {"apiGroups": ["rbac.authorization.k8s.io"], "resources": ["roles", "rolebindings"],
         "verbs": ["get", "list"]},
    ]
    ns_obj = obj("v1", "Namespace", ns, {}, "-3", True)
    ns_obj["metadata"]["labels"] = {**common, "cloudlab.io/managed": "true",
                                    "pod-security.kubernetes.io/enforce": "restricted"}
    pod = {
        "automountServiceAccountToken": False,
        "securityContext": {"runAsNonRoot": True, "runAsUser": 101,
                            "seccompProfile": {"type": "RuntimeDefault"}},
        "containers": [{
            "name": "web", "image": IMAGE, "ports": [{"containerPort": 8080}],
            "resources": {"requests": requests, "limits": limits},
            "readinessProbe": {"httpGet": {"path": "/", "port": 8080}},
            "securityContext": {"allowPrivilegeEscalation": False, "capabilities": {"drop": ["ALL"]}},
        }],
    }
    objects = [
        ns_obj,
        obj("v1", "ResourceQuota", "cloudlab-quota", {"spec": {"hard": quota}}, "-2"),
        obj("v1", "LimitRange", "cloudlab-limits", {"spec": {"limits": [
            {"type": "Container", "defaultRequest": requests, "default": limits}]}}, "-2"),
        obj("networking.k8s.io/v1", "NetworkPolicy", "cloudlab-isolation", {"spec": {
            "podSelector": {}, "policyTypes": ["Ingress", "Egress"],
            "ingress": [{"from": [{"podSelector": {}}]}],
            "egress": [{"to": [{"podSelector": {}}]}, {"to": [
                {"namespaceSelector": {"matchLabels": {"kubernetes.io/metadata.name": "kube-system"}},
                 "podSelector": {"matchLabels": {"k8s-app": "kube-dns"}}}],
                "ports": [{"protocol": x, "port": 53} for x in ("UDP", "TCP")]}]}}, "-2"),
        obj("rbac.authorization.k8s.io/v1", "Role", "cloudlab-student", {"rules": rules}, "-2"),
    ]
    if env["lifecycle"] == "Active":
        objects.append(obj("rbac.authorization.k8s.io/v1", "RoleBinding", "cloudlab-student", {
            "roleRef": {"apiGroup": "rbac.authorization.k8s.io", "kind": "Role", "name": "cloudlab-student"},
            "subjects": [{"apiGroup": "rbac.authorization.k8s.io", "kind": "User",
                          "name": env["identityRef"]}]}, "-1"))
    if env["template"] == "web":
        objects.append(obj("v1", "ConfigMap", "cloudlab-web", {"data": {
            "index.html": "<h1>CloudLab Manager</h1><p>Kubernetes Web Application</p>"}}))
        pod["volumes"] = [{"name": "site", "configMap": {"name": "cloudlab-web"}}]
        pod["containers"][0]["volumeMounts"] = [{"name": "site", "mountPath": "/usr/share/nginx/html"}]
    if env["template"] == "storage":
        objects.append(obj("v1", "PersistentVolumeClaim", "cloudlab-storage", {"spec": {
            "accessModes": ["ReadWriteOnce"], "resources": {"requests": {"storage": "1Gi"}}}}))
        pod["volumes"] = [{"name": "lab-data", "persistentVolumeClaim": {"claimName": "cloudlab-storage"}}]
        pod["containers"][0]["volumeMounts"] = [{"name": "lab-data", "mountPath": "/var/cache/nginx"}]
        pod["securityContext"]["fsGroup"] = 101
    objects.append(obj("apps/v1", "Deployment", "cloudlab-sample", {"spec": {
        "replicas": int(env["lifecycle"] == "Active"), "selector": selector,
        "strategy": {"type": "Recreate"},
        "template": {"metadata": {"labels": label}, "spec": pod}}}))
    objects.append(obj("v1", "Service", "cloudlab-sample", {"spec": {
        "type": "ClusterIP", "selector": label, "ports": [{"port": 8080, "targetPort": 8080}]}}))
    return "\n---\n".join(json.dumps(item, ensure_ascii=False, indent=2) for item in objects) + "\n"


def anchor(class_id):
    return json.dumps({"apiVersion": "v1", "kind": "ConfigMap", "metadata": {
        "name": "cloudlab-class-" + class_id, "namespace": "cloudlab-system"},
        "data": {"classId": class_id}}, indent=2) + "\n"


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT.parent, text=True, encoding="utf-8")


def inspect(base=None, transition_limit=50):
    current = {}
    expected = {}
    students = set()
    for path in sorted((ROOT / "environments").glob("**/*.yaml")):
        env = json.loads(path.read_text(encoding="utf-8"))
        spec = render(env)
        lab = env["labId"]
        if path != ROOT / "environments" / env["classId"] / (lab + ".yaml") or lab in current:
            raise ValueError(f"duplicate LabId or wrong path: {path}")
        current[lab] = env
        key = (env["classId"], env["studentRef"])
        if env["lifecycle"] in ("Active", "Retiring", "Purging"):
            if key in students:
                raise ValueError(f"duplicate active student in class: {key}")
            students.add(key)
        directory = ROOT / "classes" / env["classId"]
        expected[directory / "anchor.yaml"] = json.loads(anchor(env["classId"]))
        if spec:
            expected[directory / (lab + ".yaml")] = [json.loads(x) for x in spec.split("\n---\n")]
    actual = set((ROOT / "classes").glob("**/*"))
    if [path for path in actual if path.is_file() and path.suffix != ".yaml"]:
        raise ValueError("unexpected file under gitops/classes")
    if set(expected) != {path for path in actual if path.is_file()}:
        raise ValueError("rendered class files differ from declarations")
    for path, item in expected.items():
        raw = path.read_text(encoding="utf-8")
        decoded = [json.loads(x) for x in raw.split("\n---\n")] if isinstance(item, list) else json.loads(raw)
        if decoded != item:
            raise ValueError(f"manifest differs from renderer: {path}")
    if not base:
        return
    old = {}
    for path in git("ls-tree", "-r", "--name-only", base, "--", "gitops/environments").splitlines():
        if not path.endswith(".yaml"):
            continue
        env = json.loads(git("show", f"{base}:{path}"))
        old[env["labId"]] = env
    changed = 0
    now = datetime.now(timezone.utc)
    for lab, env in current.items():
        previous = old.get(lab)
        if previous == env:
            continue
        changed += 1
        if previous:
            stage = ORDER.index(env["lifecycle"]) - ORDER.index(previous["lifecycle"])
            immutable = set(env) - {"expiresAt", "lifecycle"}
            expiry_changed = env["expiresAt"] != previous["expiresAt"]
            if any(env[k] != previous[k] for k in immutable) or stage not in (0, 1):
                raise ValueError(f"forbidden lifecycle or immutable field change: {lab}")
            if expiry_changed and (stage or env["lifecycle"] != "Active"):
                raise ValueError(f"expiry can only change during Active: {lab}")
        elif env["lifecycle"] != "Active":
            raise ValueError(f"new environment must be Active: {lab}")
        if (not previous or expiry_changed) and not (
            now < datetime.fromisoformat(env["expiresAt"]) <= now + timedelta(days=30)
        ):
            raise ValueError(f"expiry must be within 30 days: {lab}")
    if set(old) - set(current) or changed > transition_limit:
        raise ValueError("declarations cannot be removed and the batch size is limited")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=["render", "inspect", "anchor"])
    parser.add_argument("--base")
    parser.add_argument("--class-id")
    args = parser.parse_args()
    try:
        if args.action == "render":
            sys.stdout.write(render(json.load(sys.stdin)))
        elif args.action == "anchor":
            if not re.fullmatch(SCHEMA["properties"]["classId"]["pattern"], args.class_id or ""):
                raise ValueError("invalid class ID")
            sys.stdout.write(anchor(args.class_id))
        else:
            inspect(args.base)
    except (ValueError, OSError, subprocess.CalledProcessError) as exc:
        sys.exit(str(exc))
