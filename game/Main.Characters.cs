using Game.Application;
using Game.Content;
using Godot;
using Simulation.Core;

namespace Game.Presentation;

public partial class Main
{
    private CharacterInspectorQuery? characterQuery;
    private CharacterInspector? inspector;
    private Button? registerButton;
    private EntityId? selectedPerson;
    private string inspectorLocale = "ko-KR";

    private void InstallInspector(GeographicRuntimeArtifact geography, CharacterRuntimeArtifact characters)
    {
        characters.ValidateAgainst(geography.ContentChecksum);
        var strings = geography.Localization.ToDictionary(entry => (entry.Key, entry.Locale), entry => entry.Text);
        var simulation = CharacterSample191.CreateSimulation(characters.Characters);
        characterQuery = new(simulation.World, characters.Characters, geography.Geography.Graph,
            (id, locale) => strings.GetValueOrDefault((id, locale)), CharacterSample191.CaoCao);
        registerButton = GetNode<Button>("TopBar/Characters");
        StyleSelector(registerButton);
        registerButton.Pressed += () => OpenInspector(selectedPerson);
        registerButton.Visible = true;
        inspector = new CharacterInspector { Name = "CharacterInspector", Visible = false };
        AddChild(inspector);
        inspector.PersonSelected += id => OpenInspector(id);
        inspector.CloseRequested += CloseInspector;
        inspector.LanguageRequested += SwitchLanguage;
    }

    private void SwitchLanguage()
    {
        int next = locales!.Selected == 1 ? 0 : 1;
        locales.Select(next);
        ApplyLocale(next == 1 ? "ko-KR" : "en-US");
    }

    private bool OpenInspector(EntityId? id)
    {
        if (characterQuery is null || inspector is null)
        {
            return false;
        }

        var view = characterQuery.Read(id, inspectorLocale);
        if (view is null)
        {
            selectedPerson = null;
            CloseInspector();
            return false;
        }

        selectedPerson = view.SelectedId;
        inspector.Render(view, key => characterQuery.Text(key, inspectorLocale));
        return true;
    }

    private void CloseInspector()
    {
        inspector?.ClearView();
        registerButton?.GrabFocus(false);
    }
}
