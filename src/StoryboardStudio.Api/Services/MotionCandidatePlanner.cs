using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Checks an ordered plan of one to four action spans against one cleared
/// library and one performance, and says why a plan is refused in terms of the
/// pair of spans that refuse it. Writes nothing; the same check runs when the
/// artist looks at a plan and again when an attempt is asked for.
/// <para>
/// A plan is compiled one of two ways. When the compiler offers
/// <c>animation-sequence</c>, the whole plan becomes one clip that plays from the
/// performance's frame 0, so the plan starts at frame 0 and every span starts on a
/// whole source frame. Otherwise only the span that holds the contact is compiled,
/// placed so its beats land where the performance puts them.
/// </para>
/// </summary>
internal static class MotionCandidatePlanner
{
    /// <summary>One checked span: the artist's frames, the action, its source and the source frame it starts on.</summary>
    internal sealed record PlannedSpan(
        int Index, MotionPlanSpanRequest Span, MotionActionDefinition Action, MotionActionCoverageOptions Coverage, int SourceInFrame);

    internal sealed record Checked(
        MotionPlanVerdict Verdict,
        PerformanceContactV1? Contact,
        MotionPlanSpanRequest? CompiledSpan,
        MotionActionCoverageOptions? CompiledCoverage,
        MotionActionDefinition? CompiledAction,
        int ClipStartFrame,
        bool Assembled = false,
        PlannedSpan[]? Spans = null);

    public static Checked Check(
        MotionLibraryOptions library, string[] libraryProblems, ScenePerformancePayloadV1 payload,
        string? contactId, MotionPlanSpanRequest[]? requested, string propName, bool assemble = false)
    {
        var problems = new List<string>();
        var notes = new List<string>();
        var fps = payload.FramesPerSecond;
        var maxOverlap = MotionCandidateCatalog.MaxOverlapFrames(fps);
        var spans = requested ?? [];
        var name = string.IsNullOrWhiteSpace(library.Name) ? library.Id : library.Name;

        if (libraryProblems.Length > 0) problems.AddRange(libraryProblems);
        if (spans.Length is < 1 or > MotionCandidateCatalog.MaxSpans)
            problems.Add($"A plan has one to {MotionCandidateCatalog.MaxSpans} spans.");

        var rows = new List<(MotionPlanSpanRequest Span, MotionActionDefinition? Action, MotionActionCoverageOptions? Coverage)>();
        foreach (var (span, index) in spans.Take(MotionCandidateCatalog.MaxSpans).Select((span, index) => (span, index)))
        {
            var action = MotionCandidateCatalog.Action(span?.ActionId);
            MotionActionCoverageOptions? coverage = null;
            var number = index + 1;
            if (span is null || action is null)
            {
                problems.Add($"Span {number} names an action this build does not know.");
                rows.Add((span ?? new MotionPlanSpanRequest("", 0, 0), null, null));
                continue;
            }
            if (!library.Actions.TryGetValue(action.Id, out coverage))
                problems.Add($"{action.Label} has no source in {name}. Choose another action, or a library that covers it.");
            else if (MotionCandidateCatalog.CoverageProblem(action, coverage) is { } coverageProblem)
            {
                problems.Add(coverageProblem);
                coverage = null;
            }
            if (span.StartFrame < 0 || span.EndFrame > payload.DurationFrames || span.EndFrame <= span.StartFrame)
                problems.Add($"Span {number} ({action.Label}) must run forwards inside the performance, frames 0 to {payload.DurationFrames}.");
            else if (coverage is not null && !coverage.Loop)
            {
                var asked = (span.EndFrame - span.StartFrame) / (double)fps;
                var held = coverage.SourceOut - coverage.SourceIn;
                if (asked > held + 1.0 / fps + 1e-9)
                    problems.Add($"{action.Label} at frames {span.StartFrame}–{span.EndFrame} lasts {MotionCandidateCatalog.Seconds(asked)} s, "
                        + $"but {coverage.Clip} covers {MotionCandidateCatalog.Seconds(held)} s of it. Shorten the span, or choose another source.");
            }
            rows.Add((span, action, coverage));
        }

        for (var i = 1; i < rows.Count; i++)
        {
            if (rows[i].Span.StartFrame <= rows[i - 1].Span.StartFrame)
            {
                problems.Add("Spans must be listed in the order they start.");
                break;
            }
        }

        var transitions = new List<MotionTransitionSummary>();
        for (var i = 1; i < rows.Count; i++)
        {
            var (before, after) = (rows[i - 1], rows[i]);
            if (before.Action is null || after.Action is null) continue;
            var label = $"{before.Action.Label} → {after.Action.Label}";
            var overlap = before.Span.EndFrame - after.Span.StartFrame;
            string? refusal = null;
            if (after.Span.EndFrame <= before.Span.EndFrame)
                refusal = $"{after.Action.Label} ends inside {before.Action.Label}. Each span must hand over to the next.";
            else if (overlap < 0)
                refusal = $"Frames {before.Span.EndFrame}–{after.Span.StartFrame} have no motion between {before.Action.Label} and {after.Action.Label}. "
                    + $"Overlap them by 1 to {maxOverlap} frames, or choose another source or a revised path.";
            else if (overlap == 0)
                refusal = $"{before.Action.Label} ends exactly where {after.Action.Label} starts, so there is nothing to blend. "
                    + $"Overlap them by 1 to {maxOverlap} frames.";
            else if (overlap > maxOverlap)
                refusal = $"{before.Action.Label} and {after.Action.Label} overlap by {overlap} frames; a transition blends at most {maxOverlap}. "
                    + "Shorten the overlap, or revise the path.";
            string foot = "either";
            if (refusal is null && before.Coverage is not null && after.Coverage is not null)
            {
                var exit = MotionCandidateCatalog.Foot(before.Coverage.ExitFoot);
                var entry = MotionCandidateCatalog.Foot(after.Coverage.EntryFoot);
                if (exit != "both" && entry != "both" && exit != entry)
                    refusal = $"{before.Action.Label} ends on the {exit} foot but {after.Action.Label} starts on the {entry}. "
                        + "Choose another source for one of them, or revise the path.";
                else foot = exit != "both" ? exit : entry != "both" ? entry : "either";
            }
            if (refusal is null && i + 1 < rows.Count && rows[i + 1].Action is { } third && rows[i + 1].Span.StartFrame < before.Span.EndFrame)
                refusal = $"{third.Label} starts at frame {rows[i + 1].Span.StartFrame}, inside the blend from {before.Action.Label} to {after.Action.Label}. "
                    + "A frame blends at most two actions: start it later, or shorten the overlap.";
            if (refusal is not null) problems.Add($"Spans {i} and {i + 1} ({label}): {refusal}");
            transitions.Add(new MotionTransitionSummary(i, i + 1, label, Math.Max(0, overlap), refusal is null,
                refusal ?? $"{before.Action.Label} hands over to {after.Action.Label} over {overlap} frames, on the {foot} foot (declared, not measured)."));
        }

        // The contact: wholly inside one span, and clear of both blends.
        PerformanceContactV1? contact = payload.Contacts.FirstOrDefault(x => x.Id == contactId?.Trim());
        int? contactSpan = null;
        if (contact is null) problems.Add("Choose the contact the candidate should hold; this performance has none by that name.");
        else
        {
            var effector = Effector(contact.Effector);
            var holding = rows.Select((row, index) => (row, index))
                .Where(x => x.row.Span.StartFrame <= contact.StartFrame && contact.EndFrame <= x.row.Span.EndFrame)
                .ToArray();
            var touching = rows.Select((row, index) => (row, index))
                .Where(x => x.row.Span.StartFrame < contact.EndFrame && contact.StartFrame < x.row.Span.EndFrame)
                .ToArray();
            if (holding.Length == 0)
            {
                problems.Add(touching.Length > 1 && touching[0].row.Action is { } a && touching[1].row.Action is { } b
                    ? $"The {effector}'s hold on {propName} (frames {contact.StartFrame}–{contact.EndFrame}) crosses the blend between {a.Label} and {b.Label}. "
                      + "A held hand is never blended across a transition: keep the hold inside one span."
                    : $"No span holds the {effector}'s contact with {propName} (frames {contact.StartFrame}–{contact.EndFrame}). Add a Reach, Grip or Release span around it.");
            }
            else
            {
                var (row, index) = holding[0];
                var previousEnd = index > 0 ? rows[index - 1].Span.EndFrame : int.MinValue;
                var nextStart = index + 1 < rows.Count ? rows[index + 1].Span.StartFrame : int.MaxValue;
                if (contact.StartFrame < previousEnd && index > 0 && rows[index - 1].Action is { } previous)
                    problems.Add($"The {effector}'s hold on {propName} (frames {contact.StartFrame}–{contact.EndFrame}) crosses the blend between {previous.Label} and "
                        + $"{row.Action?.Label} (frames {row.Span.StartFrame}–{previousEnd}). A held hand is never blended across a transition: keep the hold inside one span.");
                else if (contact.EndFrame > nextStart && rows[index + 1].Action is { } next)
                    problems.Add($"The {effector}'s hold on {propName} (frames {contact.StartFrame}–{contact.EndFrame}) crosses the blend between {row.Action?.Label} and "
                        + $"{next.Label} (frames {nextStart}–{row.Span.EndFrame}). A held hand is never blended across a transition: keep the hold inside one span.");
                else if (row.Action is { } action && action.TargetKind != MotionCandidateCatalog.Anchor)
                    problems.Add($"{action.Label} does not aim at an anchor. Hold the contact in a Reach, Grip or Release span.");
                else contactSpan = index;
            }
            if (MotionCandidateCatalog.Rig(library.Rig) is { } rig && !rig.ContainsKey(contact.Effector))
                problems.Add($"{name}'s rig has no {effector} effector in this build.");
        }

        // Events keep their order: where a source declares the same events, the
        // performance must meet them in the order the clip plays them.
        var ordered = payload.Events.OrderBy(x => x.Frame).ToArray();
        foreach (var row in rows)
        {
            if (row.Coverage is null || row.Action is null) continue;
            var declared = row.Coverage.Events.OrderBy(x => x.SourceSeconds).Select(x => x.Name.Trim()).ToList();
            var inside = ordered.Where(x => x.Frame >= row.Span.StartFrame && x.Frame <= row.Span.EndFrame)
                .Select(x => (Event: x, Order: declared.FindIndex(d => string.Equals(d, x.Id, StringComparison.OrdinalIgnoreCase)
                                                                  || string.Equals(d, x.Name, StringComparison.OrdinalIgnoreCase))))
                .Where(x => x.Order >= 0).ToArray();
            for (var i = 1; i < inside.Length; i++)
            {
                if (inside[i].Order < inside[i - 1].Order)
                {
                    problems.Add($"{row.Action.Label}: {inside[i - 1].Event.Name} comes before {inside[i].Event.Name} in the performance, "
                        + $"but after it in {row.Coverage.Clip}. Choose another source, or revise the path.");
                    break;
                }
            }
        }

        // Assembled: the clip is the whole plan from frame 0, every span starting on a whole source frame.
        var sourceFrames = new int[rows.Count];
        if (assemble)
        {
            if (rows.Count > 0 && rows[0].Span.StartFrame != 0)
                problems.Add($"The plan starts at frame {rows[0].Span.StartFrame}. The compiler assembles it into one clip that plays from the performance's "
                    + "frame 0, so start the first action at frame 0; an Idle can fill the wait.");
            for (var i = 0; i < rows.Count; i++)
            {
                if (rows[i].Coverage is not { } coverage || rows[i].Action is not { } action) continue;
                var exact = coverage.SourceIn * fps;
                sourceFrames[i] = (int)Math.Round(exact, MidpointRounding.AwayFromZero);
                if (Math.Abs(exact - sourceFrames[i]) > 1e-6)
                    problems.Add($"{action.Label} starts {MotionCandidateCatalog.Seconds(coverage.SourceIn)} s into {coverage.Clip}, which at {fps} fps is "
                        + "between frames. Choose another source for it.");
            }
        }

        // The compiled span: the clip must start on a whole frame, at or after frame 0.
        var clipStart = 0;
        if (!assemble && contactSpan is { } compiled && rows[compiled].Coverage is { } compiledCoverage)
        {
            var exact = rows[compiled].Span.StartFrame - compiledCoverage.SourceIn * fps;
            clipStart = (int)Math.Round(exact, MidpointRounding.AwayFromZero);
            if (Math.Abs(exact - clipStart) > 1e-6)
                problems.Add($"{rows[compiled].Action!.Label} starts {MotionCandidateCatalog.Seconds(compiledCoverage.SourceIn)} s into {compiledCoverage.Clip}, "
                    + $"which at {fps} fps puts the clip's start between frames. Move the span by a frame, or choose another source.");
            else if (clipStart < 0)
                problems.Add($"{rows[compiled].Action!.Label} starts {MotionCandidateCatalog.Seconds(compiledCoverage.SourceIn)} s into {compiledCoverage.Clip}, "
                    + "so the clip would begin before frame 0. Start the span later, or choose another source.");
        }

        if (assemble) notes.Add(MotionCandidateCatalog.SequenceNote);
        else if (rows.Count > 1) notes.Add(MotionCandidateCatalog.AssemblyNote);
        if (assemble && rows.Count > 0 && rows.Max(r => r.Span.EndFrame) is var planEnd && planEnd < payload.DurationFrames)
            notes.Add($"After frame {planEnd} the actor holds the plan's last pose.");
        notes.Add(assemble
            ? "Feet, speeds and events are the library's declarations; the compiler measures each hand-over when it assembles the clip."
            : "Feet, speeds and events are the library's declarations, not measurements.");
        foreach (var beat in ordered.Where(x => rows.Count > 0 && (x.Frame < rows.Min(r => r.Span.StartFrame) || x.Frame > rows.Max(r => r.Span.EndFrame))))
            notes.Add($"{beat.Name} at frame {beat.Frame} is outside the plan.");

        var summaries = rows.Select((row, index) => new MotionPlanSpanSummary(
            index + 1, row.Action?.Id ?? "", row.Action?.Label ?? "", row.Span.StartFrame, row.Span.EndFrame,
            row.Coverage?.Clip ?? "", row.Coverage?.SourceIn ?? 0, row.Coverage?.SourceOut ?? 0,
            MotionCandidateCatalog.Foot(row.Coverage?.EntryFoot), MotionCandidateCatalog.Foot(row.Coverage?.ExitFoot),
            index == contactSpan, assemble || index == contactSpan)).ToArray();
        var ok = problems.Count == 0 && contactSpan is not null;
        var verdict = new MotionPlanVerdict(ok, summaries, [.. transitions], contactSpan is null ? null : contactSpan + 1,
            [.. problems.Distinct(StringComparer.Ordinal)], [.. notes], assemble ? MotionCandidateCatalog.SequenceNote : MotionCandidateCatalog.AssemblyNote);
        return ok
            ? new Checked(verdict, contact, rows[contactSpan!.Value].Span, rows[contactSpan.Value].Coverage, rows[contactSpan.Value].Action, clipStart,
                assemble, [.. rows.Select((row, index) => new PlannedSpan(index + 1, row.Span, row.Action!, row.Coverage!, sourceFrames[index]))])
            : new Checked(verdict, contact, null, null, null, 0, assemble);
    }

    public static string Effector(string effector) => effector switch
    {
        "RightHand" => "right hand",
        "LeftHand" => "left hand",
        "RightFoot" => "right foot",
        "LeftFoot" => "left foot",
        _ => effector,
    };
}
