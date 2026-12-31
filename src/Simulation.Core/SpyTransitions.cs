using static Simulation.Core.SpyAction;

namespace Simulation.Core;

public sealed partial class EspionageWorldState
{
    private EspionageResolvedEventPayload Reduce(SpyDecision d)
    {
        ValidateDecision(d);
        var r = d.Request;
        if (r.Action == Sweep)
        {
            var faction = Home(d.ActorId);
            var current = GetWatch(faction, r.SubjectId);
            Require((current?.Revision ?? 0) == r.ExpectedRevision && current?.Covers(d.Date) != true,
                "Stale or overlapping counterintelligence watch.");
            return new(d, null, new(EspionageSystem.Version, faction, r.SubjectId, r.ExpectedRevision + 1,
                d.Date, After(d.Date, EspionageSystem.WatchDays)));
        }
        if (r.Action == Recruit)
        {
            var a = r.Assignment!;
            Require(!missions.ContainsKey(r.SubjectId) && !recruited.Contains(a.AgentId),
                "The mission or the recruit already has an assignment from this sponsor.");
            var mission = new SpyMission(EspionageSystem.Version, r.SubjectId, a, 1, 1, SpyStatus.Offered,
                After(d.Date, EspionageSystem.OfferDays), d.Evidence.ServiceRevision, SpyAllegiance.Sponsor,
                0, 0, null, false, null, null, null, null, null);
            return new(d, mission, null);
        }

        var before = GetMission(r.SubjectId);
        Require(before is { Open: true } && before.ExpiresOn.CompareTo(d.Date) >= 0
            && r.ExpectedRevision == before.RevisionFor(r.Action),
            "Closed, expired or stale intelligence mission.");
        var next = before with { Revision = before.Revision + 1 };
        if (r.Action == Review)
        {
            var reason = d.Evidence.Reason!.Value;
            Require((reason != SpyEndReason.Deadline || before.ExpiresOn == d.Date)
                && (reason != SpyEndReason.CoverLost || before.Assignment.Cover == SpyCover.Clerk)
                && (reason != SpyEndReason.ContactUnavailable || before.ContactId is not null),
                "The review does not apply to this operation.");
            return new(d, Close(next, reason == SpyEndReason.Deadline ? SpyStatus.Expired : SpyStatus.Cancelled)
                with { EndReason = reason }, null);
        }
        if (r.Action == Recall) return new(d, Close(next, SpyStatus.Recalled), null);
        if (before.Status == SpyStatus.Offered)
        {
            Require(r.Action is Accept or Decline, "The recruit has not accepted the mission.");
            if (r.Action == Decline) return new(d, Close(next, SpyStatus.Declined), null);
            Require(!duty.ContainsKey(d.ActorId), "An existing commitment prevents acceptance.");
            return new(d, next with
            {
                Status = SpyStatus.Active,
                Loyalty = d.Evidence.Loyalty!.Value,
                HandlerRevision = next.HandlerRevision + 1,
                ExpiresOn = After(d.Date, EspionageSystem.AssignmentDays),
            }, null);
        }
        return new(d, FieldAction(next, d), null);
    }

    private static SpyMission Close(SpyMission m, SpyStatus status) =>
        m with { Status = status, Pending = null, HandlerRevision = m.HandlerRevision + 1 };

    private SpyMission FieldAction(SpyMission m, SpyDecision d)
    {
        var a = m.Assignment;
        var action = d.Request.Action;
        if (action == Quit) return Close(m, SpyStatus.Withdrawn);
        if (m.Allegiance == SpyAllegiance.ApproachedTarget)
        {
            return action switch
            {
                AcceptDouble => m with { Allegiance = SpyAllegiance.Double },
                Expose => Close(m, SpyStatus.Exposed),
                _ => throw new SimulationValidationException("The approached ruler must decide first."),
            };
        }
        if (action == OfferDouble)
        {
            Require(m.Allegiance == SpyAllegiance.Sponsor && m.Loyalty <= 60 && m.Pending is null && m.ContactId is null,
                "The agent cannot offer double service under these conditions.");
            return m with { Allegiance = SpyAllegiance.ApproachedTarget };
        }
        if (action is Join or Denounce)
        {
            Require(m.ContactId == d.ActorId && !m.Colluding, "A contact must answer a current invitation.");
            if (action == Denounce) return Close(m, SpyStatus.Exposed);
            Require(!duty.ContainsKey(d.ActorId), "An existing commitment prevents collusion.");
            Require(d.Evidence.ContactTrust >= 0, "The contact resents the agent more than they trust them.");
            return m with { Colluding = true };
        }

        int risk;
        switch (action)
        {
            case Invite:
                Require(m.Allegiance == SpyAllegiance.Sponsor && m.ContactId is null,
                    "Only one local invitation is available to a loyal agent.");
                risk = 15;
                break;
            case ObserveStores:
            case ObserveReserve:
                Require(m.Pending is null && (action == ObserveStores || m.Access >= 2),
                    "An observation is pending or the agent lacks access.");
                risk = action == ObserveStores ? 20 : 30;
                break;
            case Send:
                Require(m.Pending is not null, "There is no undelivered observation.");
                risk = 10;
                break;
            case DisruptSupply:
                Require(m.Colluding && m.Pending is null && m.Allegiance == SpyAllegiance.Sponsor,
                    "Disrupting a depot needs the consent of an insider and no pending dispatch.");
                Require(!disruptions.TryGetValue((a.TargetId, a.StopId), out var previous)
                    || previous[^1].Until.CompareTo(d.Date) <= 0, "An existing disruption cannot be extended.");
                risk = 45;
                break;
            default:
                throw new SimulationValidationException("Invalid decision at this stage of a mission.");
        }

        // Check detection before any observation, delivery or interruption takes effect.
        bool guarded = GetWatch(a.TargetId, a.StopId)?.Covers(d.Date) == true;
        m = m with { Suspicion = Math.Min(100, m.Suspicion + risk) };
        if (m.Allegiance != SpyAllegiance.Double && m.Suspicion + (guarded ? 50 : 0) >= 100)
            return Close(m, SpyStatus.Exposed);

        return action switch
        {
            Invite => m with { ContactId = d.Request.ContactId },
            ObserveStores or ObserveReserve => m with { Pending = Observe(m, d) },
            Send => m with
            {
                Delivered = new(m.Pending!, d.Date),
                Pending = null,
                HandlerRevision = m.HandlerRevision + 1,
            },
            DisruptSupply => Close(m, SpyStatus.Completed) with
            {
                DisruptedOn = d.Date,
                BlockedUntil = After(d.Date, EspionageSystem.DisruptionDays),
            },
            _ => throw new SimulationValidationException("Unknown field decision."),
        };
    }

    private SpyObservation Observe(SpyMission m, SpyDecision d)
    {
        var topic = d.Request.Action == ObserveStores ? IntelligenceTopic.Stores : IntelligenceTopic.Reserve;
        var actual = d.Evidence.Reading!.Value;
        // An assignment-local draw cannot advance the campaign RNG on validation, reload or a cancelled order.
        var context = FormattableString.Invariant($"{m.MissionId.Value}/{m.Revision}/{(int)topic}");
        int roll = new DeterministicRandomStreams(seed).NextInt32(EspionageSystem.SystemId, context, 100);
        int confidence = Math.Clamp(40 + 15 * m.Access + m.Loyalty / 5 - m.Suspicion / 5, 15, 90);
        var origin = m.Allegiance == SpyAllegiance.Double ? ReportOrigin.Fabricated
            : roll < confidence ? ReportOrigin.Accurate
            : roll < (100 + confidence) / 2 ? ReportOrigin.Partial : ReportOrigin.Mistaken;
        var claim = origin switch
        {
            ReportOrigin.Accurate => actual,
            ReportOrigin.Partial => IntelligenceBand.Unknown,
            ReportOrigin.Fabricated => actual is IntelligenceBand.Empty or IntelligenceBand.Low
                ? IntelligenceBand.High : IntelligenceBand.Low,
            _ => actual == IntelligenceBand.High ? IntelligenceBand.Moderate : actual + 1,
        };
        var reportId = StableId.Hash("report", "observation.v1", m.MissionId.Value,
            StableId.FormatDate(d.Date), d.CommandId.Value);
        return new(reportId, topic, d.Date, claim, confidence, m.Access, origin);
    }
}
