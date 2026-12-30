using Game.Application;
using Godot;
using Simulation.Core;

namespace Game.Presentation;

/// <summary>Read-only, localized character register. The application decides which facts are visible.</summary>
public partial class CharacterInspector : Control
{
    public event Action<EntityId>? PersonSelected;
    public event Action? CloseRequested;
    public event Action? LanguageRequested;

    private static readonly Color Ink = new("#192d29");
    private static readonly Color Paper = new("#f5e7c7");
    private static readonly Color Gold = new("#edcb8c");
    private static readonly Color Cinnabar = new("#99381f");
    private static readonly int[] TextScales = [90, 100, 112, 125, 140];
    private readonly FontVariation display = new()
    {
        BaseFont = new SystemFont { FontNames = ["AppleMyungjo", "Batang", "Noto Serif CJK KR", "Georgia"] },
        VariationEmbolden = .78f,
    };

    private sealed record PersonSlot(PanelContainer Row, Button Button, Label Marker, Label Name, Label Detail, Label Role);
    private sealed record Fact(HBoxContainer Row, Label Key, Label Value);
    private sealed record Section(VBoxContainer Group, Label Ornament, Label Heading, List<Fact> Facts);

    private readonly List<(Control Control, int Size)> typography = [];
    private readonly List<PersonSlot> people = [];
    private readonly List<Section> sections = [];
    private readonly List<EntityId> rosterIds = [];
    private readonly List<Button> focusOrder = [];
    private readonly ScrollContainer rosterScroll = new() { Name = "RosterScroll", FollowFocus = true };
    private readonly ScrollContainer detailsScroll = new() { Name = "DetailsScroll" };
    private readonly VBoxContainer roster = new() { Name = "Roster" };
    private readonly GridContainer columns = new() { Name = "Sections", Columns = 2 };
    private readonly PanelContainer page = new() { Name = "Register" };
    private Label title = null!;
    private Label note = null!;
    private Label scaleLabel = null!;
    private Label selectedName = null!;
    private Label subtitle = null!;
    private Label origin = null!;
    private Label role = null!;
    private Button smaller = null!;
    private Button larger = null!;
    private Button language = null!;
    private Button close = null!;
    private EntityId? selected;
    private int scaleIndex = 1;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        var shade = Add(this, new ColorRect { Name = "Shade", Color = new("#071718a3"), MouseFilter = MouseFilterEnum.Ignore });
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        AddChild(page);
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        StyleBoxFlat frame = Box(Paper, 2, 2);
        frame.SetBorderWidthAll(2);
        frame.BorderColor = Gold;
        frame.ShadowColor = new Color("#06100e9b");
        frame.ShadowSize = 15;
        frame.ShadowOffset = new Vector2(0, 5);
        page.AddThemeStyleboxOverride("panel", frame);
        var stack = Add(page, new VBoxContainer(), 0);
        BuildHeader(stack);
        var body = Add(stack, new HBoxContainer { Name = "Body", SizeFlagsVertical = SizeFlags.ExpandFill }, 0);
        Add(body, rosterScroll);
        rosterScroll.AddThemeStyleboxOverride("panel", Box(Ink, 7, 7));
        rosterScroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        roster.SizeFlagsHorizontal = roster.SizeFlagsVertical = SizeFlags.ExpandFill;
        Add(rosterScroll, roster, 2);

        var sheet = Add(body, new VBoxContainer { Name = "Sheet", SizeFlagsHorizontal = SizeFlags.ExpandFill }, 0);
        var band = Panel(sheet, "Identity", Box(new Color("#eddbb4"), 23, 13));
        var identity = Add(band, new HBoxContainer(), 16);
        var tag = Panel(identity, "OriginSeal", Box(Cinnabar, 9, 4));
        tag.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        origin = Print(tag, "Origin", Paper, 14, true);
        selectedName = Print(identity, "SelectedName", Ink, 31, true);
        subtitle = Print(identity, "Subtitle", new Color("#51432f"), 16, wrap: true);
        subtitle.CustomMinimumSize = new Vector2(145, 0);
        role = Print(identity, "Role", Cinnabar, 15, true);
        Rule(sheet);
        Add(sheet, detailsScroll);
        detailsScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        detailsScroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        detailsScroll.AddThemeStyleboxOverride("panel", Box(Paper, 23, 14));
        columns.SizeFlagsHorizontal = columns.SizeFlagsVertical = SizeFlags.ExpandFill;
        columns.AddThemeConstantOverride("h_separation", 28);
        columns.AddThemeConstantOverride("v_separation", 16);
        Add(detailsScroll, columns);
        Resized += FitPage;
        FitPage();
    }

    private void BuildHeader(Control parent)
    {
        var header = Add(Panel(parent, "Header", Box(new Color("#122725"), 17, 11)), new HBoxContainer(), 10);
        var seal = Add(header, new Control
        {
            Name = "Seal",
            CustomMinimumSize = new Vector2(36, 36),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        });
        seal.Draw += () =>
        {
            seal.DrawRect(new Rect2(0, 0, 36, 36), new Color("#b74326"));
            seal.DrawRect(new Rect2(3, 3, 30, 30), Gold, false, 1);
            foreach (int side in new[] { -1, 1 })
            {
                Vector2 spine = new(18 + side, 10);
                seal.DrawPolyline([spine + new Vector2(0, 17), spine, spine + new Vector2(side * 9, -2),
                    spine + new Vector2(side * 9, 15), spine + new Vector2(0, 17)], Paper, 2, true);
                seal.DrawLine(spine + new Vector2(side * 5, 2), spine + new Vector2(side * 5, 11), Paper, 2, true);
            }
        };
        title = Print(header, "Title", Gold, 24, true);
        Add(header, new Control { CustomMinimumSize = new Vector2(6, 0) });
        note = Print(header, "Note", new Color("#d7d9bd"), 13, wrap: true);
        note.CustomMinimumSize = new Vector2(180, 0);
        smaller = ActionButton(header, "Smaller", 36, () => ResizeText(-1));
        scaleLabel = Print(header, "TextScale", Gold, 14);
        larger = ActionButton(header, "Larger", 36, () => ResizeText(1));
        language = ActionButton(header, "SwitchLanguage", 98, () => LanguageRequested?.Invoke());
        close = ActionButton(header, "Close", 38, () => CloseRequested?.Invoke());
    }

    public void Render(CharacterInspectorView view, Func<string, string> ui)
    {
        Control? focus = GetViewport().GuiGetFocusOwner();
        int oldIndex = people.FindIndex(p => p.Button == focus);
        EntityId? focusedId = oldIndex >= 0 && oldIndex < rosterIds.Count ? rosterIds[oldIndex] : null;
        if (selected != view.SelectedId)
        {
            detailsScroll.ScrollVertical = 0;
        }

        selected = view.SelectedId;
        title.Text = ui("title");
        note.Text = ui("note");
        smaller.Text = "−";
        larger.Text = "+";
        close.Text = "×";
        smaller.AccessibilityName = smaller.TooltipText = ui("smaller");
        larger.AccessibilityName = larger.TooltipText = ui("larger");
        close.AccessibilityName = close.TooltipText = ui("close");
        language.Text = ui("switch_language");
        selectedName.Text = view.Name;
        subtitle.Text = view.Subtitle;
        role.Text = view.SelectedId == view.ControlledId ? ui("controlled") : string.Empty;
        role.Visible = role.Text.Length > 0;
        origin.Text = string.Empty;
        rosterIds.Clear();
        while (people.Count < view.Roster.Count)
        {
            AddPerson(people.Count);
        }

        for (int i = 0; i < people.Count; i++)
        {
            var slot = people[i];
            slot.Row.Visible = i < view.Roster.Count;
            if (!slot.Row.Visible)
            {
                slot.Name.Text = slot.Detail.Text = slot.Role.Text = slot.Marker.Text = slot.Button.AccessibilityName = string.Empty;
                slot.Button.SetPressedNoSignal(false);
                continue;
            }

            var person = view.Roster[i];
            bool active = person.Id == view.SelectedId;
            rosterIds.Add(person.Id);
            slot.Button.SetPressedNoSignal(active);
            slot.Marker.Text = active ? "◆" : string.Empty;
            slot.Name.Text = person.Name;
            slot.Detail.Text = person.Detail;
            slot.Role.Text = person.Id == view.ControlledId ? ui("controlled") : person.IsCustom ? ui("custom") : string.Empty;
            slot.Role.Visible = slot.Role.Text.Length > 0;
            slot.Button.AccessibilityName = $"{person.Name} · {person.Detail} {slot.Role.Text}";
            if (active)
            {
                origin.Text = ui(person.IsCustom ? "custom" : "history");
            }
        }

        while (sections.Count < view.Sections.Count)
        {
            AddSection(sections.Count);
        }
        for (int i = 0; i < sections.Count; i++)
        {
            SetSection(sections[i], i < view.Sections.Count ? view.Sections[i] : null);
        }
        ResizeText(0);
        Visible = true;
        int next = focusedId.HasValue ? rosterIds.IndexOf(focusedId.Value) : -1;
        if (next < 0 && (focus is null || !IsAncestorOf(focus) || oldIndex >= 0))
        {
            next = rosterIds.IndexOf(view.SelectedId);
        }
        if (next >= 0)
        {
            people[next].Button.GrabFocus(false);
        }
    }

    public void ClearView()
    {
        Visible = false;
        selected = null;
        rosterIds.Clear();
        focusOrder.Clear();
        foreach (var (control, _) in typography)
        {
            if (control is Label label)
            {
                label.Text = string.Empty;
            }
            else if (control is Button button)
            {
                button.Text = button.TooltipText = button.AccessibilityName = string.Empty;
                if (button.ToggleMode)
                {
                    button.SetPressedNoSignal(false);
                }
            }
        }
    }

    private void AddPerson(int index)
    {
        var row = Panel(roster, $"Entry{index}", new StyleBoxEmpty());
        row.SizeFlagsVertical = SizeFlags.ExpandFill;
        var button = Add(row, new Button { Name = $"Person{index}", ToggleMode = true });
        var selectedBox = Box(new Color("#385045"));
        selectedBox.BorderWidthLeft = 4;
        selectedBox.BorderColor = Gold;
        button.AddThemeStyleboxOverride("normal", Box(new Color("#203631")));
        button.AddThemeStyleboxOverride("hover", Box(new Color("#304740")));
        button.AddThemeStyleboxOverride("pressed", selectedBox);
        button.AddThemeStyleboxOverride("hover_pressed", selectedBox);
        ConfigureButton(button, 16);
        button.Pressed += () =>
        {
            if (index < rosterIds.Count)
            {
                button.SetPressedNoSignal(rosterIds[index] == selected);
                PersonSelected?.Invoke(rosterIds[index]);
            }
        };

        var line = Add(Panel(row, "Caption", Box(Colors.Transparent, 10, 6)), new HBoxContainer(), 5);
        line.GetParent<Control>().MouseFilter = line.MouseFilter = MouseFilterEnum.Ignore;
        var marker = Print(line, "Marker", Gold, 12);
        marker.CustomMinimumSize = new Vector2(15, 0);
        var names = Add(line, new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        }, 1);
        people.Add(new(row, button, marker,
            Print(names, "Name", Paper, 18, true, true),
            Print(names, "Detail", new Color("#c1cebc"), 13, wrap: true),
            Print(line, "Role", Gold, 13)));
    }

    private void AddSection(int index)
    {
        var group = Add(columns, new VBoxContainer
        {
            Name = $"Section{index}",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        }, 4);
        var heading = Add(group, new HBoxContainer(), 9);
        var ornament = Print(heading, "Ornament", Cinnabar, 12);
        var text = Print(heading, "Heading", Cinnabar, 19, true);
        Rule(heading);
        sections.Add(new(group, ornament, text, []));
    }

    private void SetSection(Section section, InspectorSection? model)
    {
        section.Group.Visible = model is not null;
        section.Heading.Text = model?.Heading ?? string.Empty;
        section.Ornament.Text = model is null ? string.Empty : "◆";
        int count = model?.Rows.Count ?? 0;
        while (section.Facts.Count < count)
        {
            var line = Add(section.Group, new HBoxContainer { Name = $"Row{section.Facts.Count}" }, 10);
            var key = Print(line, "Key", new Color("#735331"), 14, wrap: true);
            var value = Print(line, "Value", Ink, 15, wrap: true);
            key.SizeFlagsStretchRatio = .84f;
            value.SizeFlagsStretchRatio = 1.8f;
            key.SizeFlagsVertical = value.SizeFlagsVertical = SizeFlags.Fill;
            key.VerticalAlignment = value.VerticalAlignment = VerticalAlignment.Top;
            section.Facts.Add(new(line, key, value));
        }

        for (int i = 0; i < section.Facts.Count; i++)
        {
            var fact = section.Facts[i];
            fact.Row.Visible = i < count;
            fact.Key.Text = i < count ? model!.Rows[i].Label : string.Empty;
            fact.Value.Text = i < count ? model!.Rows[i].Value : string.Empty;
        }
    }

#if DEBUG
    internal void SetCaptureScale(int percent)
    {
        int index = Array.IndexOf(TextScales, percent);
        if (index >= 0)
        {
            ResizeText(index - scaleIndex);
        }
    }
#endif

    private void ResizeText(int delta)
    {
        scaleIndex = Math.Clamp(scaleIndex + delta, 0, TextScales.Length - 1);
        int percent = TextScales[scaleIndex];
        foreach (var (control, size) in typography)
        {
            control.AddThemeFontSizeOverride("font_size", Math.Max(12, (size * percent + 50) / 100));
        }
        scaleLabel.Text = $"{percent}%";
        smaller.Disabled = scaleIndex == 0;
        larger.Disabled = scaleIndex == TextScales.Length - 1;
        focusOrder.Clear();
        focusOrder.AddRange(people.Take(rosterIds.Count).Select(p => p.Button));
        if (!smaller.Disabled)
        {
            focusOrder.Add(smaller);
        }
        if (!larger.Disabled)
        {
            focusOrder.Add(larger);
        }
        focusOrder.Add(language);
        focusOrder.Add(close);
        FitPage();
    }

    private void FitPage()
    {
        float x = Mathf.Round(Math.Max(12, Math.Max((Size.X - 1400) / 2, Size.X * .045f)));
        float y = Mathf.Round(Math.Max(12, Math.Max((Size.Y - 920) / 2, Size.Y * .05f)));
        // A wrapped label can transiently request hundreds of pixels while it
        // still has zero width. Keep the requested edges anchored so the page
        // shrinks again when the containers settle after a render or reflow.
        page.OffsetLeft = x;
        page.OffsetRight = -x;
        page.OffsetTop = y;
        page.OffsetBottom = -y;
        float width = Size.X - 2 * x;
        rosterScroll.CustomMinimumSize = new Vector2(Math.Clamp(width * .245f, 210, 316), 0);
        columns.Columns = width - rosterScroll.CustomMinimumSize.X < 6.8f * TextScales[scaleIndex] ? 1 : 2;
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!IsVisibleInTree() || focusOrder.Count == 0 || inputEvent is not InputEventKey { Pressed: true } key)
        {
            return;
        }
        var viewport = GetViewport();
        var focus = viewport.GuiGetFocusOwner();
        int index = focusOrder.FindIndex(b => b == focus);
        int count = focusOrder.Count;
        switch (key.Keycode)
        {
            case Key.Tab:
                focusOrder[(index + count + (key.ShiftPressed ? -1 : 1)) % count].GrabFocus(false);
                break;
            case Key.Up:
            case Key.Down:
                if (rosterIds.Count > 0)
                {
                    int row = index >= 0 && index < rosterIds.Count
                        ? Math.Clamp(index + (key.Keycode == Key.Up ? -1 : 1), 0, rosterIds.Count - 1)
                        : Math.Max(0, rosterIds.IndexOf(selected.GetValueOrDefault()));
                    people[row].Button.GrabFocus(false);
                }
                break;
            case Key.Left:
            case Key.Right:
                focusOrder[(index + count + (key.Keycode == Key.Left ? -1 : 1)) % count].GrabFocus(false);
                break;
            case Key.Pageup:
            case Key.Pagedown:
                detailsScroll.ScrollVertical += (key.Keycode == Key.Pageup ? -1 : 1) * (int)(detailsScroll.Size.Y * .8f);
                break;
            default:
                return;
        }
        viewport.SetInputAsHandled();
    }

    private Label Print(Control parent, string name, Color color, int size, bool serif = false, bool wrap = false)
    {
        var label = Add(parent, new Label
        {
            Name = name,
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
            SizeFlagsHorizontal = wrap ? SizeFlags.ExpandFill : SizeFlags.Fill,
        });
        label.AddThemeColorOverride("font_color", color);
        if (serif)
        {
            label.AddThemeFontOverride("font", display);
        }
        typography.Add((label, size));
        return label;
    }

    private Button ActionButton(Control parent, string name, int width, Action pressed)
    {
        var button = Add(parent, new Button { Name = name, CustomMinimumSize = new Vector2(width, 36) });
        button.AddThemeStyleboxOverride("normal", Box(new Color("#263d36"), 6, 2));
        button.AddThemeStyleboxOverride("hover", Box(new Color("#3d594b"), 6, 2));
        button.AddThemeStyleboxOverride("pressed", Box(Cinnabar, 6, 2));
        button.Pressed += pressed;
        ConfigureButton(button, width > 40 ? 15 : 20);
        return button;
    }

    private void ConfigureButton(Button button, int size)
    {
        button.FocusMode = FocusModeEnum.All;
        button.MouseDefaultCursorShape = CursorShape.PointingHand;
        var focus = Box(Colors.Transparent);
        focus.SetBorderWidthAll(2);
        focus.BorderColor = Gold;
        button.AddThemeStyleboxOverride("focus", focus);
        button.AddThemeColorOverride("font_color", Paper);
        typography.Add((button, size));
    }

    private static void Rule(Control parent) => Add(parent, new ColorRect
    {
        Color = new Color("#af8a51"),
        CustomMinimumSize = new Vector2(1, 1),
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
    });

    private static PanelContainer Panel(Control parent, string name, StyleBox style)
    {
        var panel = Add(parent, new PanelContainer { Name = name });
        panel.AddThemeStyleboxOverride("panel", style);
        return panel;
    }

    private static StyleBoxFlat Box(Color fill, int horizontal = 0, int vertical = 0) => new()
    {
        BgColor = fill,
        ContentMarginLeft = horizontal,
        ContentMarginRight = horizontal,
        ContentMarginTop = vertical,
        ContentMarginBottom = vertical,
    };

    private static T Add<T>(Control parent, T child, int? separation = null) where T : Control
    {
        parent.AddChild(child);
        if (separation.HasValue)
        {
            child.AddThemeConstantOverride("separation", separation.Value);
        }
        return child;
    }
}
