using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using Pen = System.Windows.Media.Pen;

namespace NetAtlas;

public sealed record City(string Name, double Lat, double Lon, string Zone);
public static class WorldClock
{
    public static readonly City[] Cities =
    [
        new("檀香山",21.31,-157.86,"Hawaiian Standard Time"), new("安克雷奇",61.214,-149.887,"Alaskan Standard Time"),
        new("温哥华",49.275,-123.124,"Pacific Standard Time"), new("洛杉矶",34.05,-118.24,"Pacific Standard Time"),
        new("丹佛",39.74,-104.99,"Mountain Standard Time"), new("墨西哥城",19.444,-99.133,"Central Standard Time (Mexico)"),
        new("芝加哥",41.88,-87.63,"Central Standard Time"), new("利马",-12.046,-77.052,"SA Pacific Standard Time"),
        new("纽约",40.71,-74.01,"Eastern Standard Time"), new("布宜诺斯艾利斯",-34.611,-58.433,"Argentina Standard Time"),
        new("圣保罗",-23.55,-46.63,"E. South America Standard Time"), new("雷克雅未克",64.147,-21.943,"Greenwich Standard Time"),
        new("伦敦",51.51,-0.13,"GMT Standard Time"), new("巴黎",48.86,2.35,"Romance Standard Time"),
        new("柏林",52.524,13.400,"W. Europe Standard Time"), new("约翰内斯堡",-26.168,28.028,"South Africa Standard Time"),
        new("开罗",30.052,31.248,"Egypt Standard Time"), new("内罗毕",-1.281,36.815,"E. Africa Standard Time"),
        new("莫斯科",55.75,37.62,"Russian Standard Time"), new("迪拜",25.20,55.27,"Arabian Standard Time"),
        new("卡拉奇",24.872,66.988,"Pakistan Standard Time"), new("孟买",19.08,72.88,"India Standard Time"),
        new("曼谷",13.76,100.50,"SE Asia Standard Time"), new("新加坡",1.295,103.854,"Singapore Standard Time"),
        new("北京",39.90,116.40,"China Standard Time"), new("首尔",37.568,126.998,"Korea Standard Time"),
        new("东京",35.68,139.69,"Tokyo Standard Time"), new("墨尔本",-37.818,144.973,"AUS Eastern Standard Time"),
        new("悉尼",-33.87,151.21,"AUS Eastern Standard Time"), new("奥克兰",-36.85,174.76,"New Zealand Standard Time")
    ];
    public static DateTime LocalTime(City city, DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(city.Zone));
    public static string SunTimes(City city, DateTime utc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(city.Zone);
        var date = TimeZoneInfo.ConvertTimeFromUtc(utc, zone).Date;
        var start = TimeZoneInfo.ConvertTimeToUtc(date, zone);
        var end = TimeZoneInfo.ConvertTimeToUtc(date.AddDays(1), zone);
        var last = Altitude(start, city.Lat, city.Lon);
        DateTime? rise = null, set = null;
        for (var i = 1; start.AddMinutes(i * 10) <= end; i++)
        {
            var now = start.AddMinutes(i * 10);
            var current = Altitude(now, city.Lat, city.Lon);
            if ((last < -0.833 && current >= -0.833) || (last >= -0.833 && current < -0.833))
            {
                var lo = now.AddMinutes(-10); var hi = now;
                for (var j = 0; j < 12; j++)
                {
                    var mid = lo.AddTicks((hi.Ticks - lo.Ticks) / 2);
                    if ((Altitude(mid, city.Lat, city.Lon) >= -0.833) == (last >= -0.833)) lo = mid; else hi = mid;
                }
                if (current >= -0.833) rise = TimeZoneInfo.ConvertTimeFromUtc(hi, zone);
                else set = TimeZoneInfo.ConvertTimeFromUtc(hi, zone);
            }
            last = current;
        }
        if (rise is null && set is null) return last >= -0.833 ? "极昼：今日无日落" : "极夜：今日无日出";
        return $"日出 {rise?.ToString("HH:mm") ?? "—"}  ·  日落 {set?.ToString("HH:mm") ?? "—"}";
    }
    public static double Altitude(DateTime utc, double lat, double lon)
    {
        var day = utc.DayOfYear;
        var hour = utc.TimeOfDay.TotalHours;
        var gamma = 2 * Math.PI / 365 * (day - 1 + (hour - 12) / 24);
        var eq = 229.18 * (0.000075 + 0.001868 * Math.Cos(gamma) - 0.032077 * Math.Sin(gamma) - 0.014615 * Math.Cos(2 * gamma) - 0.040849 * Math.Sin(2 * gamma));
        var dec = 0.006918 - 0.399912 * Math.Cos(gamma) + 0.070257 * Math.Sin(gamma) - 0.006758 * Math.Cos(2 * gamma) + 0.000907 * Math.Sin(2 * gamma) - 0.002697 * Math.Cos(3 * gamma) + 0.00148 * Math.Sin(3 * gamma);
        var ha = ((hour * 60 + eq + 4 * lon) / 4 - 180) * Math.PI / 180;
        var phi = lat * Math.PI / 180;
        return Math.Asin(Math.Sin(phi) * Math.Sin(dec) + Math.Cos(phi) * Math.Cos(dec) * Math.Cos(ha)) * 180 / Math.PI;
    }
}

public static class WorldMap
{
    public const int Width = 720, Height = 360;
    static StreamGeometry? land;
    static StreamGeometry Land()
    {
        if (land != null) return land;
        land = new StreamGeometry();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "land.geojson")));
        using var context = land.Open();
        foreach (var feature in doc.RootElement.GetProperty("features").EnumerateArray())
        {
            var geometry = feature.GetProperty("geometry");
            var type = geometry.GetProperty("type").GetString();
            var coordinates = geometry.GetProperty("coordinates");
            if (type == "Polygon") DrawPolygon(coordinates, context);
            else if (type == "MultiPolygon") foreach (var polygon in coordinates.EnumerateArray()) DrawPolygon(polygon, context);
        }
        land.Freeze(); return land;
    }
    static void DrawPolygon(JsonElement polygon, StreamGeometryContext context)
    {
        foreach (var ring in polygon.EnumerateArray())
        {
            var points = ring.EnumerateArray().Select(p => new Point((p[0].GetDouble() + 180) * 2, (90 - p[1].GetDouble()) * 2)).ToArray();
            if (points.Length < 3) continue;
            context.BeginFigure(points[0], true, true);
            context.PolyLineTo(points.Skip(1).ToArray(), true, false);
        }
    }
    public static BitmapSource Render(DateTime utc, City? selected = null)
    {
        var pixels = new byte[Width * Height * 4];
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Width; x++)
        {
            var altitude = WorldClock.Altitude(utc, 90 - y / 2.0, x / 2.0 - 180);
            var day = Math.Clamp((altitude + 5) / 10, 0, 1);
            var i = (y * Width + x) * 4;
            pixels[i] = 15; pixels[i+1] = 18; pixels[i+2] = 21; pixels[i+3] = (byte)((1 - day) * 205);
        }
        var background = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, pixels, Width * 4);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(25, 47, 61)), null, new Rect(0,0,Width,Height));
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(87, 142, 163)), new Pen(new SolidColorBrush(Color.FromRgb(107, 182, 206)), .5), Land());
            dc.DrawImage(background, new Rect(0,0,Width,Height));
            foreach (var city in WorldClock.Cities)
            {
                var x = (city.Lon + 180) * 2; var y = (90 - city.Lat) * 2;
                dc.DrawEllipse(city == selected ? Brushes.White : new SolidColorBrush(Color.FromRgb(140, 223, 239)), new Pen(new SolidColorBrush(Color.FromRgb(10, 26, 37)), 1), new Point(x,y), city == selected ? 4 : 2.5, city == selected ? 4 : 2.5);
            }
        }
        var output = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        output.Render(visual); output.Freeze(); return output;
    }
}
