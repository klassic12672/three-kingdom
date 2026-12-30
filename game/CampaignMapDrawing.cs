using Godot;
using Simulation.Core;

namespace Game.Presentation;

public partial class CampaignMapView
{
    private static readonly Color Ink = new("#172825");
    private static readonly Color Lacquer = new("#142726f5");
    private static readonly Color Gold = new("#e7c07c");
    private static readonly Color Paper = new("#ffedc9");
    private static readonly Color Vermilion = new("#ac422c");
    private readonly FontVariation inscription = new()
    {
        BaseFont = new SystemFont { FontNames = ["AppleMyungjo", "Batang", "Noto Serif CJK KR", "Georgia"] },
        VariationEmbolden = .85f,
    };
    private readonly SystemFont roman = new() { FontNames = ["Georgia", "Cambria", "Times New Roman"], FontWeight = 650 };
    private Font Display => locale == "ko-KR" ? inscription : roman;

    private void DrawAtlas(Target shown)
    {
        ReservePanels(shown);
        if (OverviewVisible)
        {
            DrawCapital();
        }
        else
        {
            DrawNetwork();
        }

        DrawGeographicNames();
        DrawFrame();
        DrawFurniture(shown);
    }

    private static Vector2 TextSize(Font font, string name, int size) =>
        font.GetStringSize(name, HorizontalAlignment.Left, -1, size);

    private void CenterText(Font font, Vector2 place, string name, int size, Color color, int halo = 0, Color? outline = null)
    {
        Vector2 start = (place + new Vector2(-TextSize(font, name, size).X,
            font.GetAscent(size) - font.GetDescent(size)) * .5f).Round();
        if (halo > 0)
        {
            DrawStringOutline(font, start, name, HorizontalAlignment.Left, -1, size, halo, outline ?? Paper);
        }

        DrawString(font, start, name, HorizontalAlignment.Left, -1, size, color);
    }

    // The pins are placed separately from the lettering. At national scale the names
    // sit in open space inside their province instead of stacking at administrative seats.
    private static Vector2 LetteringPosition(Region a) => a.Id.Value switch
    {
        "region:later_han/a001" => new(706, 403),
        "region:later_han/ae001" => new(1045, 418),
        "region:later_han/aj001" => new(1052, 316),
        "region:later_han/ap001" => new(782, 608),
        "region:later_han/aw001" => new(1006, 587),
        "region:later_han/bc001" => new(521, 612),
        "region:later_han/bo001" => new(406, 241),
        "region:later_han/ca001" => new(746, 227),
        "region:later_han/cj001" => new(1067, 207),
        "region:later_han/cu001" => new(763, 830),
        "region:later_han/h001" => new(948, 452),
        "region:later_han/n001" => new(934, 296),
        "region:later_han/w001" => new(951, 364),
        _ => new(a.Anchor.X, a.Anchor.Y),
    };

    private Rect2 Canvas => new(18, 72, Size.X - 36, Size.Y - 94);
    private bool Available(Rect2 label) =>
        Canvas.Encloses(label) && !occupied.Any(other => other.Intersects(label));

    private void DrawGeographicNames()
    {
        var graph = world!.Graph.Definition;
        if (zoom < 2.2f || selection.Tier == GeographicAreaKind.Region)
        {
            foreach (Region region in graph.Regions)
            {
                Target item = new(region.Id, GeographicAreaKind.Region);
                if (zoom >= 2.2f && selection != item)
                {
                    continue;
                }

                string name = Localize(region.NameKey);
                if (locale == "en-US")
                {
                    name = name.ToUpperInvariant();
                }

                int size = locale == "ko-KR" ? 27 : 21;
                if (zoom >= 1.4f)
                {
                    size += 2;
                }
                Vector2 p = Screen(LetteringPosition(region));
                bool active = selection == item || hover == item;
                Vector2 extent = new(TextSize(Display, name, size).X + 7, size + 7);
                Rect2 rect = new(p - extent * .5f, extent);
                if (!Available(rect))
                {
                    continue;
                }

                occupied.Add(rect);
                hits.Add((rect, item));
                Wash(p, new Vector2(extent.X + 47, extent.Y + 33), new Color("#ffedbeac"));
                CenterText(Display, p, name, size, active ? Vermilion : new Color("#30231a"), 4, new Color("#fff0c9f4"));
                if (active)
                {
                    DrawLine(p + new Vector2(-20, 18), p + new Vector2(20, 18), Vermilion, 2, true);
                }
            }
        }

        if (zoom >= 1.65f || selection.Tier == GeographicAreaKind.District)
        {
            foreach (District district in graph.Districts)
            {
                DrawPlace(district.Id, Project(district.Anchor), GeographicAreaKind.District, district.NameKey, district.LabelKey);
            }
        }

        if (zoom >= PointThreshold || selection.Tier == GeographicAreaKind.Locality)
        {
            foreach (Locality locality in graph.Localities)
            {
                DrawPlace(locality.Id, LocalityScreen(locality), GeographicAreaKind.Locality, locality.NameKey, locality.LabelKey);
            }
        }
    }

    private float PointThreshold => MapMode == CampaignMapMode.Administration ? 3.55f : 5.7f;

    private static readonly int[] NameSides = [1, -1];

    private void DrawPlace(EntityId id, Vector2 p, GeographicAreaKind tier, EntityId nameKey, EntityId labelKey)
    {
        if (!Canvas.HasPoint(p))
        {
            return;
        }

        bool district = tier == GeographicAreaKind.District;
        Target item = new(id, tier);
        bool active = selection == item || hover == item;
        // Several county seats coincide with a strategic stop. The selected
        // territory and inspector are sufficient there, so keep the stop readable.
        if (active && !district && hits.Any(hit => hit.Item.Stop.HasValue && hit.Bounds.HasPoint(p)))
        {
            return;
        }
        if (!active && (zoom < (district ? 1.65f : PointThreshold) || occupied.Any(a => a.Grow(3).HasPoint(p))))
        {
            return;
        }

        float r = district ? 4 : 2f;
        Rect2 dot = new(p - Vector2.One * 5, Vector2.One * 10);
        if (district)
        {
            DrawDiamond(p, r + 2, Ink);
            DrawDiamond(p, r, active ? Gold : Paper);
            DrawDiamond(p, r - 2, Vermilion);
        }
        else
        {
            DrawCircle(p, r + .5f, Ink with { A = .75f }, true, -1, true);
            DrawCircle(p, r - .65f, Paper, true, -1, true);
        }

        if (active)
        {
            DrawArc(p, 8, 0, Mathf.Tau, 28, Vermilion, 2, true);
        }

        hits.Add((dot.Grow(2), item));
        occupied.Add(dot);
        if (active || (district ? zoom >= 2.15f : zoom >= (MapMode == CampaignMapMode.Administration ? 4.4f : 11.5f)))
        {
            string name = district ? AreaDisplayName(nameKey, labelKey) : Localize(nameKey);
            int size = district ? 16 : 13;
            Font font = district ? Display : ThemeDB.FallbackFont;
            float w = TextSize(font, name, size).X;
            foreach (int direction in NameSides)
            {
                Vector2 c = p + new Vector2(direction * (w * .5f + 10), 0);
                Rect2 rect = new(c.X - w * .5f - 3, c.Y - size * .5f - 3, w + 6, size + 6);
                if (!Available(rect))
                {
                    continue;
                }

                Wash(c, new Vector2(w + 25, 31), new Color("#f7e4b7a3"));
                CenterText(font, c, name, size, active ? Vermilion : Ink, 3, Paper);
                occupied.Add(rect.Grow(2));
                hits.Add((rect, item));
                break;
            }
        }
    }

    private readonly GradientTexture2D wash = new()
    {
        Width = 128,
        Height = 64,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(.5f, .5f),
        FillTo = new Vector2(1, .5f),
        Gradient = new Gradient
        {
            Offsets = [0, .54f, 1],
            Colors = [Colors.White, new Color(1, 1, 1, .65f), new Color(1, 1, 1, 0)],
        },
    };

    private void Wash(Vector2 at, Vector2 size, Color color) =>
        DrawTextureRect(wash, new Rect2(at - size * .5f, size), false, color);

    private void DrawDiamond(Vector2 p, float r, Color color)
    {
        DrawColoredPolygon([p + Vector2.Up * r, p + Vector2.Right * r, p + Vector2.Down * r, p + Vector2.Left * r], color);
    }

    private void DrawCapital()
    {
        if (!world!.Graph.TryGetStop(Capital, out RouteStop? stop))
        {
            DrawNetwork();
            return;
        }

        Vector2 p = Project(stop.Position);
        bool active = hover.Stop == Capital;
        float r = active ? 30 : 25;
        string name = Localize(stop.NameKey);
        int size = locale == "ko-KR" ? 16 : 14;
        float boxWidth = TextSize(Display, name, size).X + 30;
        Rect2 tag = new(p.X - boxWidth * .5f, p.Y + 22, boxWidth, 26);
        Wash(p, new Vector2(97, 91), new Color("#ffe185db"));
        DrawCircle(p, r + 2, new Color("#46261884"), true, -1, true);
        DrawCircle(p, r, new Color("#f8d589cf"), true, -1, true);
        DrawArc(p, r - 2, 0, Mathf.Tau, 60, Ink, 1.35f, true);
        DrawLandmark(stop.StopType, p + Vector2.Up * 3, active ? 64 : 56, ModeColor(stop, presentedLocations[stop.Id]), active);
        Plaque(tag, active ? Vermilion : Lacquer);
        CenterText(Display, tag.GetCenter() + Vector2.Left * 8, name, size, Paper);
        Vector2 plus = new(tag.End.X - 14, tag.GetCenter().Y - 1);
        DrawArc(plus, 4, 0, Mathf.Tau, 20, Gold, 1.6f, true);
        DrawLine(plus + new Vector2(3, 3), plus + new Vector2(7, 7), Gold, 2, true);
        var icon = new Rect2(p - Vector2.One * r, Vector2.One * r * 2);
        occupied.Add(icon.Grow(3));
        occupied.Add(tag.Grow(3));
        hits.Add((icon, new(Capital)));
        hits.Add((tag, new(Capital)));
    }

    // The original scenario deliberately offsets stops from county seats. Attach
    // the two water symbols to the drawn banks without moving any simulation entity.
    private static Vector2 Pin(RouteStop stop) => stop.Id.Value switch
    {
        "stop:year191/mengjin_port" => new(811, 392.4f),
        "stop:year191/yellow_river_ferry" => new(840, 399.8f),
        _ => new(stop.Position.X, stop.Position.Y),
    };

    private Vector2[] RoutePath(Route route)
    {
        Vector2 a = Pin(GetStop(route.FromStopId));
        Vector2 b = Pin(GetStop(route.ToStopId));
        Vector2[] bends = route.Id.Value switch
        {
            "route:year191/mengjin_ferry" => [new(816, 394), new(824, 397), new(830, 397.3f), new(837, 400)],
            "route:year191/luoyang_mengjin" => [new(822, 404), new(816, 401)],
            "route:year191/luoyang_hulao" => [new(839, 406), new(845, 404)],
            "route:year191/hulao_xingyang" => [new(862, 404), new(868, 403), new(875, 406)],
            "route:year191/xingyang_yingyin" => [new(877, 414), new(877, 419)],
            "route:year191/hulao_yingyin" => [new(856, 411), new(863, 418), new(869, 420)],
            "route:year191/yingyin_chenliu" => [new(886, 421), new(894, 414)],
            "route:year191/yingyin_songshan" => [new(880, 436), new(887, 435)],
            "route:year191/songshan_luoyang" => [new(877, 444), new(860, 436), new(854, 428), new(837, 420)],
            "route:year191/ferry_hulao" => [new(846, 398)],
            _ => [],
        };
        Vector2[] line = [a, .. bends, b];
        List<Vector2> result = [Screen(a)];
        for (int i = 0; i < line.Length - 1; i++)
        {
            for (int step = 1; step <= 8; step++)
            {
                result.Add(Screen(line[i].CubicInterpolate(line[i + 1], line[Math.Max(0, i - 1)],
                    line[Math.Min(line.Length - 1, i + 2)], step / 8f)));
            }
        }
        return result.ToArray();
    }

    private bool HighlightStop(RouteStop stop) => selection.Stop == stop.Id || hover.Stop == stop.Id ||
        (selection.Tier == GeographicAreaKind.Locality && selection.Id == stop.LocalityId);

    private void DrawNetwork()
    {
        foreach (Route route in world!.Graph.Definition.Routes)
        {
            Vector2[] path = RoutePath(route);
            routes.Add((route.Id, path));
            DrawRoute(route, path);
        }

        float size = Math.Clamp(zoom * 5f, 15, 54);
        foreach (RouteStop stop in world.Graph.Definition.Stops)
        {
            Vector2 p = Screen(Pin(stop));
            if (!new Rect2(Vector2.Zero, Size).Grow(size).HasPoint(p))
            {
                continue;
            }

            Target item = new(stop.Id);
            bool active = HighlightStop(stop);
            KnownLocationPresentationState data = presentedLocations[stop.Id];
            Color accent = ModeColor(stop, data);
            float s = active ? size * 1.12f : size;
            float radius = s * .5f;
            if (active)
            {
                DrawCircle(p, radius + 4, new Color("#fff3a87c"), true, -1, true);
                DrawArc(p, radius + 3, 0, Mathf.Tau, 48, Paper, 4, true);
                DrawArc(p, radius + 3, 0, Mathf.Tau, 48, Vermilion, 2, true);
            }

            if (zoom >= 4.2f)
            {
                DrawLandmark(stop.StopType, p, s, accent, active);
            }
            else
            {
                DrawCircle(p, radius * .74f, Ink, true, -1, true);
                DrawCircle(p, radius * .60f, accent, true, -1, true);
                DrawCircle(p, radius * .52f, Paper, false, 1, true);
            }

            if (data.PoliticalState.Occupied == true &&
                MapMode is CampaignMapMode.PoliticalControl or CampaignMapMode.Administration)
            {
                Vector2 badge = p + new Vector2(radius * .84f, -radius * .64f);
                float length = Math.Clamp(radius * .15f, 2.3f, 4.2f);
                DrawCircle(badge, length * 2.3f, Paper, true, -1, true);
                Vector2 offset = Vector2.One * length;
                DrawLine(badge - offset, badge + offset, Vermilion, 2.8f, true);
                DrawLine(badge - offset.Orthogonal(), badge + offset.Orthogonal(), Vermilion, 2.8f, true);
            }
            if (MapMode == CampaignMapMode.Administration && data.PoliticalState.LocalAcceptance is int acceptance)
            {
                DrawArc(p, radius + 1, -Mathf.Pi * .5f, -Mathf.Pi * .5f + Mathf.Tau * acceptance / 1000, 48, Heat(acceptance, 1000), 3, true);
            }

            Rect2 rect = new(p - new Vector2(s * .54f, s * .46f), new Vector2(s * 1.08f, s * .92f));
            hits.Add((rect, item));
            occupied.Add(rect);
        }

        foreach (RouteStop stop in world.Graph.Definition.Stops.OrderByDescending(HighlightStop))
        {
            Target target = new(stop.Id);
            bool active = HighlightStop(stop);
            if (zoom < 3.7f && !active)
            {
                continue;
            }
            Vector2 p = Screen(Pin(stop));
            if (!Canvas.HasPoint(p))
            {
                continue;
            }
            string text = Localize(stop.NameKey);
            int sz = locale == "ko-KR" ? 16 : 14;
            float w = TextSize(Display, text, sz).X + 31;
            float shift = size * .47f + 15;
            Vector2[] options = [new(0, shift), new(0, -shift), new(w * .5f + shift, 0), new(-w * .5f - shift, 0)];
            foreach (Vector2 offset in options)
            {
                Rect2 label = new(p + offset - new Vector2(w * .5f, 13), new Vector2(w, 26));
                if (!Available(label))
                {
                    continue;
                }

                Plaque(label, active ? Vermilion : Lacquer);
                DrawDiamond(label.Position + new Vector2(12, 13), 5, ModeColor(stop, presentedLocations[stop.Id]));
                CenterText(Display, label.GetCenter() + Vector2.Right * 7, text, sz, Paper);
                occupied.Add(label.Grow(3));
                hits.Add((label, target));
                break;
            }
        }

        if (MapMode == CampaignMapMode.Routes)
        {
            foreach (var (id, path) in routes)
            {
                Route route = world.Graph.Definition.Routes.Single(r => r.Id == id);
                string name = Localize(route.NameKey);
                Vector2 p = path[path.Length / 2];
                Vector2 extent = TextSize(ThemeDB.FallbackFont, name, 12) + new Vector2(6, 2);
                Rect2 rect = new(p - extent * .5f, extent);
                if (Available(rect))
                {
                    CenterText(ThemeDB.FallbackFont, p, name, 12, Paper, 3, Ink);
                    occupied.Add(rect);
                    hits.Add((rect, new(id, IsRoute: true)));
                }
            }
        }
        foreach (var (_, path) in routes)
        {
            for (int i = 1; i < path.Length; i++)
            {
                var segment = new Rect2(path[i - 1], path[i] - path[i - 1]).Abs().Grow(4);
                if (Canvas.Intersects(segment))
                {
                    occupied.Add(segment);
                }
            }
        }
    }

    private void DrawRoute(Route route, Vector2[] path)
    {
        KnownRoutePresentationState state = presentedRoutes[route.Id];
        bool active = selection.Route == route.Id || hover.Route == route.Id ||
            selection.Stop == route.FromStopId || selection.Stop == route.ToStopId;
        bool supply = MapMode == CampaignMapMode.Supply;
        Color color = MapMode switch
        {
            CampaignMapMode.Routes => RouteTypeColor(route.RouteType),
            CampaignMapMode.Supply when state.EffectiveSupplyThroughput.HasValue => SupplyRouteColor(state),
            CampaignMapMode.Supply => UnknownColor,
            _ when state.ControlState is RouteControlState control => RouteControlColor(control),
            _ => new Color("#887456"),
        };
        float width = (supply ? SupplyWidth(state.EffectiveSupplyThroughput) : 3) * Math.Clamp(zoom / 6, .50f, 1);
        if (active)
        {
            DrawPolyline(path, new Color("#ffed9b"), width + 9, true);
        }

        DrawPolyline(path, new Color("#423526e3"), width + 3, true);
        if (supply && state.Capacity is int capacity)
        {
            DrawPolyline(path, Ink, SupplyWidth(capacity) + 4, true);
            if (state.SupplyThroughput is int throughput)
            {
                DrawPolyline(path, Gold, SupplyWidth(throughput) + 1.5f, true);
            }
        }

        DrawPolyline(path, active ? new Color("#f79835") : color, width, true);
        if (route.RouteType != RouteType.Road)
        {
            Dash(path, Paper, 1.4f, route.RouteType == RouteType.River ? 3 : 6, 1f);
        }

        if (supply && state.DisruptionPermille is > 0)
        {
            Dash(path, new Color("#e83f26"), width + 1, 7, state.DisruptionPermille.Value / 1000f);
        }
    }

    private void Dash(Vector2[] line, Color color, float width, float dashLength, float fraction)
    {
        float total = 0;
        for (int i = 1; i < line.Length; i++)
        {
            total += line[i].DistanceTo(line[i - 1]);
        }

        float traveled = 0;
        float bound = fraction * total;
        for (int i = 1; i < line.Length && traveled < bound; i++)
        {
            Vector2 a = line[i - 1];
            Vector2 b = line[i];
            float length = a.DistanceTo(b);
            if (length < .01f)
            {
                continue;
            }
            float end = Math.Min(traveled + length, bound);
            float cursor = traveled;
            while (cursor < end)
            {
                int phase = (int)Math.Floor(cursor / dashLength);
                float next = Math.Min(end, (phase + 1) * dashLength);
                if (phase % 2 == 0)
                {
                    DrawLine(a.Lerp(b, (cursor - traveled) / length), a.Lerp(b, (next - traveled) / length), color, width, true);
                }
                cursor = next;
            }
            traveled += length;
        }
    }
}
