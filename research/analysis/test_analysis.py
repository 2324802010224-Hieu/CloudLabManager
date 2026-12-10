import unittest

import numpy as np
import pandas as pd

from analyze import cost, lifecycle, paired, security, summarize


class ResearchTests(unittest.TestCase):
    def test_paired_batches_and_time_threshold(self):
        start = pd.Timestamp("2026-12-07T00:00:00Z")
        rows = []
        for method, amount in (("Manual", 120), ("Automatic", 60)):
            for i in range(10):
                late = method == "Manual" and i == 9
                rows.append(dict(
                    RunId=method, ClassId="fixture", LabId=str(i), BatchSize=10, Method=method,
                    Repetition=1, Source="Local", RequestedAt=start.isoformat(),
                    ApprovedAt=None, MergedAt=None,
                    ReadyAt=(start + pd.Timedelta(seconds=1900 if late else amount)).isoformat(),
                    ExpiresAt=(start + pd.Timedelta(hours=1)).isoformat(), DetectedAt=None,
                    AccessRevokedAt=None, RetiredAt=None, OperatorMinutes=2, CPUUsage=5, MemoryUsage=12))
        batches = summarize(lifecycle(pd.DataFrame(rows)))
        self.assertEqual(batches.loc[batches.Method.eq("Manual"), "success_30m"].iloc[0], .9)
        self.assertEqual(paired(batches).provision_median_delta.iloc[0], -60)

    def test_security_distinguishes_unexpected_success(self):
        table = security(pd.DataFrame([
            dict(RunId="fixture", Category="RBAC", Expected="Denied", Observed="Denied"),
            dict(RunId="fixture", Category="RBAC", Expected="Denied", Observed="Allowed"),
        ]))
        self.assertEqual(table.match_ratio.iloc[0], .5)
        self.assertEqual(table.unauthorized.iloc[0], 1)

    def test_cost_only_compares_matched_rows(self):
        cases = pd.DataFrame([
            dict(Cluster="test", Namespace="test", LabId="fixture", ResourceId="a", FromUTC="a",
                 ToUTC="b", CostType="CPU", EstimatedUSD=2., ProviderUSD=2.5),
            dict(Cluster="test", Namespace="test", LabId="fixture", ResourceId="b", FromUTC="a",
                 ToUTC="b", CostType="RAM", EstimatedUSD=None, ProviderUSD=2.5),
        ])
        result = cost(cases)
        self.assertTrue(np.isclose(result.relative_error.iloc[0], .2))
        self.assertEqual(result.reference_coverage.iloc[0], .5)


if __name__ == "__main__":
    unittest.main()
