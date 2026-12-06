import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
analyzer = __import__("runpy").run_path(str(Path(__file__).resolve().parents[1] / "analyze-container-samples.py"))
analyze = analyzer["analyze"]
format_bytes = analyzer["format_bytes"]
parse_pair = analyzer["parse_pair"]
parse_size = analyzer["parse_size"]
percentile = analyzer["percentile"]


class ContainerSampleAnalysisTests(unittest.TestCase):
    def test_parse_docker_sizes(self):
        self.assertEqual(parse_size("1.5GiB"), int(1.5 * 1024**3))
        self.assertEqual(parse_size("10.0MB"), 10_000_000)

    def test_parse_network_pair(self):
        self.assertEqual(parse_pair("1.0MiB / 2.0KiB"), (1024**2, 2 * 1024))

    def test_percentile_uses_nearest_rank(self):
        self.assertEqual(percentile([1, 2, 3, 4, 100], 95), 100)

    def test_format_bytes(self):
        self.assertEqual(format_bytes(1024), "1.00 KiB")

    def test_analyze_csv_includes_capacity_metadata(self):
        content = (
            "timestamp_utc,container,cpu_percent,memory_usage,memory_percent,network_io,block_io,pids\n"
            '2026-12-06T00:00:00Z,"slbot","12.5%","100MiB / 1GiB","9.77%","1MiB / 2MiB","0B / 0B","12"\n'
            '2026-12-06T00:01:00Z,"slbot","25.0%","120MiB / 1GiB","11.72%","2MiB / 3MiB","0B / 0B","14"\n'
        )
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "samples.csv"
            path.write_text(content, encoding="utf-8")
            report = analyze(path, accounts=5)
        self.assertIn("Configured accounts on this shard: 5", report)
        self.assertIn("Maximum cumulative network RX: 2.00 MiB", report)
        self.assertIn("25.00%", report)

    def test_empty_csv_is_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "empty.csv"
            path.write_text(
                "timestamp_utc,container,cpu_percent,memory_usage,memory_percent,network_io,block_io,pids\n",
                encoding="utf-8",
            )
            with self.assertRaisesRegex(ValueError, "no samples"):
                analyze(path, None)


if __name__ == "__main__":
    unittest.main()
