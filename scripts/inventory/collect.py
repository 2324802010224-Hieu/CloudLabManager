"""Read Kubernetes and optional AWS evidence for one explicitly selected LabId."""
import argparse
from datetime import datetime, timezone
import json
from pathlib import Path
import re
import subprocess


def call(*args):
    return json.loads(subprocess.check_output(args, encoding="utf-8", timeout=45))


def collect(context, lab, region=None):
    ns = "cl-" + lab
    kube = ("kubectl", "--context", context, "--request-timeout=25s")
    namespace = subprocess.check_output((*kube, "get", "namespace", ns, "--ignore-not-found", "-o", "json"),
                                        encoding="utf-8", timeout=30).strip()
    items = json.loads(namespace) if namespace else None
    resources = {}
    if items:
        for name in ("pods", "deployments", "services", "persistentvolumeclaims", "rolebindings"):
            resources[name] = [row["metadata"]["name"] for row in
                               call(*kube, "-n", ns, "get", name, "-o", "json").get("items", [])]
    pvs = [dict(name=row["metadata"]["name"], spec=row["spec"], phase=row.get("status", {}).get("phase"))
           for row in call(*kube, "get", "pv", "-o", "json")["items"]
           if row["spec"].get("claimRef", {}).get("namespace") == ns]
    report = dict(at=datetime.now(timezone.utc).isoformat(), context=context, labId=lab, namespace=ns,
                  namespacePresent=bool(items), namespaced=resources, persistentVolumes=pvs)
    if region:
        filters = ["Name=tag:Project,Values=CloudLabManager", f"Name=tag:LabId,Values={lab}"]
        disks = call("aws", "ec2", "describe-volumes", "--region", region, "--filters", *filters,
                     "--query", "Volumes[].{Id:VolumeId,State:State}", "--output", "json")
        direct = sorted({p["spec"].get("csi", {}).get("volumeHandle") for p in pvs} - {None})
        for disk in direct:
            rows = call("aws", "ec2", "describe-volumes", "--region", region, "--filters",
                        f"Name=volume-id,Values={disk}", "--query", "Volumes[].{Id:VolumeId,State:State}", "--output", "json")
            disks.extend(row for row in rows if row not in disks)
        report["awsRegion"] = region
        report["disks"] = disks
        report["taggedCloudResources"] = call("aws", "resourcegroupstaggingapi", "get-resources", "--region",
            region, "--tag-filters", "Key=Project,Values=CloudLabManager", f"Key=LabId,Values={lab}",
            "--query", "ResourceTagMappingList[].ResourceARN", "--output", "json")
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--context", required=True)
    parser.add_argument("--lab-id", required=True)
    parser.add_argument("--aws-region")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    lab = args.lab_id.replace("-", "").lower()
    if not re.fullmatch(r"[a-f0-9]{32}", lab) or not args.context:
        parser.error("Use an explicit project cluster context and valid LabId")
    args.output.write_text(json.dumps(collect(args.context, lab, args.aws_region), indent=2) + "\n", encoding="utf-8")
