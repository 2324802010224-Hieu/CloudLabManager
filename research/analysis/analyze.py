"""Analyze measured CloudLab runs. Missing measurements remain blank."""
import argparse
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
import pandas as pd

TIMES = ["RequestedAt", "ApprovedAt", "MergedAt", "ReadyAt", "ExpiresAt", "DetectedAt", "AccessRevokedAt", "RetiredAt"]
KEYS = ["RunId", "ClassId", "BatchSize", "Method", "Repetition", "Source"]
EXCLUDED = {"demo", "simulated", "synthetic"}


def seconds(data, end, start):
    return (data[end] - data[start]).dt.total_seconds()


def measured(path, source):
    data = pd.read_csv(path, encoding="utf-8-sig")
    if "Source" not in data or data["Source"].isna().any():
        raise ValueError("Every row must identify its source.")
    data = data.loc[data["Source"].str.lower() == source.lower()].copy()
    if data.empty or EXCLUDED.intersection(data["Source"].str.lower()):
        raise ValueError("No observations for the selected real source.")
    return data


def lifecycle(data):
    if data.duplicated(["RunId", "LabId"]).any():
        raise ValueError("LabId must be unique within a run.")
    for column in TIMES:
        source = data[column]
        if source.dropna().astype(str).str.extract(r"(Z|[+-]\d\d:\d\d)$")[0].isna().any():
            raise ValueError(f"{column} requires an explicit timezone.")
        data[column] = pd.to_datetime(source, utc=True, format="mixed", errors="raise")
    data["provision_seconds"] = seconds(data, "ReadyAt", "RequestedAt")
    data["approval_seconds"] = seconds(data, "ApprovedAt", "RequestedAt")
    data["after_approval_seconds"] = seconds(data, "ReadyAt", "ApprovedAt")
    data["detect_seconds"] = seconds(data, "DetectedAt", "ExpiresAt")
    data["revoke_seconds"] = seconds(data, "AccessRevokedAt", "ExpiresAt")
    data["retire_seconds"] = seconds(data, "RetiredAt", "ExpiresAt")
    if data[["provision_seconds", "approval_seconds", "after_approval_seconds"]].lt(0).any().any():
        raise ValueError("An end timestamp predates its start.")
    return data


def summarize(data):
    reports = []
    for keys, batch in data.groupby(KEYS, dropna=False):
        row = dict(zip(KEYS, keys))
        eligible = int(row["BatchSize"])
        if eligible not in (10, 30, 50) or len(batch) != eligible:
            raise ValueError(f"{row['RunId']} must include every eligible request ({eligible}).")
        if row["Method"] not in ("Manual", "Automatic") or row["Repetition"] not in (1, 2, 3):
            raise ValueError("Invalid method or repetition.")
        if batch["RequestedAt"].isna().any() or batch["ExpiresAt"].isna().any():
            raise ValueError("Eligible requests require RequestedAt and ExpiresAt.")
        ready = batch["provision_seconds"].dropna()
        timely = ready[ready <= 1800]
        retired = batch["retire_seconds"].dropna()
        start = batch["RequestedAt"].min()
        complete = (batch["ReadyAt"].max() - start).total_seconds() if len(ready) == eligible else np.nan
        timely_end = batch.loc[batch["provision_seconds"].between(0, 1800), "ReadyAt"].max()
        sample_seconds = (timely_end - start).total_seconds() if pd.notna(timely_end) else np.nan
        operator = batch["OperatorMinutes"].dropna().unique() if "OperatorMinutes" in batch else []
        if len(operator) > 1:
            raise ValueError("OperatorMinutes must contain one batch-level observation.")
        row.update(eligible=eligible, ready_count=len(ready), success_30m=len(timely) / eligible,
                   late_ready=len(ready) - len(timely), throughput_per_min=len(timely) * 60 / sample_seconds
                   if sample_seconds > 0 else np.nan, batch_seconds=complete,
                   operator_minutes=operator[0] if len(operator) else np.nan,
                   retired_30m=retired.between(0, 1800).sum() / eligible,
                   retired_2h=retired.between(0, 7200).sum() / eligible,
                   cpu_mcpu=batch["CPUUsage"].mean(), memory_mib=batch["MemoryUsage"].mean())
        for key in ("provision", "approval", "after_approval", "detect", "revoke", "retire"):
            values = batch[key + "_seconds"].dropna()
            if key == "provision":
                values = timely
            row[key + "_n"] = len(values)
            row[key + "_mean"] = values.mean()
            row[key + "_median"] = values.median()
            row[key + "_p95"] = values.quantile(.95)
        for column in ("ObjectsDue", "ObjectsRemoved", "ResidualObjects", "RecreatedObjects"):
            if column in batch:
                row[column] = batch[column].sum(min_count=1)
        if row.get("ObjectsDue", 0) > 0:
            row["removed_ratio"] = row["ObjectsRemoved"] / row["ObjectsDue"]
        reports.append(row)
    return pd.DataFrame(reports)


def paired(batches):
    columns = ["provision_median", "operator_minutes", "success_30m", "retired_30m"]
    keys = ["ClassId", "BatchSize", "Repetition", "Source"]
    left = batches[batches.Method == "Manual"][keys + columns]
    right = batches[batches.Method == "Automatic"][keys + columns]
    result = left.merge(right, on=keys, suffixes=("_manual", "_automatic"), validate="one_to_one")
    for key in columns:
        baseline = result[key + "_manual"]
        result[key + "_delta"] = result[key + "_automatic"] - baseline
        result[key + "_change_pct"] = np.where(baseline > 0, 100 * result[key + "_delta"] / baseline, np.nan)
    return result


def security(data):
    expected = {"Allowed", "Denied"}
    if not set(data.Expected).issubset(expected) or not set(data.Observed).issubset(expected | {"Error"}):
        raise ValueError("Security outcomes require Allowed, Denied or observed Error.")
    data = data.assign(match=data.Expected.eq(data.Observed),
                       unauthorized=data.Expected.eq("Denied") & data.Observed.eq("Allowed"))
    return data.groupby(["RunId", "Category"]).agg(cases=("match", "size"), matched=("match", "sum"),
              match_ratio=("match", "mean"), unauthorized=("unauthorized", "sum")).reset_index()


def cost(data):
    if data.duplicated(["Cluster", "Namespace", "ResourceId", "FromUTC", "ToUTC", "CostType"]).any():
        raise ValueError("Curation contains duplicate matching keys.")
    estimate = data.EstimatedUSD.notna()
    reference = data.ProviderUSD.notna()
    matched = estimate & reference
    missing = data.ProviderUSD.sum(min_count=1)
    known = data.loc[matched, "ProviderUSD"].sum(min_count=1)
    absolute = (data.loc[matched, "EstimatedUSD"] - data.loc[matched, "ProviderUSD"]).abs().sum(min_count=1)
    scoped = data[data.LabId.notna()]
    count = scoped.LabId.nunique()
    with_estimate = scoped.loc[estimate.reindex(scoped.index), "LabId"].nunique()
    return pd.DataFrame([dict(
        environment_count=count, environment_with_estimate=with_estimate,
        environment_coverage=with_estimate / count if count else np.nan,
        reference_usd=missing, matched_reference_usd=known, matched_rows=int(matched.sum()),
        reference_coverage=known / missing if missing > 0 else np.nan,
        absolute_error_usd=absolute, relative_error=absolute / known if known > 0 else np.nan,
        shared_estimate=data.loc[data.CostType.eq("Shared"), "EstimatedUSD"].sum(min_count=1),
        idle_estimate=data.loc[data.CostType.eq("Idle"), "EstimatedUSD"].sum(min_count=1),
        unreconciled_estimate=data.loc[estimate & ~reference, "EstimatedUSD"].sum(min_count=1),
    )])


def main():
    arg = argparse.ArgumentParser(description=__doc__)
    arg.add_argument("--observations", required=True, type=Path)
    arg.add_argument("--security", type=Path)
    arg.add_argument("--cost", type=Path)
    arg.add_argument("--source", choices=("Aws", "Local"), required=True)
    arg.add_argument("--output", required=True, type=Path)
    opts = arg.parse_args()
    opts.output.mkdir(parents=True, exist_ok=True)
    batches = summarize(lifecycle(measured(opts.observations, opts.source)))
    batches.to_csv(opts.output / "rq1-rq3-runs.csv", index=False)
    paired(batches).to_csv(opts.output / "rq1-rq3-paired.csv", index=False)
    if opts.security:
        security(measured(opts.security, opts.source)).to_csv(opts.output / "rq4-security.csv", index=False)
    if opts.cost:
        cost(measured(opts.cost, opts.source)).to_csv(opts.output / "rq5-cost.csv", index=False)
    fig, ax = plt.subplots(figsize=(8, 4.5), layout="constrained")
    for method, marker in (("Manual", "o"), ("Automatic", "D")):
        part = batches[batches.Method == method]
        ax.scatter(part.BatchSize, part.provision_median, label=method, marker=marker, alpha=.75)
    ax.set(xlabel="Batch size (students)", ylabel="Median provision time within 30 min (s)", xticks=[10, 30, 50])
    ax.grid(axis="y", alpha=.25)
    ax.legend()
    fig.savefig(opts.output / "rq1-provision.png", dpi=210)
    plt.close(fig)


if __name__ == "__main__":
    main()
