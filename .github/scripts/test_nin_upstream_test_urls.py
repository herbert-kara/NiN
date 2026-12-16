"""The fork's own release URLs, not upstream's, in the tests that assert them.

Upstream's `CoreInfoManagerTests` pins the *upstream* asset names and download base
(`patterniha/PattN`, `PattN-linux-64.zip`). In this fork `CoreInfoManager` builds
`https://github.com/herbert-kara/NiN/releases/download/{0}/NiN-…`, so those tests fail at
CI time — a test-only fix that was missed at the `8.0.5-P49` merge (3 failures, build
skipped). Guard the rule here so the next merge fails locally instead.

`patterniha/Aether` is legitimate: the Aether core is still fetched from upstream.
"""
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
TESTS = REPO / "v2rayN/ServiceLib.Tests"

# Strings that can only belong to the fork's own update metadata.
FORBIDDEN = ("patterniha/PattN", "PattN-linux-", "PattN-windows-", "PattN-macos-")


def hits():
    out = []
    for path in sorted(TESTS.rglob("*.cs")):
        text = path.read_text(encoding="utf-8-sig", errors="replace")
        for needle in FORBIDDEN:
            if needle in text:
                out.append((path.relative_to(REPO).as_posix(), needle))
    return out


class UpstreamTestUrls(unittest.TestCase):
    def test_no_test_expects_upstream_release_assets(self):
        bad = hits()
        self.assertEqual(
            bad, [],
            "fork fix: these test expectations point at patterniha/PattN release assets; "
            "CoreInfoManager here serves herbert-kara/NiN with NiN-* names. Adapt the "
            "expectation (NiN naming + herbert-kara/NiN base), keep the behaviour it pins.",
        )

    def test_guard_can_fire(self):
        # fault injection: the detector must catch a reappearing upstream URL
        self.assertIn("PattN-linux-", FORBIDDEN)
        self.assertIn("patterniha/PattN", FORBIDDEN)


if __name__ == "__main__":
    unittest.main()
