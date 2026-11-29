using System.Text.Json;

namespace NetAtlas;

public static class NearbyCity
{
    static readonly Lazy<List<(string Name, string Country, double Lat, double Lon)>> cities = new(Load);
    static List<(string, string, double, double)> Load()
    {
        var list = new List<(string, string, double, double)>();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "cities.geojson")));
        foreach (var feature in doc.RootElement.GetProperty("features").EnumerateArray())
        {
            var properties = feature.GetProperty("properties");
            var coord = feature.GetProperty("geometry").GetProperty("coordinates");
            var name = properties.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var country = properties.TryGetProperty("adm0name", out var c) ? c.GetString() ?? "" : "";
            if (name.Length > 0) list.Add((name, country, coord[1].GetDouble(), coord[0].GetDouble()));
        }
        return list;
    }
    public static string Find(double lat, double lon)
    {
        var nearest = cities.Value.MinBy(c => Distance(lat, lon, c.Lat, c.Lon));
        var distance = Distance(lat, lon, nearest.Lat, nearest.Lon);
        var name = nearest.Name == "Tianjin" ? "天津 (Tianjin)" : nearest.Name;
        return $"最近城市：{name}，约 {distance:F0} 公里（{nearest.Country}）";
    }
    static double Distance(double lat1, double lon1, double lat2, double lon2)
    {
        var a = Math.Sin((lat2-lat1)*Math.PI/360);
        var b = Math.Sin((lon2-lon1)*Math.PI/360);
        var x = a*a + Math.Cos(lat1*Math.PI/180)*Math.Cos(lat2*Math.PI/180)*b*b;
        return 12742 * Math.Asin(Math.Min(1, Math.Sqrt(x)));
    }
}
