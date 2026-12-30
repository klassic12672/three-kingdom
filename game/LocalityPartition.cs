using Godot;
using Simulation.Core;

namespace Game.Presentation;

/// <summary>Presentation sites for an inferred subdivision of each existing district.</summary>
internal sealed class LocalityPartition
{
    private readonly record struct Site(EntityId Id, Vector2 Position, Vector2 Metric, int Key);
    private readonly Site[][] rows;
    private readonly Dictionary<EntityId, Site> sites = [];
    private readonly Vector2 resolution;

    public ImageTexture Table { get; }
    public int AdjustedCount { get; }
    public int Count => sites.Count;

    public LocalityPartition(GeographicGraphDefinition graph, Image divisions, Rect2 atlas)
    {
        resolution = divisions.GetSize();
        var groups = graph.Localities.ToLookup(l => l.DistrictId);
        rows = new Site[graph.Districts.Count + 1][];
        int width = groups.Max(g => g.Count()) + 1;
        using var table = Image.CreateEmpty(width, rows.Length, false, Image.Format.Rgbaf);
        table.Fill(Colors.Black);
        var keys = graph.Localities.Select((place, index) => (place.Id, Key: index + 1))
            .ToDictionary(p => p.Id, p => p.Key);

        for (int district = 1; district < rows.Length; district++)
        {
            var members = groups[graph.Districts[district - 1].Id];
            List<Vector2> reserved = [];
            List<Site> row = [];
            List<(Locality Place, Vector2 Origin)> pending = [];
            // Keep valid seats first so that a displaced seat cannot take their place.
            foreach (Locality place in members)
            {
                Vector2 point = new(place.Anchor.X, place.Anchor.Y);
                Vector2 origin = (point - atlas.Position) / atlas.Size * resolution;
                if (divisions.GetPixel((int)origin.X, (int)origin.Y).G8 == district && !reserved.Contains(origin))
                {
                    reserved.Add(origin);
                    row.Add(new(place.Id, point, Warp(origin), keys[place.Id]));
                }
                else
                {
                    pending.Add((place, origin));
                }
            }

            foreach (var (place, origin) in pending)
            {
                Vector2 pin = NearestFreeCell(divisions, district, origin, reserved);
                reserved.Add(pin);
                row.Add(new(place.Id, atlas.Position + pin / resolution * atlas.Size, Warp(pin), keys[place.Id]));
                AdjustedCount++;
            }

            rows[district] = row.OrderBy(s => s.Key).ToArray();
            table.SetPixel(0, district, new Color(row.Count, 0, 0));
            for (int i = 0; i < row.Count; ++i)
            {
                Site site = rows[district][i];
                sites.Add(site.Id, site);
                table.SetPixel(i + 1, district, new Color(site.Metric.X, site.Metric.Y, site.Key));
            }
        }

        Table = ImageTexture.CreateFromImage(table);
    }

    public int Key(EntityId id) => sites[id].Key;
    public Vector2 Position(EntityId id) => sites[id].Position;

    public EntityId? At(Vector2 uv, int district)
    {
        if (district <= 0 || district >= rows.Length)
        {
            return null;
        }

        Vector2 query = Warp(uv * resolution);
        float distance = float.PositiveInfinity;
        EntityId? found = null;
        foreach (Site site in rows[district])
        {
            float candidate = query.DistanceSquaredTo(site.Metric);
            if (candidate < distance)
            {
                distance = candidate;
                found = site.Id;
            }
        }
        return found;
    }

    // Match locality_metric in CampaignRelief.gdshader. Apply the same small
    // deformation to sites and queries so each site remains inside its own cell.
    private static Vector2 Warp(Vector2 p) => p + new Vector2(
        1.7f * Mathf.Sin(.17f * p.Y + .047f * p.X) + .47f * Mathf.Sin(.53f * p.Y - .31f * p.X),
        1.6f * Mathf.Sin(.19f * p.X - .058f * p.Y) + .43f * Mathf.Sin(.57f * p.X + .24f * p.Y));

    private static Vector2 NearestFreeCell(Image mask, int district, Vector2 origin, List<Vector2> occupied)
    {
        int cx = (int)origin.X;
        int cy = (int)origin.Y;
        Vector2 result = default;
        float best = float.PositiveInfinity;
        int width = mask.GetWidth();
        int height = mask.GetHeight();
        void Consider(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height || mask.GetPixel(x, y).G8 != district)
            {
                return;
            }

            Vector2 point = new(x + .5f, y + .5f);
            float distance = point.DistanceSquaredTo(origin);
            if (distance < best && !occupied.Any(other => other.DistanceSquaredTo(point) < 16))
            {
                best = distance;
                result = point;
            }
        }

        for (int radius = 0; radius < Math.Max(width, height) && radius * radius <= best; radius++)
        {
            for (int i = -radius; i <= radius; i++)
            {
                Consider(cx + i, cy - radius);
                Consider(cx + i, cy + radius);
            }
            for (int i = 1 - radius; i < radius; i++)
            {
                Consider(cx - radius, cy + i);
                Consider(cx + radius, cy + i);
            }
        }

        return float.IsFinite(best) ? result
            : throw new InvalidDataException($"No available locality cell in atlas district {district}.");
    }
}
