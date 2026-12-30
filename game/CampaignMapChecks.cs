#if DEBUG
using Godot;
using Simulation.Core;

namespace Game.Presentation;

// Runs in the actual scene, using the same viewport, labels and input handlers as a player.
public partial class CampaignMapView
{
    internal async void CheckInteractions()
    {
        try
        {
            await Frames();
            var graph = world!.Graph.Definition;
            Check(provinceKeys.Count == 13 && districtKeys.Count == 99 && graph.Localities.Count == 1160, "atlas alignment");
            Check(OverviewVisible && hits.Count(h => h.Item.Tier == GeographicAreaKind.Region) == 13, "13 visible provinces");
            foreach (Region region in graph.Regions)
            {
                Vector2 p = Screen(LetteringPosition(region));
                Check(Pick(p).Id == region.Id, $"province label {region.Id}");
            }

            Click(Screen(LetteringPosition(graph.Regions[0])));
            Check(SelectedAreaId == graph.Regions[0].Id, "province click");
            ClearSelection();
            await Frames();
            Vector2 city = Project(GetStop(Capital).Position);
            Click(city);
            Button(city, MouseButton.Left, true, doubleClick: true);
            Button(city, MouseButton.Left, false);
            await ToSignal(GetTree().CreateTimer(.65), SceneTreeTimer.SignalName.Timeout);
            await Frames();
            Check(Mathf.IsEqualApprox(zoom, CampaignZoom), "Luoyang zoom");
            foreach (RouteStop stop in graph.Stops)
            {
                Vector2 p = Screen(Pin(stop));
                Check(Pick(p).Stop == stop.Id, $"stop picker {stop.Id}");
                Click(p);
                Check(SelectedStopId == stop.Id, $"stop click {stop.Id}");
                ClearSelection();
                await Frames();
            }

            Check(routes.Count == 10, "route count");
            foreach (var (id, path) in routes.ToArray())
            {
                Vector2 p = path[path.Length / 2];
                Check(Pick(p).Route == id, $"route midpoint {id}");
                Click(p);
                Check(SelectedRouteId == id, $"route click {id}");
                ClearSelection();
                await Frames();
            }

            SetMapMode(CampaignMapMode.Administration);
            await Frames();
            await CheckLocalityBoundaries(graph);
            foreach (var tier in new[] { GeographicAreaKind.District, GeographicAreaKind.Locality })
            {
                var hit = hits.First(h => h.Item.Tier == tier);
                Click(hit.Bounds.GetCenter());
                Check(SelectedAreaId == hit.Item.Id, $"area selection {tier}");
                ClearSelection();
                await Frames();
            }

            Vector2 cursor = Size * .42f;
            Vector2 anchor = center + (cursor - Size * .5f) / ScaleOnMap;
            Button(cursor, MouseButton.WheelUp, true);
            Button(cursor, MouseButton.WheelUp, false);
            Check(zoom > CampaignZoom && Screen(anchor).DistanceTo(cursor) < .1f, "cursor-anchored zoom");
            foreach (var button in new[] { MouseButton.Left, MouseButton.Middle })
            {
                Vector2 before = center;
                Button(cursor, button, true);
                GetViewport().PushInput(new InputEventMouseMotion
                {
                    Position = cursor + Vector2.Right * 47,
                    ButtonMask = button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Middle,
                }, true);
                Button(cursor + Vector2.Right * 47, button, false);
                Check(center.X < before.X && !selection.Id.HasValue, $"pan {button}");
            }
            await Frames();
            Click(navigation.GetCenter() + Vector2.Right * 20);
            await ToSignal(GetTree().CreateTimer(.65), SceneTreeTimer.SignalName.Timeout);
            await Frames();
            Check(Mathf.IsEqualApprox(zoom, 1) && center.IsEqualApprox(Overview), "return to overview");
            Check(Pick(Screen(new Vector2(1260, 570)), true).Id is null, "no territory in the sea");
            Check(Pick(Screen(new Vector2(530, 550)), true).Tier == GeographicAreaKind.Region, "province interior");
            GD.Print($"MAP_INTERACTION_PASS locale={locale} regions=13 stops=8 routes=10 tiers=3 zoom=cursor pan=left,middle");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"MAP_INTERACTION_FAILURE {error}");
            GetTree().Quit(1);
        }
    }

    private async Task CheckLocalityBoundaries(GeographicGraphDefinition graph)
    {
        LocalityPartition cells = localities ?? throw new InvalidOperationException("Missing locality grid.");
        Check(cells.Count == 1160 && cells.AdjustedCount == 69, "locality site counts");
        foreach (Locality place in graph.Localities)
        {
            Vector2 uv = (cells.Position(place.Id) - Atlas.Position) / Atlas.Size;
            Check(PickGround(uv).Id == place.Id, $"distinct locality cell {place.Id}");
            Check(grouping!.GetPixel((int)(uv.X * grouping.GetWidth()), (int)(uv.Y * grouping.GetHeight())).G8
                == districtKeys[place.DistrictId], $"wrong parent for {place.Id}");
        }
        foreach (var group in graph.Stops.GroupBy(stop => stop.LocalityId))
        {
            SelectArea(group.Key, GeographicAreaKind.Locality);
            Check(group.SequenceEqual(graph.Stops.Where(HighlightStop)), "scenario stop membership");
            Check(group.All(stop => LocalityStops(group.Key).Contains(Localize(stop.NameKey), StringComparison.Ordinal)),
                "localized member names");
        }
        ClearSelection();
        Check(PickGround((new Vector2(1260, 570) - Atlas.Position) / Atlas.Size).Id is null, "sea at county scale");

        // Find exposed ground in two different cells within the same district.
        // Labels, markers, route lines and controls have priority over ground.
        var samples = new Dictionary<EntityId, Vector2>();
        EntityId parent = new("district:later_han/a003");
        for (int y = 130; y < Size.Y - 120 && samples.Count < 2; y += 17)
        {
            for (int x = 160; x < Size.X - 160 && samples.Count < 2; x += 17)
            {
                Vector2 point = new(x, y);
                if (Pick(point) is { Preview: true, Id: EntityId id } &&
                    world!.Graph.TryGetLocality(id, out Locality? place) && place.DistrictId == parent)
                {
                    samples.TryAdd(id, point);
                }
            }
        }
        Check(samples.Count == 2, "two exposed locality interiors");
        foreach (var (id, point) in samples)
        {
            GetViewport().PushInput(new InputEventMouseMotion { Position = point }, true);
            await Frames();
            Check(hover.Preview && !inspector.HasArea(), "lightweight ground preview");
            Click(point);
            Check(SelectedAreaId == id && selection.Tier == GeographicAreaKind.Locality, "locality interior click");
            ClearSelection();
            await Frames();
        }
        SetCamera(3f, CentralPlains);
        foreach (var id in samples.Keys)
        {
            Vector2 uv = (cells.Position(id) - Atlas.Position) / Atlas.Size;
            Check(PickGround(uv).Id == parent, "district at intermediate zoom");
        }
        SetCamera(CampaignZoom, CentralPlains);
        await Frames();
        GD.Print($"MAP_LOCALITY_PASS sites={cells.Count} districts={districtKeys.Count} interior_clicks={samples.Count}");
    }

    private async Task Frames()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private void Click(Vector2 point)
    {
        Button(point, MouseButton.Left, true);
        Button(point, MouseButton.Left, false);
    }

    private void Button(Vector2 point, MouseButton button, bool pressed, bool doubleClick = false) =>
        GetViewport().PushInput(new InputEventMouseButton
        {
            ButtonIndex = button,
            Position = point,
            GlobalPosition = point,
            Pressed = pressed,
            DoubleClick = doubleClick,
        }, true);
}
#endif
