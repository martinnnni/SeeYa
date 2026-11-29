using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace NetAtlas;

public sealed class ProxyProfile
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string Username { get; set; } = "";
}

public sealed class AppConfig
{
    public bool AutoStart { get; set; } = true;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public List<ProxyProfile> Proxies { get; set; } = [];
    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetAtlas", "settings.json");
    public static AppConfig Load()
    {
        try { return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}

public sealed record GeoInfo(string Country, string Code, string City, string Region, string Isp, string Asn, double? Lat, double? Lon);
public sealed record AddressResult(string? Ip, GeoInfo? Geo, string? Error);
public sealed record ProbeResult(AddressResult V4, AddressResult V6, DateTimeOffset CheckedAt);

public sealed class NetworkProbe : IDisposable
{
    readonly Dictionary<string, HttpClient> clients = [];
    readonly Dictionary<string, GeoInfo> geoCache = [];
    public void Dispose() { foreach (var client in clients.Values) client.Dispose(); clients.Clear(); }

    public HttpClient Client(string key, ProxyProfile? profile = null)
    {
        if (clients.TryGetValue(key, out var existing)) return existing;
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
        if (key == "direct") handler.UseProxy = false;
        else if (key == "system") { handler.UseProxy = true; handler.Proxy = WebRequest.GetSystemWebProxy(); }
        else if (profile != null)
        {
            var proxy = new WebProxy(profile.Url);
            var password = CredentialStore.Get(profile.Name);
            if (!string.IsNullOrEmpty(profile.Username)) proxy.Credentials = new NetworkCredential(profile.Username, password);
            handler.Proxy = proxy;
            handler.UseProxy = true;
        }
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("NetAtlas/1.0");
        clients[key] = client;
        return client;
    }
    public void Reset(string key) { if (clients.Remove(key, out var client)) client.Dispose(); }

    public async Task<ProbeResult> CheckAsync(string key, ProxyProfile? profile, CancellationToken ct)
    {
        var client = Client(key, profile);
        var v4 = CheckFamilyAsync(client, ["https://ifconfig.me/ip", "https://ipinfo.io/ip", "https://api.ipify.org"], AddressFamily.InterNetwork, ct);
        var v6 = key == "direct" && !HasGlobalV6()
            ? Task.FromResult(new AddressResult(null, null, "本机没有可用于直连的 IPv6 地址"))
            : CheckFamilyAsync(client, ["https://api6.ipify.org", "https://v6.ident.me/"], AddressFamily.InterNetworkV6, ct);
        await Task.WhenAll(v4, v6);
        return new(await EnrichAsync(v4.Result, ct), await EnrichAsync(v6.Result, ct), DateTimeOffset.Now);
    }
    static bool HasGlobalV6() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Any(a => a.Address.AddressFamily == AddressFamily.InterNetworkV6 && !a.Address.IsIPv6LinkLocal && !IPAddress.IsLoopback(a.Address));
    static async Task<AddressResult> CheckFamilyAsync(HttpClient client, string[] urls, AddressFamily family, CancellationToken ct)
    {
        foreach (var url in urls)
        {
            try
            {
                using var response = await client.GetAsync(url, ct);
                response.EnsureSuccessStatusCode();
                var raw = (await response.Content.ReadAsStringAsync(ct)).Trim();
                if (IPAddress.TryParse(raw, out var ip) && ip.AddressFamily == family)
                    return new(raw, null, null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { }
        }
        return new(null, null, family == AddressFamily.InterNetworkV6 ? "此出口没有可用的公网 IPv6，或查询站不可达" : "多个公网 IP 查询站均不可达，请检查直连路由");
    }
    async Task<AddressResult> EnrichAsync(AddressResult result, CancellationToken ct)
    {
        if (result.Ip is null) return result;
        if (geoCache.TryGetValue(result.Ip, out var cached)) return result with { Geo = cached };
        try
        {
            using var client = new HttpClient() { Timeout = TimeSpan.FromSeconds(5) };
            using var response = await client.GetAsync("https://ipwho.is/" + Uri.EscapeDataString(result.Ip), ct);
            if (!response.IsSuccessStatusCode) return result;
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (!root.TryGetProperty("success", out var success) || !success.GetBoolean()) return result;
            string Get(JsonElement obj, string name) => obj.TryGetProperty(name, out var x) ? x.ToString() : "";
            double? Num(string name) => root.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.Number ? x.GetDouble() : null;
            var connection = root.TryGetProperty("connection", out var c) ? c : default;
            var geo = new GeoInfo(Get(root,"country"),Get(root,"country_code"),Get(root,"city"),Get(root,"region"),connection.ValueKind == JsonValueKind.Object ? Get(connection,"isp") : "",connection.ValueKind == JsonValueKind.Object ? Get(connection,"asn") : "",Num("latitude"),Num("longitude"));
            geoCache[result.Ip] = geo;
            return result with { Geo = geo };
        }
        catch { return result; }
    }

    public async Task<string> TestDnsAsync(string key, ProxyProfile? profile, CancellationToken ct)
    {
        try
        {
            var client = Client(key, profile);
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://dnsleak.dev/api/new");
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await client.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var id = doc.RootElement.GetProperty("testId").GetString();
            var names = doc.RootElement.GetProperty("hostnames").EnumerateArray().Select(x => x.GetString()).Where(x => x != null).ToArray();
            if (key == "direct")
                await Task.WhenAll(names.Select(async n => { try { await Dns.GetHostAddressesAsync(n!, ct); } catch { } }));
            else
                await Task.WhenAll(names.Select(async n => { try { using var temp = new CancellationTokenSource(TimeSpan.FromSeconds(4)); using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, temp.Token); await client.GetAsync("https://" + n + "/", linked.Token); } catch { } }));
            await Task.Delay(1200, ct);
            using var report = await client.GetAsync("https://dnsleak.dev/api/result/" + id, ct);
            report.EnsureSuccessStatusCode();
            using var result = JsonDocument.Parse(await report.Content.ReadAsStringAsync(ct));
            if (!result.RootElement.TryGetProperty("groups", out var groups)) return "未得到解析器报告";
            var lines = new List<string>();
            foreach (var group in groups.EnumerateArray())
            {
                var label = group.TryGetProperty("label", out var l) ? l.GetString() : "解析器";
                var ips = new List<string>();
                if (group.TryGetProperty("members", out var members))
                    foreach (var member in members.EnumerateArray())
                        if (member.TryGetProperty("ip", out var ip)) ips.Add(ip.GetString() ?? "");
                lines.Add(label + " · " + ips.Count + " 个地址\n" + string.Join("\n", ips));
            }
            return lines.Count == 0 ? "未观察到解析器；此出口可能在本机解析或阻止测试域名" : string.Join("；", lines);
        }
        catch (Exception e) { return "DNS 探测失败：" + e.Message; }
    }

    public static List<string> AdapterLines()
    {
        var lines = new List<string>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && !n.Name.Contains("-WFP ") && !n.Name.Contains("-QoS ") && !n.Name.Contains("-Huorong ") && !n.Name.Contains("-Native WiFi ") && !n.Name.Contains("-Virtual Filtering ") && !n.Name.Contains("-Hyper-V Virtual Switch ")))
        {
            try
            {
                var props = nic.GetIPProperties();
                var ips = props.UnicastAddresses.Select(x => x.Address.ToString()).Where(x => !x.StartsWith("fe80:", StringComparison.OrdinalIgnoreCase));
                var dns = props.DnsAddresses.Select(x => x.ToString()).Where(x => !x.StartsWith("fec0:"));
                var gw = props.GatewayAddresses.Select(x => x.Address.ToString());
                if (!ips.Any() && !dns.Any() && !gw.Any()) continue;
                lines.Add($"{nic.Name}  ·  {nic.NetworkInterfaceType}\nIP: {string.Join(", ", ips)}\nDNS: {string.Join(", ", dns)}\n网关: {string.Join(", ", gw)}\nMAC: {nic.GetPhysicalAddress()}");
            }
            catch { }
        }
        return lines;
    }
}
