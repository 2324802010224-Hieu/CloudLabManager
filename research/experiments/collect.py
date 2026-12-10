"""Collect UTC observations for an explicit automatic run and list of LabIds."""
import argparse
import csv
from datetime import datetime, timezone
import json
import os
from pathlib import Path
from urllib.request import Request, urlopen

FIELDS = """RunId ClassId LabId BatchSize Method Repetition Source GitCommitSHA RequestedAt ApprovedAt
MergedAt ReadyAt ExpiresAt DetectedAt AccessRevokedAt RetiredAt OperatorMinutes ProvisionDuration
RetirementDuration CPUUsage MemoryUsage EstimatedCost Result ErrorCode RetryCount""".split()


def utc(value):
    return datetime.fromisoformat(value.replace("Z", "+00:00")).astimezone(timezone.utc).isoformat() if value else ""


def duration(start, end):
    return (datetime.fromisoformat(end) - datetime.fromisoformat(start)).total_seconds() if start and end else None


def pull(base, resource, token):
    req = Request(base.rstrip("/") + "/api" + resource, headers={"Authorization": f"Bearer {token}"})
    with urlopen(req, timeout=25) as response:
        return json.load(response)


def collect(base, run_id, ids, operator_minutes, token):
    run = next(row for row in pull(base, "/research/runs", token) if row["id"] == run_id)
    if run["method"] != "Automatic" or len(ids) != run["batchSize"] or len(set(ids)) != len(ids):
        raise ValueError("Select a run and the complete eligible automatic batch")
    operations = pull(base, "/gitops", token)
    result = []
    for identifier in ids:
        item = pull(base, f"/environments/{identifier}", token)
        lab = item["lab"]
        if lab["classId"] != run["classId"] or lab["mode"] != run["source"]:
            raise ValueError(f"Lab outside run: {identifier}")
        provision = next((op for op in operations if op["kind"] == "Provision" and identifier in op["labIds"]), {})
        retries = sum(op["retries"] for op in operations if identifier in op["labIds"])
        points = [p for p in item["usage"] if p["source"] != "SIMULATED"]
        latest = points[-1] if points else {}
        row = dict(RunId=run_id, ClassId=run["classId"], LabId=identifier, BatchSize=run["batchSize"],
                   Method=run["method"], Repetition=run["repetition"], Source=run["source"],
                   GitCommitSHA=provision.get("commitSha"), RequestedAt=utc(lab["createdAt"]),
                   ApprovedAt=utc(provision.get("approvedAt")), MergedAt=utc(provision.get("mergedAt")),
                   ReadyAt=utc(lab.get("provisionedAt")), ExpiresAt=utc(lab["expiresAt"]),
                   DetectedAt=utc(lab.get("detectedAt")), AccessRevokedAt=utc(lab.get("accessRevokedAt")),
                   RetiredAt=utc(lab.get("retiredAt")), OperatorMinutes=operator_minutes,
                   CPUUsage=latest.get("cpuMilli"), MemoryUsage=latest.get("memoryMiB"),
                   EstimatedCost=lab.get("estimatedCost"), Result=lab["status"], ErrorCode=lab.get("lastError"),
                   RetryCount=retries)
        row["ProvisionDuration"] = duration(row["RequestedAt"], row["ReadyAt"])
        row["RetirementDuration"] = duration(row["ExpiresAt"], row["RetiredAt"])
        result.append(row)
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", required=True)
    parser.add_argument("--run-id", required=True)
    parser.add_argument("--labs", required=True, type=Path, help="JSON array of LabId strings from the provision response")
    parser.add_argument("--operator-minutes", required=True, type=float, help="Measured minutes for the whole batch")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    rows = collect(args.base, args.run_id, json.loads(args.labs.read_text(encoding="utf-8")),
                   args.operator_minutes, os.environ["CLOUDLAB_RESEARCH_JWT"])
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with args.output.open("w", encoding="utf-8-sig", newline="") as file:
        writer = csv.DictWriter(file, fieldnames=FIELDS)
        writer.writeheader()
        writer.writerows(rows)
    args.output.with_suffix(".json").write_text(json.dumps(rows, ensure_ascii=False, indent=2), encoding="utf-8")
