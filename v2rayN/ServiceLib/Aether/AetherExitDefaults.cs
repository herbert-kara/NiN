namespace ServiceLib.Aether;

/// <summary>
/// NiN: what an Aether profile without an exit-node is given so that its tunnel leaves from abroad and its latency test
/// fits the test budget. A MASQUE tunnel dialled straight out of an Iranian line comes out of Cloudflare in Iran (the
/// core reports the exit as IR through a Frankfurt edge), and every destination the line blocks stalls through it,
/// while the same tunnel dialled out through a foreign profile the user already runs leaves abroad; the core's balanced
/// scan also takes about 24 s to validate a gateway, which the test's 12 s budget never covers, where the turbo scan
/// validates in about 3 s. The exit-node is the profile the app was last on (IndexId, then PreIndexId) when it can be
/// one and its name names exactly one node-capable profile.
/// </summary>
public static class AetherExitDefaults
{
    /// <summary>
    /// The name of the profile an Aether profile with no exit-node dials out through: the first of
    /// <paramref name="indexId" /> and <paramref name="preIndexId" /> that is a profile which can be an exit-node
    /// (<see cref="AetherExit.TakesAsNode" />) and whose name names exactly one such profile; null when there is none,
    /// and the profile is left as it is.
    /// </summary>
    public static string? NodeName(IEnumerable<ProfileItem> profiles, string? indexId, string? preIndexId)
    {
        var all = profiles.ToList();
        foreach (var id in new[] { indexId, preIndexId })
        {
            if (id.IsNullOrEmpty())
            {
                continue;
            }
            var found = all.FirstOrDefault(it => it.IndexId == id);
            if (found == null || !AetherExit.TakesAsNode(found))
            {
                continue;
            }
            var name = KotlinText.TrimOrNull(found.Remarks);
            if (name != null && AetherExit.NodeProfile(name, all) is ByName<ProfileItem>.One)
            {
                return name;
            }
        }
        return null;
    }

    /// <summary>
    /// The Aether profiles of <paramref name="items" /> that are given the exit-node <paramref name="node" /> and the
    /// turbo scan, each rewritten and returned for the write: those with no exit-node of their own take the node, and
    /// every one whose scan mode is blank or the balanced default takes turbo. An exit-node the user set and a scan
    /// mode that is not the default are kept as they are.
    /// </summary>
    public static List<ProfileItem> Apply(IEnumerable<ProfileItem> items, string node)
    {
        var updates = new List<ProfileItem>();
        foreach (var item in items)
        {
            var extra = item.GetProtocolExtra();
            var rewritten = extra;
            if (KotlinText.NullIfBlank(extra.AetherExitNode) == null)
            {
                rewritten = rewritten with { AetherExitNode = node };
            }
            var mode = extra.AetherScanMode;
            if (mode.IsNullOrEmpty() || mode == AetherScanMode.Balanced.Type)
            {
                rewritten = rewritten with { AetherScanMode = AetherScanMode.Turbo.Type };
            }
            if (ReferenceEquals(rewritten, extra))
            {
                continue;
            }
            item.SetProtocolExtra(rewritten);
            updates.Add(item);
        }
        return updates;
    }
}
