"""Aether profiles that dialled straight out of the line must be given an exit-node and the turbo scan once.

A WARP MASQUE tunnel dialled directly out of an Iranian line comes out of Cloudflare in Iran (the core reports
the exit as IR through a Frankfurt edge), and blocked destinations stall through it; dialled out through a
foreign profile the user already runs it leaves abroad (US via CMH, warp on) and google's generate_204 answers.
The core's balanced scan also takes about 24 s to validate a gateway, which the latency test's 12 s budget never
covers, where turbo validates in about 3 s. The migration gives the profiles that lack an exit-node the profile
the app was last on, adds turbo to a blank or balanced scan mode, and retries on the next start while there is
no profile it can use. What the user set on a profile is never overwritten.
"""

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HANDLER = ROOT / "v2rayN/ServiceLib/Handler/Data/ConfigDbHandler.cs"
DEFAULTS = ROOT / "v2rayN/ServiceLib/Aether/AetherExitDefaults.cs"
AETHER_ITEM = ROOT / "v2rayN/ServiceLib/Models/Configs/AetherItem.cs"


def body(src, signature):
    m = re.search(re.escape(signature) + r".*?\n    \}", src, re.S)
    return m.group(0) if m else None


class NiNAetherExitDefaultsTests(unittest.TestCase):
    def setUp(self):
        self.handler = HANDLER.read_text(encoding="utf-8-sig")
        self.defaults = DEFAULTS.read_text(encoding="utf-8-sig")
        self.item = AETHER_ITEM.read_text(encoding="utf-8-sig")

    def test_migration_runs_at_startup_after_the_masque_endpoints_one(self):
        migrate = body(self.handler, "public static async Task MigrateProfileExtra(")
        self.assertIsNotNone(migrate, "MigrateProfileExtra is missing")
        i_masque = migrate.index("MigrateAetherMasqueEndpoints();")
        i_exit = migrate.index("MigrateAetherExitDefaults();", i_masque)
        self.assertGreater(i_exit, i_masque,
                           "the exit-node migration runs after the endpoint migration it follows")

    def test_guarded_by_the_aether_item_flag(self):
        self.assertIn("public bool AetherExitDefaults { get; set; }", self.item,
                      "the one-time flag lives in AetherItem, beside the other Aether migrations' flags")
        migrate = body(self.handler, "public static async Task MigrateAetherExitDefaults(")
        self.assertIsNotNone(migrate, "MigrateAetherExitDefaults is missing")
        self.assertIn("CurrentConfig.AetherItem?.AetherExitDefaults == true", migrate)
        self.assertIn("CurrentConfig.AetherItem.AetherExitDefaults = true;", migrate)
        self.assertIn("ConfigState.Instance.IsInitialized", migrate,
                      "the flag is only persisted with the settings (a test has none)")

    def test_it_retries_while_no_profile_can_be_an_exit_node(self):
        migrate = body(self.handler, "public static async Task MigrateAetherExitDefaults(")
        i_node = migrate.index("if (node == null)")
        i_ret = migrate.index("return;", i_node)
        i_flag = migrate.index("AetherExitDefaults = true")
        self.assertLess(i_ret, i_flag,
                        "without a usable node the flag stays clear, so the next start tries again")
        self.assertIn("AetherExitDefaults.NodeName(profiles, CurrentConfig.IndexId, CurrentConfig.PreIndexId)",
                      migrate,
                      "the candidate is the profile the app was last on, then the one before it")

    def test_only_profiles_without_an_exit_node_take_the_node(self):
        apply = body(self.defaults, "public static List<ProfileItem> Apply(")
        self.assertIsNotNone(apply, "Apply is missing")
        i_null = apply.index("KotlinText.NullIfBlank(extra.AetherExitNode) == null")
        i_node = apply.index("rewritten with { AetherExitNode = node }", i_null)
        self.assertGreater(i_node, i_null,
                           "an exit-node set on the profile is the user's and stays as it is")
        self.assertNotIn("AetherExitNode = null", self.defaults,
                         "the migration must never clear an exit-node")

    def test_turbo_only_replaces_a_blank_or_balanced_scan(self):
        apply = body(self.defaults, "public static List<ProfileItem> Apply(")
        self.assertIn("mode.IsNullOrEmpty() || mode == AetherScanMode.Balanced.Type", apply,
                      "a scan mode the user picked (thorough/verified/ironclad) is kept")
        self.assertIn("AetherScanMode.Turbo.Type", apply,
                      "the scan mode is named from the enum, not as a bare literal")

    def test_candidate_must_be_able_to_be_a_node_and_uniquely_named(self):
        node = body(self.defaults, "public static string? NodeName(")
        self.assertIsNotNone(node, "NodeName is missing")
        self.assertIn("AetherExit.TakesAsNode(found)", node,
                      "an Aether, group or custom-config profile cannot be an exit-node")
        self.assertIn("AetherExit.NodeProfile(name, all) is ByName<ProfileItem>.One", node,
                      "a name several profiles have names none of them, as the lookup decides")
        self.assertIn("KotlinText.TrimOrNull(found.Remarks)", node,
                      "the name matches the trimmed Remarks the lookup trims its side to")
        self.assertIn("new[] { indexId, preIndexId }", node,
                      "IndexId first, PreIndexId as the fallback")

    def test_no_profile_name_or_machine_path_is_baked_in(self):
        for needle in ("httpupgrade", "vmess", "18.221.", "Z:\\", "C:\\"):
            self.assertNotIn(needle, self.defaults,
                             "the migration derives the node from the user's own profiles, never a literal one")
            self.assertNotIn(needle, body(self.handler, "public static async Task MigrateAetherExitDefaults(") or "",
                             "the migration derives the node from the user's own profiles, never a literal one")

    def test_apply_writes_through_set_protocol_extra_and_returns_the_updates(self):
        apply = body(self.defaults, "public static List<ProfileItem> Apply(")
        self.assertIn("item.SetProtocolExtra(rewritten);", apply,
                      "a profile's ProtoExtra is written through the setter that serialises it")
        self.assertIn("updates.Add(item);", apply)
        self.assertIn("return updates;", apply)


if __name__ == "__main__":
    unittest.main()
