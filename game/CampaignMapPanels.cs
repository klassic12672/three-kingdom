using Godot;
using Simulation.Core;

namespace Game.Presentation;

public partial class CampaignMapView
{
    private Rect2 inspector;
    private Rect2 legend;
    private Rect2 navigation;
    private int navigationHover = -1;
    private static readonly int[] ButtonEdges = [0, 44, 89, 164, 213];
    private Vector2 CompassCenter => new(Size.X - 88, Size.Y - 144);
    private Target PanelTarget(Target shown) =>
        shown.Preview || (OverviewVisible && !selection.Id.HasValue && shown.Stop == Capital) ? default : shown;

    private void ReservePanels(Target shown)
    {
        float height = MapMode is CampaignMapMode.PoliticalControl or CampaignMapMode.Administration ? 82 : 58;
        legend = new(24, Size.Y - height - 24, Math.Min(Size.X - 305, 574), height);
        navigation = new(Size.X - 237, Size.Y - 72, 213, 48);
        occupied.Add(legend);
        occupied.Add(navigation);
        occupied.Add(new Rect2(Size.X - 140, Size.Y - 196, 104, 104));
        var target = PanelTarget(shown);
        inspector = default;
        if (!target.Id.HasValue)
        {
            return;
        }

        float panelHeight = target.Tier switch
        {
            GeographicAreaKind.Locality => 172,
            not null => 122,
            _ => target.IsRoute ? 213 : 239,
        };
        inspector = new(Size.X - 413, 80, 389, panelHeight);
        if (OverviewVisible && target.Tier.HasValue)
        {
            inspector = new(24, legend.Position.Y - panelHeight - 12, 315, panelHeight);
        }
        else if (target.Id is EntityId id)
        {
            float anchor = target.Tier switch
            {
                GeographicAreaKind.Region when world!.Graph.TryGetRegion(id, out Region? r) => Screen(LetteringPosition(r)).X,
                GeographicAreaKind.District when world!.Graph.TryGetDistrict(id, out District? d) => Project(d.Anchor).X,
                GeographicAreaKind.Locality when world!.Graph.TryGetLocality(id, out Locality? l) => LocalityScreen(l).X,
                _ when target.IsRoute && world!.Graph.TryGetRoute(id, out Route? route) =>
                    Screen((Pin(GetStop(route.FromStopId)) + Pin(GetStop(route.ToStopId))) * .5f).X,
                _ => Screen(Pin(GetStop(id))).X,
            };
            if (anchor > Size.X * .5f)
            {
                inspector = new(24, 80, inspector.Size.X, inspector.Size.Y);
            }
        }
        occupied.Add(inspector);
    }

    private void Plaque(Rect2 rect, Color fill)
    {
        DrawRect(new Rect2(rect.Position + new Vector2(1, 3), rect.Size), new Color("#1c160e47"));
        DrawRect(rect, fill);
        DrawRect(rect.Grow(-1), Gold with { A = .72f }, false, 1);
    }

    private void DrawFrame()
    {
        DrawRect(new Rect2(0, 0, Size.X, 59), new Color("#132423"));
        DrawLine(new(0, 57), new(Size.X, 57), new Color("#cca462"), 2);
        DrawLine(new(0, 60), new(Size.X, 60), new Color("#42331a87"), 2);
        Rect2 stamp = new(23, 10, 36, 36);
        DrawRect(stamp, Vermilion);
        DrawRect(stamp.Grow(-3), Paper, false, 1);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 c = stamp.GetCenter();
            Vector2[] knot = [new(1, -6), new(6, -6), new(6, -1), new(1, -1), new(1, 10), new(11, 10),
                new(11, -11), new(1, -11)];
            DrawPolyline(knot.Select(p => c + p * new Vector2(side, 1)).ToArray(), Paper, 1.75f, true);
            DrawLine(c + new Vector2(6 * side, 10), c + new Vector2(6 * side, 3), Paper, 2);
        }

        DrawRect(new Rect2(8, 64, Size.X - 16, Size.Y - 72), new Color("#ffda8d9c"), false, 1);
        foreach (int x in new[] { -1, 1 })
        {
            foreach (int y in new[] { -1, 1 })
            {
                Vector2 q = new(x > 0 ? 9 : Size.X - 9, y > 0 ? 65 : Size.Y - 9);
                Vector2[] motif = [new(0, 41), new(0, 12), new(17, 12), new(17, 17), new(12, 17),
                    new(12, 0), new(41, 0)];
                DrawPolyline(motif.Select(p => q + p * new Vector2(x, y)).ToArray(), Gold, 2, true);
            }
        }
    }

    private void DrawFurniture(Target shown)
    {
        Font ui = ThemeDB.FallbackFont;
        Plaque(legend, Lacquer);
        Vector2 corner = legend.Position;
        DrawDiamond(corner + new Vector2(19, 18), 6, Gold);
        DrawDiamond(corner + new Vector2(19, 18), 3, Ink);
        DrawString(Display, corner + new Vector2(33, 24), ModeName(MapMode), HorizontalAlignment.Left, -1, 17, Paper);
        string hint = MapMode is CampaignMapMode.Routes or CampaignMapMode.Supply
            ? LegendHint() : $"{Ui("field/stop")} · {LegendHint()}";
        int hintSize = TextSize(ui, hint, 12).X > legend.Size.X - 30 ? 11 : 12;
        DrawString(ui, corner + new Vector2(17, 45), hint, HorizontalAlignment.Left, legend.Size.X - 28, hintSize, new Color("#d9d6bb"));
        string shortcut = OverviewVisible ? NavigationHint(0) : NavigationHint(2);
        DrawString(ui, corner + new Vector2(190, 23), shortcut, HorizontalAlignment.Right, legend.Size.X - 208, 12, Gold);
        if (MapMode == CampaignMapMode.PoliticalControl)
        {
            float left = 22;
            foreach (var controller in presentedLocations.Values
                .Where(entry => entry.Intelligence >= IntelligenceLevel.Rumored)
                .Select(entry => entry.PoliticalState.ControllerId).OfType<EntityId>().Distinct().Order())
            {
                string name = Localize(controller);
                float width = TextSize(ui, name, 13).X;
                if (left + width + 24 > legend.Size.X)
                {
                    break;
                }
                DrawDiamond(corner + new Vector2(left, 64), 5, IdColor(controller));
                DrawString(ui, corner + new Vector2(left + 10, 69), name, HorizontalAlignment.Left, -1, 13, Paper);
                left += width + 37;
            }
            DrawString(ui, corner + new Vector2(260, 69), Ui("navigation_hint"), HorizontalAlignment.Right, legend.Size.X - 278, 12, Gold);
        }
        else if (MapMode == CampaignMapMode.Administration)
        {
            DrawBoundaryLegend(corner + new Vector2(17, 65));
        }
        DrawCompass(CompassCenter);
        Plaque(navigation, Lacquer);
        Vector2 n = navigation.Position;
        if (navigationHover >= 0)
        {
            float left = ButtonEdges[navigationHover];
            DrawRect(new Rect2(n.X + left + 2, n.Y + 2, ButtonEdges[navigationHover + 1] - left - 4, 44),
                new Color("#dbaa5245"));
        }
        foreach (int x in ButtonEdges[1..^1])
        {
            DrawLine(n + new Vector2(x, 9), n + new Vector2(x, 39), new Color("#b29b6e88"), 1);
        }
        Vector2 target = n + new Vector2(22, 24);
        DrawArc(target, 8, 0, Mathf.Tau, 32, Gold, 1.5f, true);
        DrawDiamond(target, 4, Gold);
        for (int i = 0; i < 4; i++)
        {
            Vector2 dir = Vector2.Up.Rotated(i * Mathf.Pi / 2);
            DrawLine(target + dir * 8, target + dir * 13, Gold, 1.5f);
        }
        CenterText(ui, n + new Vector2(66, 23), "−", 23, Paper);
        CenterText(ui, n + new Vector2(127, 24), $"{zoom:0.0}×", 15, Gold);
        CenterText(ui, n + new Vector2(188, 23), "+", 23, Paper);

        Target item = PanelTarget(shown);
        if (item.Id is not EntityId id)
        {
            return;
        }
        Plaque(inspector, Lacquer);
        if (item.Tier is GeographicAreaKind kind)
        {
            DrawAreaInspector(id, kind, inspector);
        }
        else if (item.IsRoute)
        {
            DrawRouteInspector(id, inspector);
        }
        else
        {
            DrawStopInspector(id, inspector);
        }
    }

    private void DrawBoundaryLegend(Vector2 start)
    {
        void Sample(string text, float weight, bool visible)
        {
            Color color = visible ? Gold : Gold with { A = .36f };
            DrawLine(start, start + new Vector2(24, 0), color, weight, true);
            DrawString(ThemeDB.FallbackFont, start + new Vector2(31, 5), text,
                HorizontalAlignment.Left, -1, 13, visible ? Paper : color);
            start.X += 56 + TextSize(ThemeDB.FallbackFont, text, 13).X;
        }

        Sample(Localize(new("loc:admin/zhou")), 4, grouping is not null);
        Sample($"{Localize(new("loc:admin/jun"))}/{Localize(new("loc:admin/guo"))}", 2.5f, grouping is not null && zoom >= 1.65f);
        Sample(Localize(new("loc:admin/xian")), 1, ShowLocalities);
    }

    private void DrawCompass(Vector2 p)
    {
        DrawCircle(p, 48, new Color("#142c2db9"), true, -1, true);
        foreach (float r in new[] { 31f, 35f, 46f })
        {
            DrawArc(p, r, 0, Mathf.Tau, 96, Gold, 1.0f, true);
        }
        for (int j = 0; j < 32; ++j)
        {
            Vector2 v = Vector2.Up.Rotated(j * Mathf.Tau / 32);
            DrawLine(p + v * 37, p + v * (j % 4 == 0 ? 45 : 40), Gold, 1.1f, true);
        }
        for (int i = 0; i < 8; ++i)
        {
            Vector2 v = Vector2.Up.Rotated(i * Mathf.Tau / 8);
            float len = i % 2 == 0 ? 33 : 22;
            Vector2 tip = p + v * len;
            Vector2 offset = v.Orthogonal() * 4.5f;
            DrawColoredPolygon([tip, p + offset, p], i == 0 ? new Color("#e2703e") : Paper);
            DrawColoredPolygon([tip, p - offset, p], i == 0 ? Vermilion : new Color("#b68e4f"));
        }
        DrawCircle(p, 5, Ink);
        DrawCircle(p, 3, Gold);
    }

    private int NavigationAt(Vector2 p)
    {
        if (p.DistanceSquaredTo(CompassCenter) <= 48 * 48)
        {
            return 2;
        }
        if (navigation.HasPoint(p))
        {
            return Array.FindLastIndex(ButtonEdges, edge => edge <= p.X - navigation.Position.X);
        }
        return -1;
    }

    public override string _GetTooltip(Vector2 atPosition) => NavigationHint(NavigationAt(atPosition));

    private string NavigationHint(int button) => button switch
    {
        0 when world is not null && world.Graph.TryGetStop(Capital, out RouteStop? city) =>
            $"{Localize(city.NameKey)}  [{OS.GetKeycodeString(Key.Space)}]",
        2 => $"1.0×  [{OS.GetKeycodeString(Key.Home)}]",
        1 or 3 => Ui("navigation_hint"),
        _ => "",
    };

    private bool HandleMapControl(Vector2 p)
    {
        int button = NavigationAt(p);
        if (button >= 0)
        {
            if (button == 0)
            {
                ClearSelection();
                FocusCampaign();
            }
            else if (button == 1)
            {
                StepZoom(1 / 1.32f);
            }
            else if (button == 2)
            {
                ShowOverview();
            }
            else
            {
                StepZoom(1.32f);
            }
            return true;
        }

        if (inspector.HasArea() && inspector.HasPoint(p))
        {
            ClearSelection();
            return true;
        }

        return legend.HasPoint(p);
    }

    private void DrawStopInspector(EntityId stopId, Rect2 panel)
    {
        RouteStop stop = GetStop(stopId);
        KnownLocationPresentationState presentation = presentedLocations[stop.Id];
        KnownLocationState political = presentation.PoliticalState;
        string location = world!.Graph.TryGetLocality(stop.LocalityId, out Locality? seat)
            ? AreaDisplayName(seat.NameKey, seat.LabelKey) : Ui("value/unknown");
        string[] lines =
        [
            Localize(stop.NameKey),
            $"{Ui("field/stop")}: {StopTypeName(stop.StopType)} · {Ui("field/terrain")}: {TerrainName(stop.Terrain)}",
            $"{Ui("field/controller")}: {KnownController(political)} · {Ui("field/legal_appointee")}: {KnownOptionalId(political.LegalAppointeeId, political.Intelligence >= IntelligenceLevel.Observed)}",
            $"{Ui("field/local_acceptance")}: {KnownNumber(political.LocalAcceptance)} · {Ui("field/occupation")}: {KnownBoolean(political.Occupied)}",
            $"{Ui("field/claims")}: {KnownClaims(political)} · {Ui("field/stores")}: {KnownNumber(presentation.Stores)}",
            $"{Ui("field/daily_production")}: {KnownNumber(presentation.DailyProduction)}",
            $"{Ui("field/stationed_demand")}: {KnownNumber(presentation.StationedArmyDailyDemand)} · {Ui("field/shortage")}: {KnownNumber(presentation.StationedArmyDailyShortage)}",
            $"{Ui("field/intelligence")}: {IntelligenceName(presentation.Intelligence)} · {Ui("field/locality")}: {location}",
        ];
        DrawInspectorLines(panel, lines);
    }

    private void DrawRouteInspector(EntityId routeId, Rect2 panel)
    {
        Route route = world!.Graph.Definition.Routes.Single(item => item.Id == routeId);
        KnownRoutePresentationState state = presentedRoutes[routeId];
        string[] lines =
        [
            Localize(route.NameKey),
            $"{Ui("field/route")}: {RouteTypeName(route.RouteType)} · {Ui("field/traversal_cost")}: {route.TraversalCost:N0}",
            $"{Ui("field/capacity")}: {KnownNumber(state.Capacity)} · {Ui("field/supply_throughput")}: {KnownNumber(state.SupplyThroughput)}",
            $"{Ui("field/effective_throughput")}: {KnownNumber(state.EffectiveSupplyThroughput)} · {Ui("field/available")}: {KnownBoolean(state.AvailableToObserver)}",
            $"{Ui("field/transport")}: {string.Join(", ", route.PermittedModes.Select(TransportName))}",
            $"{Ui("field/control")}: {(state.ControlState is RouteControlState control ? ControlName(control) : Ui("value/unknown"))}",
            $"{Ui("field/disruption")}: {(state.DisruptionPermille is int disruption ? $"{disruption / 10f:0.#}%" : Ui("value/unknown"))}",
        ];
        DrawInspectorLines(panel, lines);
    }

    private void DrawAreaInspector(EntityId areaId, GeographicAreaKind kind, Rect2 panel)
    {
        string[] lines = kind switch
        {
            GeographicAreaKind.Region when world!.Graph.TryGetRegion(areaId, out Region? region) =>
            [
                AreaDisplayName(region.NameKey, region.LabelKey),
                $"{Ui("field/tier")}: {Ui("field/region")}",
                $"{Ui("field/contains")}: {world.Graph.Definition.Districts.Count(item => item.RegionId == region.Id)} {Ui("field/districts")}",
            ],
            GeographicAreaKind.District when world!.Graph.TryGetDistrict(areaId, out District? district) =>
            [
                AreaDisplayName(district.NameKey, district.LabelKey),
                $"{Ui("field/tier")}: {Ui("field/district")}",
                $"{Ui("field/contains")}: {world.Graph.Definition.Localities.Count(item => item.DistrictId == district.Id)} {Ui("field/localities")}",
            ],
            GeographicAreaKind.Locality when world!.Graph.TryGetLocality(areaId, out Locality? locality)
                && world.Graph.TryGetDistrict(locality.DistrictId, out District? parent)
                && world.Graph.TryGetRegion(parent.RegionId, out Region? province) =>
            [
                AreaDisplayName(locality.NameKey, locality.LabelKey),
                $"{Ui("field/region")}: {Localize(province.NameKey)}",
                $"{Ui("field/district")}: {AreaDisplayName(parent.NameKey, parent.LabelKey)}",
                $"{Ui("field/terrain")}: {TerrainName(locality.Terrain)}",
                LocalityStops(locality.Id),
            ],
            _ => [Ui("value/unknown")],
        };
        DrawInspectorLines(panel, lines);
    }

    private string LocalityStops(EntityId localityId)
    {
        string[] names = world!.Graph.Definition.Stops
            .Where(stop => stop.LocalityId == localityId)
            .Select(stop => Localize(stop.NameKey)).ToArray();
        return $"{Ui("field/stops")} ({names.Length}): {(names.Length == 0 ? Ui("value/none") : string.Join(", ", names))}";
    }

    private void DrawInspectorLines(Rect2 panel, IReadOnlyList<string> lines)
    {
        Vector2 p = panel.Position;
        DrawDiamond(p + new Vector2(22, 24), 7, Vermilion);
        DrawDiamond(p + new Vector2(22, 24), 3, Gold);
        DrawString(Display, p + new Vector2(38, 32), lines[0], HorizontalAlignment.Left, panel.Size.X - 75, 19, Gold);
        DrawLine(p + new Vector2(16, 46), p + new Vector2(panel.Size.X - 16, 46), Gold with { A = .6f });
        if (selection.Id.HasValue)
        {
            CenterText(ThemeDB.FallbackFont, p + new Vector2(panel.Size.X - 25, 23), "×", 22, Gold);
        }

        for (int i = 1; i < lines.Count; i++)
        {
            Font font = ThemeDB.FallbackFont;
            float room = panel.Size.X - 38;
            int size = 14;
            while (size > 10 && TextSize(font, lines[i], size).X > room)
            {
                --size;
            }
            DrawString(font, p + new Vector2(19, 44 + i * 25), lines[i], HorizontalAlignment.Left, room, size, Paper);
        }
    }
}
