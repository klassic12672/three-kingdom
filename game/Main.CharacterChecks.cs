#if DEBUG
using Godot;

namespace Game.Presentation;

public partial class Main
{
    private async void CheckInspector()
    {
        try
        {
            var panel = inspector ?? throw new InvalidDataException("Character inspector was not installed.");
            var query = characterQuery!;
            var start = inspectorLocale;
            var previousMode = map!.MapMode;
            T Find<T>(string name) where T : Node => (T)panel.FindChild(name, true, false);
            string Selected() => Find<Label>("SelectedName").Text;

            await Settle();
            Click(registerButton!);
            await Settle();
            Verify(panel.Visible && Find<Button>("Person0").ButtonPressed, "open and control");
            Verify(Find<Button>("Person0").HasFocus(), "initial focus");
            var frame = Find<PanelContainer>("Register").GetGlobalRect();
            Verify(GetViewportRect().Encloses(frame), $"panel fit {frame}");
            var initial = Selected();
            var names = new HashSet<string>();
            for (int i = 0; i < 8; i++)
            {
                var button = Find<Button>($"Person{i}");
                Verify(frame.Encloses(button.GetGlobalRect()), $"person {i} clipped");
                Click(button);
                await Settle();
                Verify(names.Add(Selected()) && button.ButtonPressed, $"person {i} activation");
                for (int j = 0; j < 4; j++)
                {
                    var group = Find<VBoxContainer>($"Section{j}");
                    Verify(group.IsVisibleInTree() && frame.Encloses(group.GetGlobalRect()), $"section {j} fit");
                }
            }

            Press(Key.Up);
            Press(Key.Enter);
            await Settle();
            Verify(Find<Button>("Person6").ButtonPressed, "keyboard activation");
            var before = selectedPerson;
            string oldName = Selected();
            Press(Key.L);
            await Settle();
            Verify(before == selectedPerson && oldName != Selected() && inspectorLocale != start, "language and selection");
            Click(Find<Button>("SwitchLanguage"));
            await Settle();
            Verify(Selected() == oldName && inspectorLocale == start, "language button");
            Press(Key.Key3);
            Verify(map.MapMode == previousMode, "modal shortcuts");
            Click(Find<Button>("Person0"));
            await Settle();
            Verify(Selected() == initial, "restore player");
            for (int i = 0; i < 3; i++)
            {
                Click(Find<Button>("Larger"));
                await Settle();
            }

            Verify(Find<Label>("TextScale").Text == "140%", "text scale");
            Verify(GetViewportRect().Encloses(Find<PanelContainer>("Register").GetGlobalRect()), "expanded layout");
            Press(Key.Pagedown);
            await Settle();
            Verify(Find<ScrollContainer>("DetailsScroll").ScrollVertical > 0, "expanded detail scroll");
            Press(Key.Escape);
            await Settle();
            Verify(!panel.Visible && Selected().Length == 0 && Find<Button>("Person0").AccessibilityName.Length == 0, "close and clear");
            Press(Key.C);
            await Settle();
            Verify(panel.Visible && Selected() == initial && query.Text("title", start) == Find<Label>("Title").Text, "reopen");
            Click(Find<Button>("Close"));
            Verify(!panel.Visible, "close button");
            GD.Print($"CHARACTER_INPUT_PASS locale={start} people={names.Count} sections=4 focus=keyboard scale=140");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"CHARACTER_INPUT_FAILURE {error}");
            GetTree().Quit(1);
        }
    }

    private static void Verify(bool condition, string reason)
    {
        if (!condition)
        {
            throw new InvalidDataException(reason);
        }
    }

    private async Task Settle()
    {
        for (int i = 0; i < 8; ++i)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private void Press(Key key)
    {
        foreach (bool down in new[] { true, false })
        {
            GetViewport().PushInput(new InputEventKey { Keycode = key, Pressed = down }, true);
        }
    }

    private void Click(Control button)
    {
        Vector2 p = button.GetGlobalRect().GetCenter();
        foreach (bool down in new[] { true, false })
        {
            GetViewport().PushInput(new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Position = p,
                GlobalPosition = p,
                Pressed = down,
            }, true);
        }
    }
}
#endif
