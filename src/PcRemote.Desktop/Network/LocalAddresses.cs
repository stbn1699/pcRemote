using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PcRemote.Desktop.Network;

public sealed record LocalAddress(string Ip, string AdapterName)
{
    public override string ToString() => $"{Ip}  ({AdapterName})";
}

public static class LocalAddresses
{
    private static readonly string[] VirtualHints =
        ["virtual", "vpn", "hyper-v", "vmware", "virtualbox", "tap-", "tun", "wsl", "radmin", "hamachi", "zerotier", "tailscale", "wireguard", "loopback", "bluetooth"];

    /// <summary>
    /// Adresses IPv4 du PC, la plus probable en premier : carte réelle (Ethernet ou Wi-Fi) avec une passerelle
    /// et une adresse de réseau local. Les VPN et cartes virtuelles passent après.
    /// </summary>
    public static IReadOnlyList<LocalAddress> Get() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n =>
            {
                var props = n.GetIPProperties();
                var text = $"{n.Name} {n.Description}".ToLowerInvariant();
                var isPhysical = n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet
                                 && !VirtualHints.Any(text.Contains);
                var hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork);
                return props.UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => (address: new LocalAddress(a.Address.ToString(), n.Name),
                                  score: (isPhysical ? 4 : 0) + (hasGateway ? 2 : 0) + (IsPrivateLan(a.Address.GetAddressBytes()) ? 1 : 0)));
            })
            .Where(x => !x.address.Ip.StartsWith("169.254.")) // carte non connectée
            .OrderByDescending(x => x.score)
            .Select(x => x.address)
            .DistinctBy(a => a.Ip)
            .ToList();

    private static bool IsPrivateLan(byte[] b) =>
        b[0] == 192 && b[1] == 168 || b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31;
}
