using Game.Content;
using Godot;
using Simulation.Core;

namespace Game.Presentation;

/// <summary>One camera for the surveyed terrain, the illustrative boundaries and the campaign graph.</summary>
public partial class CampaignMapView : Control
{
    // Same projection as LaterHanGeographyGenerator, covering 85–135°E and 15–45°N.
    private static readonly Rect2 Atlas = new(90f - 7f * 1220f / 34f, 65f - .5f * 950f / 27.5f,
        50f * 1220f / 34f, 30f * 950f / 27.5f);
    private static readonly Vector2 Overview = new(746, 560);
    private static readonly Vector2 CentralPlains = new(855, 415);
    private const float MaximumZoom = 17;
    private const float CampaignZoom = 10;
    private const float SplitZoom = 2.25f;
    private static readonly EntityId Capital = new("stop:year191/luoyang_city");
    private static readonly Color UnknownColor = new("#536778");
    private static readonly Color KnownEmptyColor = new("#b4a78c");
    private readonly Dictionary<(EntityId Key, string Locale), string> text = [];
    private readonly EntityId observerId = new("faction:coalition");
    private GeographicWorldState? world;
    private IReadOnlyDictionary<EntityId, KnownLocationPresentationState> presentedLocations =
        new Dictionary<EntityId, KnownLocationPresentationState>();
    private IReadOnlyDictionary<EntityId, KnownRoutePresentationState> presentedRoutes =
        new Dictionary<EntityId, KnownRoutePresentationState>();
    private readonly Dictionary<EntityId, int> provinceKeys = [];
    private readonly Dictionary<EntityId, int> districtKeys = [];
    private Image? grouping;
    private LocalityPartition? localities;
    private readonly ShaderMaterial landscape = new();
    private readonly List<(Rect2 Bounds, Target Item)> hits = [];
    private readonly List<Rect2> occupied = [];
    private readonly List<(EntityId Id, Vector2[] Path)> routes = [];
    private readonly record struct Target(EntityId? Id = null, GeographicAreaKind? Tier = null, bool IsRoute = false, bool Preview = false)
    {
        public EntityId? Stop => Tier is null && !IsRoute ? Id : null;
        public EntityId? Route => IsRoute ? Id : null;
    }

    private Target selection;
    private Target hover;
    private string locale = "en-US";
    private long modeChangeStarted;
    private float zoom = 1f;
    private Vector2 center = Overview;
    private MouseButton dragButton;
    private Vector2 dragStart;
    private Vector2 dragCenter;
    private bool dragging;
    private bool focusingCampaign;
    private Tween? flight;

    public CampaignMapMode MapMode { get; private set; } = CampaignMapMode.PoliticalControl;
    public EntityId? SelectedStopId => selection.Stop;
    public EntityId? SelectedRouteId => selection.Route;
    public EntityId? SelectedAreaId => selection.Tier.HasValue ? selection.Id : null;
    private Vector2 ScaleOnMap => Size / new Vector2(1490, 1010) * zoom;
    private bool OverviewVisible => zoom < SplitZoom;

    public void Initialize(GeographicRuntimeArtifact artifact, string selectedLocale)
    {
        if (artifact.SchemaVersion != 1)
        {
            throw new InvalidDataException($"Unsupported geography artifact schema {artifact.SchemaVersion}.");
        }

        world = new GeographicWorldState(artifact.Geography);
        IReadOnlyDictionary<EntityId, DiplomaticRelationCategory> diplomaticRelations = artifact.DiplomaticRelations
            .Where(item => item.ObserverId == observerId)
            .OrderBy(item => item.CounterpartyId)
            .ToDictionary(item => item.CounterpartyId, item => item.Relation);
        CampaignMapPresentationState presentation = world.GetCampaignMapPresentation(observerId, diplomaticRelations);
        presentedLocations = presentation.Locations.ToDictionary(item => item.StopId);
        presentedRoutes = presentation.Routes.ToDictionary(item => item.RouteId);
        locale = selectedLocale;
        text.Clear();
        foreach (LocalizationEntry entry in artifact.Localization)
        {
            text[(entry.Key, entry.Locale)] = entry.Text;
        }

        var graph = world.Graph.Definition;
        // Ordinals in the illustration have no simulation meaning. Never reuse them with another layout.
        string geometry = string.Join('\n', graph.Regions.Select(a => FormattableString.Invariant($"{a.Id}||{a.Anchor.X}|{a.Anchor.Y}"))
            .Concat(graph.Districts.Select(a => FormattableString.Invariant($"{a.Id}|{a.RegionId}|{a.Anchor.X}|{a.Anchor.Y}")))
            .Concat(graph.Localities.Select(a => FormattableString.Invariant($"{a.Id}|{a.DistrictId}|{a.Anchor.X}|{a.Anchor.Y}"))));
        string fingerprint = Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(geometry)));
        bool hasBoundaries = fingerprint == "03b619ca403ae3f88a1b517c51f32ca74350ffd1d3f37d32f7c7ad090360209b";
        if (hasBoundaries)
        {
            foreach (Region province in graph.Regions)
            {
                provinceKeys.Add(province.Id, provinceKeys.Count + 1);
            }

            foreach (District district in graph.Districts)
            {
                districtKeys.Add(district.Id, districtKeys.Count + 1);
            }
        }

        landscape.Shader = GD.Load<Shader>("res://shaders/CampaignRelief.gdshader");
        landscape.SetShaderParameter("relief", GD.Load<Texture2D>("res://assets/textures/han-relief.png"));
        landscape.SetShaderParameter("plains_detail", GD.Load<Texture2D>("res://assets/textures/han-plains.png"));
        Texture2D areas = GD.Load<Texture2D>("res://assets/textures/han-areas.png");
        grouping = hasBoundaries ? areas.GetImage() : null;
        if (grouping is not null)
        {
            localities = new LocalityPartition(graph, grouping, Atlas);
            landscape.SetShaderParameter("locality_sites", localities.Table);
            GD.Print($"MAP_LOCALITIES sites={localities.Count} adjusted={localities.AdjustedCount}");
        }
        landscape.SetShaderParameter("divisions", areas);
        landscape.SetShaderParameter("has_divisions", hasBoundaries);
        ColorRect terrain = new() { Material = landscape, MouseFilter = MouseFilterEnum.Ignore, ShowBehindParent = true };
        AddChild(terrain);
        terrain.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        GD.Print($"MAP_ATLAS regions={provinceKeys.Count} districts={districtKeys.Count}");
        MouseFilter = MouseFilterEnum.Stop;
        MouseExited += () => SetHover(default);
        QueueRedraw();
    }

    public void SetMapMode(CampaignMapMode mode)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        modeChangeStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        MapMode = mode;
        SetHover(default);
        QueueRedraw();
    }

    public void SetLocale(string selectedLocale)
    {
        locale = selectedLocale == "ko-KR" ? "ko-KR" : "en-US";
        QueueRedraw();
    }

    public string GetModeDisplayName(CampaignMapMode mode) => ModeName(mode);

    public string GetUiText(string suffix) => Ui(suffix);

    public void SetCamera(float requestedZoom, Vector2? requestedCenter = null)
    {
        zoom = float.IsFinite(requestedZoom) ? Math.Clamp(requestedZoom, 1f, MaximumZoom) : 1;
        center = requestedCenter is Vector2 c && c.IsFinite() ? c : zoom <= 1f ? Overview : CentralPlains;
        Vector2 half = Size / ScaleOnMap * .5f;
        center = center.Clamp(Atlas.Position + half, Atlas.End - half);
        SetHover(default);
        QueueRedraw();
    }

    public void FocusCampaign(bool animate = true)
    {
        if (animate)
        {
            FlyTo(CampaignZoom, CentralPlains);
        }
        else
        {
            SetCamera(CampaignZoom, CentralPlains);
        }
    }

    public void ShowOverview()
    {
        ClearSelection();
        FlyTo(1, Overview);
    }

    public void StepZoom(float factor)
    {
        if (OverviewVisible && factor > 1)
        {
            ZoomAt(Screen(CentralPlains), factor);
            return;
        }
        ZoomAt(Size * .5f, factor);
    }

    private void FlyTo(float level, Vector2 destination)
    {
        flight?.Kill();
        focusingCampaign = level == CampaignZoom && destination == CentralPlains;
        Vector2 start = center;
        float startZoom = zoom;
        flight = CreateTween().SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Cubic);
        flight.TweenMethod(Callable.From<float>(t =>
        {
            float z = Mathf.Lerp(startZoom, level, t);
            SetCamera(z, start.Lerp(destination, t * level / z));
        }), 0f, 1f, .48);
    }

    private void ZoomAt(Vector2 pointer, float factor)
    {
        flight?.Kill();
        float target = Math.Clamp(zoom * factor, 1f, MaximumZoom);
        Vector2 focus = (pointer - Size * .5f) / ScaleOnMap;
        SetCamera(target, target == 1 ? Overview : center + focus * (1f - zoom / target));
    }

    private Vector2 Screen(Vector2 point) => Size * .5f + (point - center) * ScaleOnMap;
    private Vector2 Project(MapPoint point) => Screen(new Vector2(point.X, point.Y));

    private bool ShowLocalities => localities is not null && zoom >= PointThreshold;

    private Vector2 LocalityScreen(Locality place) =>
        localities is null ? Project(place.Anchor) : Screen(localities.Position(place.Id));

    public bool SelectStop(EntityId stopId)
    {
        if (world is null || !world.Graph.TryGetStop(stopId, out _))
        {
            return false;
        }

        Choose(new(stopId));
        return true;
    }

    public bool SelectRoute(EntityId routeId)
    {
        if (world is null || !world.Graph.TryGetRoute(routeId, out _))
        {
            return false;
        }

        Choose(new(routeId, IsRoute: true));
        return true;
    }

    public bool SelectArea(EntityId areaId, GeographicAreaKind kind)
    {
        if (world is null || !(kind switch
        {
            GeographicAreaKind.Region => world.Graph.TryGetRegion(areaId, out _),
            GeographicAreaKind.District => world.Graph.TryGetDistrict(areaId, out _),
            GeographicAreaKind.Locality => world.Graph.TryGetLocality(areaId, out _),
            _ => false,
        }))
        {
            return false;
        }

        Choose(new(areaId, kind));
        return true;
    }

    public void ClearSelection() => Choose(default);

    private void Choose(Target item)
    {
        selection = item;
        SetHover(default);
        GD.Print($"MAP_SELECTION stop={selection.Stop?.Value ?? "-"} route={selection.Route?.Value ?? "-"} area={SelectedAreaId?.Value ?? "-"} tier={selection.Tier?.ToString() ?? "-"}");
        QueueRedraw();
    }

    private void SetHover(Target item, int control = -1)
    {
        if (hover != item || navigationHover != control)
        {
            hover = item;
            navigationHover = control;
            QueueRedraw();
        }

        MouseDefaultCursorShape = dragging ? CursorShape.Drag :
            item.Id.HasValue || control >= 0 ? CursorShape.PointingHand : CursorShape.Arrow;
    }

    private Target Pick(Vector2 pointer, bool includeTerrain = false)
    {
        if (pointer.Y < 60 || legend.HasPoint(pointer) || NavigationAt(pointer) >= 0 ||
            (inspector.HasArea() && inspector.HasPoint(pointer)))
        {
            return default;
        }

        foreach (var hit in hits)
        {
            if (hit.Bounds.HasPoint(pointer))
            {
                return hit.Item;
            }
        }

        float nearest = 8;
        Target route = default;
        foreach (var (id, path) in routes)
        {
            for (int i = 1; i < path.Length; ++i)
            {
                float distance = DistanceToSegment(pointer, path[i - 1], path[i]);
                if (distance < nearest)
                {
                    nearest = distance;
                    route = new(id, IsRoute: true);
                }
            }
        }

        if (route.Id.HasValue || (!includeTerrain && !ShowLocalities) || grouping is null || world is null)
        {
            return route;
        }

        Vector2 uv = (center + (pointer - Size * .5f) / ScaleOnMap - Atlas.Position) / Atlas.Size;
        return PickGround(uv, preview: !includeTerrain);
    }

    private Target PickGround(Vector2 uv, bool preview = false)
    {
        if (grouping is null || world is null || uv.X is < 0 or >= 1 || uv.Y is < 0 or >= 1)
        {
            return default;
        }
        Color cell = grouping.GetPixel((int)(uv.X * grouping.GetWidth()), (int)(uv.Y * grouping.GetHeight()));
        var graph = world.Graph.Definition;
        if (OverviewVisible && cell.R8 > 0 && cell.R8 <= graph.Regions.Count)
        {
            return new(graph.Regions[cell.R8 - 1].Id, GeographicAreaKind.Region);
        }

        if (ShowLocalities && localities!.At(uv, cell.G8) is EntityId locality)
        {
            return new(locality, GeographicAreaKind.Locality, Preview: preview);
        }

        return cell.G8 > 0 && cell.G8 <= graph.Districts.Count
            ? new(graph.Districts[cell.G8 - 1].Id, GeographicAreaKind.District) : default;
    }

    public override void _GuiInput(InputEvent inputEvent)
    {
        if (world is null)
        {
            return;
        }

        switch (inputEvent)
        {
            case InputEventMagnifyGesture pinch:
                ZoomAt(pinch.Position, pinch.Factor);
                break;
            case InputEventPanGesture scroll:
                flight?.Kill();
                SetCamera(zoom, center + scroll.Delta * 16 / ScaleOnMap);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                ZoomAt(wheel.Position, wheel.ButtonIndex == MouseButton.WheelUp ? 1.22f : 1f / 1.22f);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle or MouseButton.Left } button:
                if (button.Pressed)
                {
                    if (button.DoubleClick && focusingCampaign && flight?.IsRunning() == true)
                    {
                        AcceptEvent();
                        return;
                    }
                    flight?.Kill();
                    if (button.ButtonIndex == MouseButton.Left && HandleMapControl(button.Position))
                    {
                        AcceptEvent();
                        return;
                    }
                    if (button.DoubleClick && button.ButtonIndex == MouseButton.Left)
                    {
                        FlyTo(Math.Min(MaximumZoom, zoom * 2.2f), center + (button.Position - Size * .5f) / ScaleOnMap);
                        AcceptEvent();
                        return;
                    }
                    dragButton = button.ButtonIndex;
                    dragStart = button.Position;
                    dragCenter = center;
                    dragging = button.ButtonIndex == MouseButton.Middle;
                }
                else if (button.ButtonIndex == dragButton)
                {
                    if (!dragging && dragButton == MouseButton.Left)
                    {
                        Target item = Pick(button.Position, includeTerrain: true);
                        if (OverviewVisible && item.Stop == Capital)
                        {
                            ClearSelection();
                            FocusCampaign();
                        }
                        else
                        {
                            Choose(item);
                        }
                    }

                    dragging = false;
                    dragButton = MouseButton.None;
                    MouseDefaultCursorShape = CursorShape.Arrow;
                }
                break;
            case InputEventMouseMotion motion:
                if (dragButton != MouseButton.None && (dragging || motion.Position.DistanceTo(dragStart) > 4))
                {
                    dragging = true;
                    SetCamera(zoom, dragCenter - (motion.Position - dragStart) / ScaleOnMap);
                }
                else
                {
                    SetHover(Pick(motion.Position), NavigationAt(motion.Position));
                }
                break;
            default:
                return;
        }

        AcceptEvent();
    }

    public override void _Draw()
    {
        if (world is null || Size.X < 10 || Size.Y < 10)
        {
            return;
        }

        hits.Clear();
        routes.Clear();
        occupied.Clear();
        Target shown = selection.Id.HasValue ? selection : hover;
        Vector2 uvSize = Size / ScaleOnMap / Atlas.Size;
        Vector2 uv = (center - Atlas.Position) / Atlas.Size - uvSize * .5f;
        landscape.SetShaderParameter("view", new Vector4(uv.X, uv.Y, uvSize.X, uvSize.Y));
        landscape.SetShaderParameter("screen_size", Size);
        landscape.SetShaderParameter("magnification", zoom);
        landscape.SetShaderParameter("district_layer", Mathf.SmoothStep(1.65f, 3f, zoom) * (MapMode == CampaignMapMode.Administration ? 1 : .58f));
        landscape.SetShaderParameter("administration", MapMode == CampaignMapMode.Administration);
        landscape.SetShaderParameter("region_focus", shown.Tier == GeographicAreaKind.Region ? (float)provinceKeys.GetValueOrDefault(shown.Id!.Value) : -1f);
        landscape.SetShaderParameter("district_focus", shown.Tier == GeographicAreaKind.District ? (float)districtKeys.GetValueOrDefault(shown.Id!.Value) : -1f);
        float strength = ShowLocalities ? (MapMode == CampaignMapMode.Administration ? 1f : .55f) : 0f;
        landscape.SetShaderParameter("locality_layer", strength);
        landscape.SetShaderParameter("locality_preview", shown.Preview);
        landscape.SetShaderParameter("locality_focus", ShowLocalities && shown.Tier == GeographicAreaKind.Locality
            ? (float)localities!.Key(shown.Id!.Value) : -1f);

        DrawAtlas(shown);
        if (modeChangeStarted != 0)
        {
            double milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(modeChangeStarted).TotalMilliseconds;
            GD.Print($"MAP_MODE_TIMING mode={MapMode} elapsed_ms={milliseconds:F3}");
            modeChangeStarted = 0;
        }
    }

    private Color ModeColor(RouteStop stop, KnownLocationPresentationState presentation) => MapMode switch
    {
        CampaignMapMode.PoliticalControl => KnownIdentityColor(
            presentation.PoliticalState.ControllerId,
            presentation.Intelligence >= IntelligenceLevel.Rumored),
        CampaignMapMode.Claims => KnownIdentityColor(
            presentation.PoliticalState.Claims.OrderBy(claim => claim.ClaimantId).FirstOrDefault()?.ClaimantId,
            presentation.Intelligence >= IntelligenceLevel.Observed),
        CampaignMapMode.Administration => KnownIdentityColor(
            presentation.PoliticalState.LegalAppointeeId,
            presentation.Intelligence >= IntelligenceLevel.Observed),
        CampaignMapMode.Diplomacy => DiplomacyColor(presentation.DiplomaticRelation),
        CampaignMapMode.Supply => presentation.Stores is long stores ? Heat(stores, 30_000) : UnknownColor,
        CampaignMapMode.Population => presentation.Population is long population ? Heat(population, 420_000) : UnknownColor,
        CampaignMapMode.Culture => IdColor(presentation.CultureId),
        CampaignMapMode.Intelligence => IntelligenceColor(presentation.Intelligence),
        CampaignMapMode.Routes => TerrainColor(stop.Terrain),
        _ => UnknownColor,
    };

    private static Color DiplomacyColor(DiplomaticRelationCategory relation) => relation switch
    {
        DiplomaticRelationCategory.Self => new Color("#4c9c72"),
        DiplomaticRelationCategory.Friendly => new Color("#69a9bf"),
        DiplomaticRelationCategory.Neutral => new Color("#c39a50"),
        DiplomaticRelationCategory.Hostile => new Color("#b8544f"),
        DiplomaticRelationCategory.Uncontrolled => KnownEmptyColor,
        _ => UnknownColor,
    };

    private RouteStop GetStop(EntityId id) => world!.Graph.TryGetStop(id, out RouteStop? stop)
        ? stop
        : throw new InvalidDataException($"Map route references missing stop '{id}'.");

    private string Localize(EntityId key) => text.TryGetValue((key, locale), out string? value)
        ? value
        : text.TryGetValue((key, "en-US"), out string? english)
            ? english
            : "—";

    private string AreaDisplayName(EntityId nameKey, EntityId labelKey)
    {
        string name = Localize(nameKey);
        string label = Localize(labelKey);
        return locale == "ko-KR" && name.EndsWith(label, StringComparison.Ordinal)
            ? name
            : $"{name} · {label}";
    }

    private string ModeName(CampaignMapMode mode) => Ui(mode switch
    {
        CampaignMapMode.PoliticalControl => "mode/political_control",
        CampaignMapMode.Claims => "mode/claims",
        CampaignMapMode.Administration => "mode/administration",
        CampaignMapMode.Diplomacy => "mode/diplomacy",
        CampaignMapMode.Supply => "mode/supply",
        CampaignMapMode.Population => "mode/population",
        CampaignMapMode.Culture => "mode/culture",
        CampaignMapMode.Intelligence => "mode/intelligence",
        CampaignMapMode.Routes => "mode/routes",
        _ => "value/unknown",
    });

    private string LegendHint() => MapMode switch
    {
        CampaignMapMode.PoliticalControl => Ui("hint/political_control"),
        CampaignMapMode.Claims => Ui("hint/claims"),
        CampaignMapMode.Administration => Ui("hint/administration"),
        CampaignMapMode.Diplomacy => Ui("hint/diplomacy"),
        CampaignMapMode.Supply => Ui("hint/supply"),
        CampaignMapMode.Population => Ui("hint/population"),
        CampaignMapMode.Culture => Ui("hint/culture"),
        CampaignMapMode.Intelligence => Ui("hint/intelligence"),
        CampaignMapMode.Routes => Ui("hint/routes"),
        _ => Ui("value/unknown"),
    };

    private string Ui(string suffix) => Localize(new EntityId($"loc:ui/campaign_map/{suffix}"));

    private string KnownController(KnownLocationState state)
    {
        if (state.Intelligence < IntelligenceLevel.Rumored)
        {
            return Ui("value/unknown");
        }

        return state.ControllerId is EntityId controllerId
            ? Localize(controllerId)
            : Ui("value/uncontrolled");
    }

    private string KnownOptionalId(EntityId? id, bool known) => !known
        ? Ui("value/unknown")
        : id is EntityId knownId ? Localize(knownId) : Ui("value/none");

    private string KnownNumber(long? value) => value?.ToString("N0") ?? Ui("value/unknown");

    private string KnownNumber(int? value) => value?.ToString("N0") ?? Ui("value/unknown");

    private string KnownBoolean(bool? value) => value is null
        ? Ui("value/unknown")
        : value.Value ? Ui("value/yes") : Ui("value/no");

    private string KnownClaims(KnownLocationState state)
    {
        if (state.Claims.Count > 0)
        {
            return string.Join(", ", state.Claims
                .OrderBy(claim => claim.ClaimantId)
                .Select(claim => Localize(claim.ClaimantId)));
        }

        return state.Intelligence >= IntelligenceLevel.Observed
            ? Ui("value/none")
            : Ui("value/unknown");
    }

    private string TerrainName(TerrainType terrain) => Ui($"terrain/{EnumKey(terrain.ToString())}");

    private string StopTypeName(RouteStopType type) => Ui($"stop_type/{EnumKey(type.ToString())}");

    private string RouteTypeName(RouteType type) => Ui($"route_type/{EnumKey(type.ToString())}");

    private string TransportName(TransportMode mode) => Ui($"transport_mode/{EnumKey(mode.ToString())}");

    private string ControlName(RouteControlState state) => Ui($"route_control/{EnumKey(state.ToString())}");

    private string IntelligenceName(IntelligenceLevel level) => Ui($"intelligence/{EnumKey(level.ToString())}");

    private static string EnumKey(string value) => string.Concat(value.Select((character, index) =>
        index > 0 && char.IsUpper(character) ? $"_{char.ToLowerInvariant(character)}" : char.ToLowerInvariant(character).ToString()));

    private static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
    {
        Vector2 segment = end - start;
        float lengthSquared = segment.LengthSquared();
        if (lengthSquared <= 0.001f)
        {
            return point.DistanceTo(start);
        }

        float factor = Math.Clamp((point - start).Dot(segment) / lengthSquared, 0f, 1f);
        return point.DistanceTo(start + segment * factor);
    }

    private static Color Heat(long value, long maximum)
    {
        float factor = Math.Clamp((float)value / Math.Max(1, maximum), 0f, 1f);
        return new Color(0.48f + factor * 0.3f, 0.25f + factor * 0.54f, 0.18f, 1f);
    }

    private static Color IdColor(EntityId? id)
    {
        if (id is null)
        {
            return UnknownColor;
        }

        if (id.Value.Value == "faction:coalition")
        {
            return new Color("#52c1b0");
        }
        if (id.Value.Value == "faction:han_court")
        {
            return new Color("#ee9959");
        }

        uint hash = 2166136261;
        foreach (char character in id.Value.Value)
        {
            hash = (hash ^ character) * 16777619;
        }

        return Color.FromHsv((hash % 360) / 360f, 0.5f, 0.82f);
    }

    private static Color KnownIdentityColor(EntityId? id, bool known) => !known
        ? UnknownColor
        : id is null ? KnownEmptyColor : IdColor(id);

    private static Color TerrainColor(TerrainType terrain) => terrain switch
    {
        TerrainType.Plains => new Color("#86985f"),
        TerrainType.Hills => new Color("#9a8158"),
        TerrainType.Mountains => new Color("#6b736c"),
        TerrainType.Forest => new Color("#426b52"),
        TerrainType.Marsh => new Color("#58766f"),
        TerrainType.River => new Color("#4f91aa"),
        TerrainType.Coast => new Color("#6097a8"),
        TerrainType.OpenSea => new Color("#315f82"),
        TerrainType.Urban => new Color("#ac875b"),
        _ => UnknownColor,
    };

    private static Color RouteTypeColor(RouteType type) => type switch
    {
        RouteType.Road => new Color("#e2c36f"),
        RouteType.MountainPath => new Color("#b8895c"),
        RouteType.River => new Color("#65bad0"),
        RouteType.CoastalLane => new Color("#4c9fc0"),
        RouteType.OpenSeaLane => new Color("#3f73ad"),
        RouteType.FrontierTrail => new Color("#bd7550"),
        RouteType.SeasonalPassage => new Color("#b8a0d6"),
        _ => UnknownColor,
    };

    private static Color RouteControlColor(RouteControlState state) => state switch
    {
        RouteControlState.Blockaded => new Color("#a6463d"),
        RouteControlState.Contested => new Color("#d29b3d"),
        RouteControlState.Controlled => new Color("#9aa3a2"),
        _ => new Color("#69787a"),
    };

    private static Color SupplyRouteColor(KnownRoutePresentationState state)
    {
        float capacity = Math.Max(1f, state.Capacity ?? 1);
        float throughput = Math.Clamp((state.EffectiveSupplyThroughput ?? 0) / capacity, 0f, 1f);
        float disruption = Math.Clamp((state.DisruptionPermille ?? 0) / 1000f, 0f, 1f);
        return new Color(0.35f + throughput * 0.28f, 0.58f + throughput * 0.25f, 0.36f - disruption * 0.18f);
    }

    private static float SupplyWidth(int? value) => value is int known
        ? 2.5f + 5.5f * Math.Clamp(known / 9000f, 0f, 1f)
        : 3f;

    private static Color IntelligenceColor(IntelligenceLevel level) => level switch
    {
        IntelligenceLevel.Unknown => new Color("#40484d"),
        IntelligenceLevel.Rumored => new Color("#6d6673"),
        IntelligenceLevel.Observed => new Color("#6689a0"),
        IntelligenceLevel.Current => new Color("#83c4c6"),
        _ => UnknownColor,
    };
}
