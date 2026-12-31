namespace Simulation.Core;

public sealed partial class WarWorldState
{
    internal static IEnumerable<CharacterConditionChange> ReleaseChanges(CharacterConditionActionResolvedEventPayload action)
    {
        if (action.Outcome is CharacterConditionChangedOutcome ordinary)
        {
            yield return ordinary.Change;
            yield break;
        }
        var death = action.Outcome switch
        {
            CharacterDeathResolvedOutcome d => d.Death,
            HouseholdHeadDeathResolvedOutcome h => h.Death,
            CharacterSuccessionDeathResolvedOutcome s => s.Death,
            _ => null,
        };
        if (death is null) yield break;
        yield return death.ConditionChange;
        foreach (var release in death.ReleasedCustodyChanges) yield return release;
    }

    internal void RecordRelease(CampaignEvent item, CharacterConditionActionResolvedEventPayload action)
    {
        if (prisoners.Count == 0) return;
        foreach (var change in ReleaseChanges(action))
        {
            if (prisoners.TryGetValue(change.CharacterId, out var prior)
                && change.CurrentCondition.CustodyStatus == CharacterCustodyStatus.Free)
                RestoreRelease(new(prior.Capture.SourceEventId, item.EventId, item.Priority, change), item.ResolutionDate);
        }
    }

    private static WarMoment ReleaseMoment(WarRelease entry)
    {
        Require(entry is { Change.ResolutionDate.IsValid: true }, "Invalid release date.");
        return new(entry.Change.ResolutionDate, ResolutionPhase.Commands, entry.Priority, entry.EventId);
    }

    private void RestoreRelease(WarRelease entry, CampaignDate date)
    {
        var when = ReleaseMoment(entry);
        var change = entry.Change;
        Require(prisoners.TryGetValue(change.CharacterId, out var prior) && entry.CaptureEventId == prior.Capture.SourceEventId
            && change.SourceCommandId.IsValid && entry.EventId == CharacterConditionIds.DeriveActionEventId(when.Date, change.SourceCommandId)
            && change.ChangeId == CharacterConditionIds.DeriveChangeId(entry.EventId, change.CharacterId)
            && change.ContractVersion == CharacterConditionContractVersions.Change
            && change.PreviousCondition is { CustodyStatus: CharacterCustodyStatus.Captive }
            && change.PreviousCondition.CustodianId == prior.Capture.CaptorId
            && change.CurrentCondition is { CustodyStatus: CharacterCustodyStatus.Free, CustodianId: null }
            && when.CompareTo(prior.At) > 0 && when.Date.CompareTo(date) <= 0
            && (releases.Count == 0 || ReleaseMoment(releases[^1]).CompareTo(when) <= 0),
            "The released officer has no corresponding war capture.");
        releases.Add(entry);
        prisoners.Remove(change.CharacterId);
    }

    private void VerifyCaptureMemory(OfficerCapture capture, CampaignDate date)
    {
        Require(world.Relationships.TryGetSubjectHistory(capture.PrisonerId, out var history),
            "A campaign capture requires its relationship consequence.");
        var direction = history.DetailedRelationships.SingleOrDefault(r => r.TargetCharacterId == capture.CaptorId);
        var retained = direction?.Memories.SingleOrDefault(m => m.SourceEventId == capture.SourceEventId);
        if (retained is not null)
        {
            Require(retained.SourceKind == RelationshipMemorySourceKind.CharacterCondition && retained.ConsequenceIndex == 0
                && retained.MeaningId.Value == "memory_meaning:condition/entered_custody"
                && retained.ResolutionDate == date, "The captured officer's memory differs from the encounter.");
            return;
        }
        bool Covers(long count, CampaignDate? start, CampaignDate? end) =>
            count > 0 && start is CampaignDate first && end is CampaignDate last
            && first.CompareTo(date) <= 0 && last.CompareTo(date) >= 0;
        var summary = direction?.FoldedMemories ?? history.ArchivedRelationships
            .SingleOrDefault(r => r.TargetCharacterId == capture.CaptorId)?.FoldedMemories;
        var distant = history.DistantHistory;
        Require(summary is not null && Covers(summary.MemoryCount, summary.EarliestDate, summary.LatestDate)
            || Covers(distant.MemoryCount, distant.EarliestDate, distant.LatestDate),
            "The recorded capture is absent from both detailed and folded relationship history.");
    }

    private void ValidateConsequences()
    {
        foreach (var (id, prisoner) in prisoners)
            Require(world.Characters.TryGetCharacterProfile(id, out var actor)
                && actor.Condition.CustodyStatus == CharacterCustodyStatus.Captive
                && actor.Condition.CustodianId == prisoner.Capture.CaptorId, "Missing officer custody without a release.");

        // Only a registered external control change can replace claims or local acceptance.
        // Walk those changes backwards so later occupations do not rewrite the declaration.
        var prior = new Dictionary<EntityId, WarSeatChange>();
        HashSet<EntityId> checkedOccupation = [];
        int index = changes.Count - 1;
        foreach (var item in ledger.AsEnumerable().Reverse())
        {
            var d = item.Decision;
            if (d.Request.Action == WarAction.Resolve && item.Result.Result?.Capture is { } capture)
                VerifyCaptureMemory(capture, d.Date);
            while (index >= 0 && WarMoment.Of(changes[index].Change).CompareTo(WarMoment.Of(d)) > 0)
            {
                var change = changes[index--];
                prior[change.Change.StopId] = change;
                checkedOccupation.Remove(change.Change.StopId);
            }
            var stop = item.Result.Declaration.ObjectiveStopId;
            var seat = world.Geography.WarSeat(stop);
            var recorded = prior.GetValueOrDefault(stop);
            Require(d.Evidence.Acceptance == (recorded?.PreviousAcceptance ?? seat.LocalAcceptance),
                "The battle cannot use a different level of local acceptance.");
            if (d.Request.Declaration?.Ground == WarGround.TerritorialClaim)
            {
                var claims = recorded?.PreviousClaims ?? seat.Claims;
                Require(claims.SingleOrDefault(c => c.ClaimantId == d.Request.FactionId)?.Strength == d.Evidence.Claim,
                    "Missing evidence for the claimed war objective.");
            }
            if (item.Transfer is { } transfer && checkedOccupation.Add(stop))
                Require((recorded?.PreviousOccupation ?? seat.Occupied) == transfer.Occupied, "Inconsistent military occupation.");
        }
    }
}
