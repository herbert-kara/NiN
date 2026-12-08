namespace ServiceLib.Tests.Aether;

// PattN: the one-time repair of the profiles an earlier build moved off MASQUE. That build read Cloudflare's 400 on a
// MASQUE connect-ip request as the carrier being dead, while the refusal came from the one network it was measured on;
// MASQUE is answered as usual from a phone or a home line, and it is the carrier that gets through where WireGuard's UDP
// does not. The repair puts those profiles back on MASQUE, and drops an endpoint pinned on a port WireGuard never answers
// on from a profile that stays on WireGuard.
public class AetherMasqueRepairTests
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

    /// <summary>
    /// A profile the move left on WireGuard goes back on MASQUE; one the user set to MIM or gool afterwards, and one
    /// already on MASQUE, are neither rewritten nor returned for a write.
    /// </summary>
    [Test]
    public async Task WireGuard_profiles_go_back_on_MASQUE_and_the_users_own_choices_are_left_alone()
    {
        var onWireGuard = AetherProfile(AetherProtocol.WireGuard);
        var onMim = AetherProfile(AetherProtocol.Mim);
        var onGool = AetherProfile(AetherProtocol.Gool);
        var onMasque = AetherProfile(AetherProtocol.Masque);

        var updates = ConfigDbHandler.MasqueItemsToRestore([onWireGuard, onMim, onGool, onMasque]);

        await updates.Should().HaveCount(1);
        await AetherProtocol.FromString(onWireGuard.GetProtocolExtra().AetherProtocol).Should().BeEqualTo(AetherProtocol.Masque);
        await AetherProtocol.FromString(onMim.GetProtocolExtra().AetherProtocol).Should().BeEqualTo(AetherProtocol.Mim);
        await AetherProtocol.FromString(onGool.GetProtocolExtra().AetherProtocol).Should().BeEqualTo(AetherProtocol.Gool);
        await AetherProtocol.FromString(onMasque.GetProtocolExtra().AetherProtocol).Should().BeEqualTo(AetherProtocol.Masque);

        // Only the protocol changes, so the endpoint and the keys the profile already has are the ones the core starts
        // with, and a restored profile needs no new registration.
        await onWireGuard.Address.Should().BeEqualTo("162.159.192.1");
        await onWireGuard.Port.Should().BeEqualTo(2408);
    }

    /// <summary>
    /// A profile that stays on WireGuard must not keep an endpoint pinned on a MASQUE port: Cloudflare answers WireGuard
    /// on none of them, and 443 there ends every attempt with «failed on forced peer: verify timeout». Such a pin is
    /// dropped; a WireGuard port or a profile on gool is left alone.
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
