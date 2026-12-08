namespace ServiceLib.Tests.Aether;

// PattN: the one-time move of MASQUE profiles to WireGuard, made when Cloudflare's edge began answering the connect-ip
// request of aether's MASQUE path with 400: such a profile never built a tunnel and read as «the core does not connect».
public class AetherMasqueRetirementTests
{
    private static ProfileItem AetherProfile(AetherProtocol protocol)
    {
        var profile = new ProfileItem
        {
            IndexId = Guid.NewGuid().ToString("N"),
            ConfigType = EConfigType.Aether,
            Remarks = $"aether-{protocol.Type}",
            Address = "162.159.192.1",
            Port = 2408,
        };
        profile.SetProtocolExtra(new ProtocolExtraItem
        {
            AetherProtocol = protocol.Type,
            AetherTransport = AetherTransport.Http2.Type,
        });
        return profile;
    }

    /// <summary>Every protocol the MASQUE carrier runs leaves as WireGuard; the WireGuard carriers keep their choice.</summary>
    [Test]
    public async Task WithoutMasque_moves_only_the_protocols_the_MASQUE_carrier_carries()
    {
        await AetherProtocol.Masque.WithoutMasque.Should().BeEqualTo(AetherProtocol.WireGuard);
        await AetherProtocol.Mim.WithoutMasque.Should().BeEqualTo(AetherProtocol.WireGuard);
        await AetherProtocol.WgOverMasque.WithoutMasque.Should().BeEqualTo(AetherProtocol.WireGuard);
        await AetherProtocol.WireGuard.WithoutMasque.Should().BeEqualTo(AetherProtocol.WireGuard);
        await AetherProtocol.Gool.WithoutMasque.Should().BeEqualTo(AetherProtocol.Gool);
    }

    /// <summary>
    /// A profile that asked for MASQUE, or for a tunnel MASQUE carries, comes back as WireGuard; classic gool and
    /// WireGuard itself are neither rewritten nor returned for a write, so a user's own choice is not touched twice.
    /// </summary>
    [Test]
    public async Task Masque_profiles_are_moved_to_WireGuard_and_WireGuard_carriers_are_left_alone()
    {
        var masque = AetherProfile(AetherProtocol.Masque);
        var mim = AetherProfile(AetherProtocol.Mim);
        var wgOverMasque = AetherProfile(AetherProtocol.WgOverMasque);
        var wireGuard = AetherProfile(AetherProtocol.WireGuard);
        var gool = AetherProfile(AetherProtocol.Gool);

        var updates = ConfigDbHandler.MasqueItemsToRetire([masque, mim, wgOverMasque, wireGuard, gool]);

        await updates.Should().HaveCount(3);
        foreach (var moved in new[] { masque, mim, wgOverMasque })
        {
            var protocol = AetherProtocol.FromString(moved.GetProtocolExtra().AetherProtocol);
            await protocol.Should().BeEqualTo(AetherProtocol.WireGuard);
        }
        await AetherProtocol.FromString(wireGuard.GetProtocolExtra().AetherProtocol).Should().BeEqualTo(AetherProtocol.WireGuard);
        await AetherProtocol.FromString(gool.GetProtocolExtra().AetherProtocol).Should().BeEqualTo(AetherProtocol.Gool);

        // The endpoint and the keys of a moved profile stay: only the protocol changes, so its WireGuard identity,
        // which the app keeps in the profile's own file, is the one the core starts with.
        await masque.Address.Should().BeEqualTo("162.159.192.1");
        await masque.Port.Should().BeEqualTo(2408);
    }

    /// <summary>
    /// A moved profile keeps the endpoint it pinned for MASQUE, and Cloudflare answers WireGuard on none of the MASQUE
    /// ports: 443 there ends every attempt with «failed on forced peer: verify timeout». Such a pin is dropped; a
    /// WireGuard port or a profile still on gool is left alone.
    /// </summary>
    [Test]
    public async Task Masque_pinned_endpoints_are_dropped_and_WireGuard_endpoints_are_kept()
    {
        var pinnedMasque = AetherProfile(AetherProtocol.WireGuard);
        pinnedMasque.Address = "162.159.199.106";
        pinnedMasque.Port = 443;

        var pinnedMasqueSni = AetherProfile(AetherProtocol.WireGuard);
        pinnedMasqueSni.Address = "162.159.198.80";
        pinnedMasqueSni.Port = 8443;

        var pinnedWireGuard = AetherProfile(AetherProtocol.WireGuard);
        pinnedWireGuard.Address = "162.159.195.228";
        pinnedWireGuard.Port = 2408;

        var onGool = AetherProfile(AetherProtocol.Gool);
        onGool.Address = "162.159.192.1";
        onGool.Port = 443;

        var updates = ConfigDbHandler.MasqueEndpointsToClear([pinnedMasque, pinnedMasqueSni, pinnedWireGuard, onGool]);

        await updates.Should().HaveCount(2);
        foreach (var cleared in new[] { pinnedMasque, pinnedMasqueSni })
        {
            await cleared.Address.Should().BeEqualTo(string.Empty);
            await cleared.Port.Should().BeEqualTo(0);
        }
        await pinnedWireGuard.Address.Should().BeEqualTo("162.159.195.228");
        await pinnedWireGuard.Port.Should().BeEqualTo(2408);
        await onGool.Port.Should().BeEqualTo(443);
    }
}
