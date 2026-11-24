using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace CyberCafe.Server;

public static class NetworkInfoProvider
{
    public static IReadOnlyList<string> GetLocalIPv4Addresses()
    {
        var addresses = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork)
                    {
                        continue;
                    }

                    var ip = unicast.Address.ToString();
                    if (!IPAddress.IsLoopback(unicast.Address))
                    {
                        addresses.Add(ip);
                    }
                }
            }
        }
        catch
        {
            // Si falla la enumeración, caemos al método de DNS.
        }

        if (addresses.Count == 0)
        {
            try
            {
                addresses.UnionWith(
                    Dns.GetHostAddresses(Dns.GetHostName())
                        .Where(x => x.AddressFamily == AddressFamily.InterNetwork)
                        .Select(x => x.ToString()));
            }
            catch
            {
                // Sin red disponible.
            }
        }

        if (addresses.Count == 0)
        {
            addresses.Add("127.0.0.1");
        }

        return addresses.OrderBy(x => x, StringComparer.Ordinal).ToList();
    }
}
