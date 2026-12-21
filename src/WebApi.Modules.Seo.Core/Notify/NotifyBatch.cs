namespace soft.square.net.WebApi.Modules.Seo.Core.Notify;

/// <summary>Where a notification is.</summary>
public static class NotifyStates
{
    /// <summary>Waiting for its time (the debounce) or for a retry.</summary>
    public const string Pending = "pending";
    public const string Sent = "sent";
    /// <summary>Given up: the engine refused it, or it failed <see cref="NotifyBatch.MaxAttempts"/> times.</summary>
    public const string Failed = "failed";
    /// <summary>Not sent on purpose (notifications or this engine were switched off before its time).</summary>
    public const string Skipped = "skipped";
}

/// <summary>Why a notification exists.</summary>
public static class NotifyTriggers
{
    public const string Event = "event";
    public const string Manual = "manual";
}

/// <summary>
/// One notification to one engine: the queue and the log in one row. A change of a post adds its addresses to the engine's
/// waiting notification (debounce) or starts one; the background job sends it when its time comes, and writes the engine's
/// answer here. Shown on the Search engines page.
/// </summary>
public sealed class NotifyBatch : AggregateRoot<int>, ITenantOwned
{
    public const int MaxAttempts = 5;
    public const int MaxUrls = 10_000;
    public const int AnswerMaxLength = 1000;
    public const int ReasonMaxLength = 200;

    private NotifyBatch() { } // EF Core

    public NotifyBatch(string engine, string trigger, DateTimeOffset now, DateTimeOffset dueAt)
    {
        Engine = engine;
        Trigger = trigger;
        CreatedAt = now;
        DueAt = dueAt;
    }

    public string TenantId { get; set; } = "";
    public string Engine { get; private set; } = "";
    public string Trigger { get; private set; } = "";
    public string State { get; private set; } = NotifyStates.Pending;

    /// <summary>Addresses that were published or changed, one per line.</summary>
    public string Updated { get; private set; } = "";

    /// <summary>Addresses that were taken down (gone), one per line.</summary>
    public string Deleted { get; private set; } = "";

    /// <summary>What changed, for people: "post 12 published; post 14 updated".</summary>
    public string Reason { get; private set; } = "";

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset DueAt { get; private set; }
    public DateTimeOffset? AttemptedAt { get; private set; }
    public int Attempts { get; private set; }

    /// <summary>The engine's HTTP status, when it answered.</summary>
    public int? HttpStatus { get; private set; }

    /// <summary>What the engine answered, or why the call failed (cut short; never a secret).</summary>
    public string? Answer { get; private set; }

    public IReadOnlyList<string> UpdatedUrls => Lines(Updated);
    public IReadOnlyList<string> DeletedUrls => Lines(Deleted);

    /// <summary>Joins more changes to this notification while it waits; false when it is no longer waiting (start another).</summary>
    public bool Add(IEnumerable<string> updated, IEnumerable<string> deleted, string reason)
    {
        if (State != NotifyStates.Pending || Attempts > 0) return false;
        var up = new List<string>(UpdatedUrls);
        var gone = new List<string>(DeletedUrls);
        foreach (var url in deleted) { up.Remove(url); if (!gone.Contains(url)) gone.Add(url); }
        foreach (var url in updated) { gone.Remove(url); if (!up.Contains(url)) up.Add(url); }
        Updated = string.Join('\n', up.Take(MaxUrls));
        Deleted = string.Join('\n', gone.Take(MaxUrls));
        if (!string.IsNullOrWhiteSpace(reason) && !Reason.Contains(reason, StringComparison.Ordinal))
            Reason = Cut(Reason.Length == 0 ? reason : Reason + "; " + reason, ReasonMaxLength)!;
        return true;
    }

    /// <summary>The engine took it.</summary>
    public void Sent(int? status, string? answer, DateTimeOffset now)
    {
        Attempts++;
        AttemptedAt = now;
        HttpStatus = status;
        Answer = Cut(answer, AnswerMaxLength);
        State = NotifyStates.Sent;
    }

    /// <summary>It failed: tried again later when <paramref name="retry"/> and attempts are left, else given up.</summary>
    public void Failure(int? status, string? answer, bool retry, DateTimeOffset now)
    {
        Attempts++;
        AttemptedAt = now;
        HttpStatus = status;
        Answer = Cut(answer, AnswerMaxLength);
        if (retry && Attempts < MaxAttempts)
        {
            State = NotifyStates.Pending;
            DueAt = now + Backoff(Attempts);
        }
        else State = NotifyStates.Failed;
    }

    public void Skip(string why, DateTimeOffset now)
    {
        State = NotifyStates.Skipped;
        AttemptedAt = now;
        Answer = Cut(why, AnswerMaxLength);
    }

    /// <summary>"Send now": waiting again and due at once; a failed or skipped one starts its attempts over.</summary>
    public void SendNow(DateTimeOffset now)
    {
        if (State == NotifyStates.Sent) return;
        State = NotifyStates.Pending;
        Attempts = 0;
        DueAt = now;
    }

    /// <summary>How long to wait after the <paramref name="attempt"/>th failure: 1, 5, 15, 60 minutes.</summary>
    public static TimeSpan Backoff(int attempt) => attempt switch
    {
        <= 1 => TimeSpan.FromMinutes(1),
        2 => TimeSpan.FromMinutes(5),
        3 => TimeSpan.FromMinutes(15),
        _ => TimeSpan.FromMinutes(60)
    };

    private static string? Cut(string? text, int max) => text is null ? null : text.Length <= max ? text : text[..max];

    private static IReadOnlyList<string> Lines(string text) =>
        text.Length == 0 ? [] : [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries)];
}

/// <summary>The tenant's notifications.</summary>
public sealed class NotifySettingsSpec : SingleResultSpecification<NotifySettings>
{
    public NotifySettingsSpec() { }
}

/// <summary>A page of the log, newest first; optionally one state.</summary>
public sealed class NotifyLogSpec : Specification<NotifyBatch>
{
    public NotifyLogSpec(string? state = null, int? skip = null, int? take = null)
    {
        if (!string.IsNullOrWhiteSpace(state)) Query.Where(b => b.State == state);
        Query.OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id);
        if (skip is { } s) Query.Skip(s);
        if (take is { } t) Query.Take(t);
    }
}

/// <summary>The waiting notification of an engine that can still take more addresses.</summary>
public sealed class WaitingBatchSpec : SingleResultSpecification<NotifyBatch>
{
    public WaitingBatchSpec(string engine) => Query.Where(b => b.Engine == engine && b.State == NotifyStates.Pending && b.Attempts == 0)
        .OrderBy(b => b.Id);
}

/// <summary>The waiting notifications whose time has come.</summary>
public sealed class DueBatchesSpec : Specification<NotifyBatch>
{
    public DueBatchesSpec(DateTimeOffset now, int take) => Query.Where(b => b.State == NotifyStates.Pending && b.DueAt <= now)
        .OrderBy(b => b.DueAt).Take(take);
}
