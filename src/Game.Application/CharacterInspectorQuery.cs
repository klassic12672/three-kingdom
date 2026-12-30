using Simulation.Core;

namespace Game.Application;

public sealed record InspectorPerson(EntityId Id, string Name, string Detail, bool IsCustom);
public sealed record InspectorRow(string Label, string Value);
public sealed record InspectorSection(string Heading, IReadOnlyList<InspectorRow> Rows);

public sealed record CharacterInspectorView(
    int ContractVersion,
    EntityId ControlledId,
    IReadOnlyList<InspectorPerson> Roster,
    EntityId SelectedId,
    string Name,
    string Subtitle,
    IReadOnlyList<InspectorSection> Sections);

/// <summary>Formats the fixed 191 sample's public catalogue and live, observer-filtered facts.</summary>
public sealed class CharacterInspectorQuery
{
    public const int Version = 1;
    private readonly IWorldQuery world;
    private readonly ControlledCharacterObserverFacade observer;
    private readonly Dictionary<EntityId, EntityId> names = [];
    private readonly Func<EntityId, string, string?> translate;

    public CharacterInspectorQuery(IWorldQuery world, CharacterWorldSnapshot catalog, GeographicGraphDefinition graph,
        Func<EntityId, string, string?> translate, EntityId? initialObserver)
    {
        this.world = world;
        observer = new(world, initialObserver);
        this.translate = translate;
        foreach (var item in catalog.IdentityDefinitions)
        {
            names.Add(item.Id, item.NameKey);
        }
        foreach (var item in catalog.FamilyDefinitions)
        {
            names.Add(item.Id, item.NameKey);
        }
        foreach (var item in catalog.HouseholdDefinitions)
        {
            names.Add(item.Id, item.NameKey);
        }
        foreach (var item in graph.Localities)
        {
            names.Add(item.Id, item.NameKey);
        }
    }

    public string Text(string key, string locale) =>
        translate(new EntityId($"loc:ui/inspector/{key}"), locale)
        ?? throw new InvalidDataException($"Missing inspector translation {locale}/{key}.");

    public CharacterInspectorView? Read(EntityId? requested, string locale)
    {
        if (!observer.TryGetControlledCharacterId(out EntityId controlled))
        {
            return null;
        }

        string T(string key) => Text(key, locale);
        string unknown = T("unknown");
        string none = T("none");
        string Lookup(EntityId key) => translate(key, locale) ?? unknown;
        string Label(EntityId? id) => id is EntityId key ? Lookup(names.GetValueOrDefault(key, key)) : unknown;
        string Age(CharacterProfile p) => T("age").Replace("{age}", p.Age.ToString(System.Globalization.CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
        var profiles = new Dictionary<EntityId, CharacterProfile>();
        var roster = new List<InspectorPerson>();
        foreach (EntityId id in CharacterSample191.Roster)
        {
            if (observer.TryGetCharacter(id, out var p))
            {
                profiles.Add(id, p);
                string detail = p.StructuredName.CourtesyNameKey is EntityId courtesy
                    ? $"{Lookup(courtesy)} · {Age(p)}" : Age(p);
                roster.Add(new(id, Lookup(p.StructuredName.PrimaryNameKey), detail,
                    id.Value.StartsWith("character:custom/", StringComparison.Ordinal)));
            }
        }

        EntityId subject = requested is EntityId idRequested && profiles.ContainsKey(idRequested)
            ? idRequested : controlled;
        if (!profiles.TryGetValue(subject, out CharacterProfile? profile) || !profiles.ContainsKey(controlled))
        {
            return null;
        }

        bool self = controlled == subject;
        string Name(EntityId id) => profiles.TryGetValue(id, out var p) ? Lookup(p.StructuredName.PrimaryNameKey) : unknown;
        string ListNames(IEnumerable<EntityId> ids) => Join(ids.Select(Name), none);
        string Labels(IEnumerable<EntityId> ids) => Join(ids.Select(id => Label(id)), none);
        var identity = new List<InspectorRow>
        {
            new(T("origin"), Label(profile.OriginLocationId)),
            new(T("culture"), Label(profile.CultureId)),
            new(T("reputation"), Labels(profile.ReputationIds)),
        };
        if (profile.PrivateDetails is { } details)
        {
            identity.Add(new(T("abilities"), Labels(details.AbilityIds.Concat(details.AcquiredEducationAbilityIds).Distinct())));
            identity.Add(new(T("aptitudes"), Labels(details.AptitudeIds)));
            identity.Add(new(T("traits"), Labels(details.TraitIds)));
            identity.Add(new(T("ambitions"), Labels(details.AmbitionIds)));
        }
        else
        {
            identity.Add(new(T("abilities"), unknown));
        }

        var social = new List<InspectorRow>();
        if (observer.TryGetRelationship(subject, out RelationshipSummary? relationships))
        {
            foreach (var relation in relationships.DetailedRelationships)
            {
                var memories = relation.ActiveMemories.Select(m => translate(m.MeaningId, locale) ?? T("memory"));
                string summary = Join(memories, T("memory"));
                if (relation.ExactDimensions is { } scores)
                {
                    summary += $"\n{T("trust")} {scores.Trust:+#;-#;0} · {T("respect")} {scores.Respect:+#;-#;0}";
                }
                social.Add(new(Name(relation.TargetCharacterId), summary));
            }
        }
        if (social.Count == 0)
        {
            social.Add(new(T("known"), self ? none : unknown));
        }

        // These three projections describe only active service to which the observer is a party.
        // A household, a family and an employer never imply each other.
        var memberships = world.Careers.RetinueMemberships
            .Where(m => m.IsActive && (m.LeaderCharacterId == controlled || m.MemberCharacterId == controlled));
        var tenures = world.Careers.EmploymentTenures.Where(t => t.IsActive &&
            (t.EmployeeCharacterId == controlled ||
             (t.Employer.Kind == ServicePrincipalKind.Character && t.Employer.PrincipalId == controlled)));
        void Service(string label, IEnumerable<string> people)
        {
            string value = Join(people, none);
            if (self || value != none)
            {
                social.Add(new(T(label), value));
            }
        }
        Service("retinue", memberships.Where(m => m.LeaderCharacterId == subject).Select(m => Name(m.MemberCharacterId)));
        Service("leader", memberships.Where(m => m.MemberCharacterId == subject).Select(m => Name(m.LeaderCharacterId)));
        Service("employer", tenures.Where(t => t.EmployeeCharacterId == subject).Select(t =>
            t.Employer.Kind == ServicePrincipalKind.Character ? Name(t.Employer.PrincipalId) : Label(t.Employer.PrincipalId)));
        Service("employees", tenures.Where(t => t.Employer.Kind == ServicePrincipalKind.Character &&
            t.Employer.PrincipalId == subject).Select(t => Name(t.EmployeeCharacterId)));

        var home = new List<InspectorRow> { new(T("family"), Label(profile.FamilyId)) };
        if (profile.HouseholdId is EntityId householdId && observer.TryGetHousehold(householdId, out var house))
        {
            home.Add(new(T("household"), Lookup(house.NameKey)));
            home.Add(new(T("head"), Name(house.HeadCharacterId)));
            home.Add(new(T("members"), ListNames(house.MemberIds)));
        }
        if (profile.ParentLinks.Count > 0)
        {
            home.Add(new(T("parents"), ListNames(profile.ParentLinks.Select(p => p.ParentCharacterId))));
        }
        if (profile.ChildLinks.Count > 0)
        {
            home.Add(new(T("children"), ListNames(profile.ChildLinks.Select(p => p.ChildCharacterId))));
        }
        foreach (var union in profile.LegalUnions.Where(u => u.Status == MarriageUnionStatus.Active))
        {
            home.Add(new(T(union.Form == MarriageUnionForm.PrincipalSpouse ? "spouse" : "concubinage"),
                Name(union.OtherParticipantCharacterId)));
        }
        foreach (var pact in profile.PoliticalBetrothals.Where(b => b.Status == PoliticalBetrothalStatus.Active))
        {
            home.Add(new(T("betrothal"), Name(pact.OtherParticipantCharacterId)));
        }
        foreach (var route in profile.RomanceRoutes.Where(r => r.Status == RomanceRouteStatus.Active))
        {
            social.Add(new(T("romance"), Name(route.OtherParticipantCharacterId)));
        }

        var succession = new List<InspectorRow>();
        if (observer.TryGetSuccession(subject, out var plan))
        {
            string absent = self ? none : unknown;
            succession.Add(new(T("designation"), plan.CurrentDesignation is { } d ? Name(d.HeirCharacterId) : absent));
            succession.Add(new(T("claims"), Join(plan.ActiveClaims.Select(c => Name(c.ClaimantCharacterId)), absent)));
            succession.Add(new(T("support"), Join(plan.ActiveSupports.Select(s =>
                $"{Name(s.SupporterCharacterId)} → {Name(s.SupportedCandidateCharacterId)}"), absent)));
            string outcome = plan.CompletedResolution switch
            {
                { Status: SuccessionResolutionStatus.Selected, SelectedSuccessorCharacterId: EntityId heir } => Name(heir),
                { Status: SuccessionResolutionStatus.Disputed } dispute =>
                    $"{T("disputed")} · {ListNames(dispute.DisputedCandidateCharacterIds)}",
                { Status: SuccessionResolutionStatus.NoSuccessor } => none,
                _ => T("unresolved"),
            };
            succession.Add(new(T("successor"), outcome));
            if (plan.Regency is { } regency)
            {
                succession.Add(new(T("regency"), T("required")));
                succession.Add(new(T("regent"), regency.RegentCharacterId is EntityId regent ? Name(regent) : T("unresolved")));
            }
        }

        string subtitle = profile.StructuredName.CourtesyNameKey is EntityId courtesyKey
            ? $"{T("courtesy")} {Lookup(courtesyKey)} · " : "";
        subtitle += $"{Age(profile)} · {T(profile.VitalStatus == CharacterVitalStatus.Alive ? "alive" : "dead")}";
        InspectorSection Section(string key, List<InspectorRow> rows) => new(T(key), rows.AsReadOnly());
        return new(Version, controlled, roster.AsReadOnly(), subject, Name(subject), subtitle,
            Array.AsReadOnly<InspectorSection>([Section("identity", identity), Section("relations", social),
                Section("home", home), Section("succession", succession)]));
    }

    private static string Join(IEnumerable<string> values, string fallback)
    {
        string result = string.Join(", ", values);
        return result.Length == 0 ? fallback : result;
    }
}
