using soft.square.net.WebApi.Modules.Seo.Core;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Modules.Seo.Core.Suggestions;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

/// <summary>A source's state in an answer: whether it answered, how many it suggested, or why not.</summary>
public sealed record SuggestionSourceDto(string Module, string Key, bool Answered, int Count, string? Problem);

/// <summary>A dismissal on the post: its key (a concept id or <c>name:…</c>), who and when.</summary>
public sealed record DismissedDto(string Key, string? ConceptId, string? Name, string By, DateTimeOffset At);

/// <summary>
/// The answer of <c>GET /suggestions/{postId}</c> (design.md, "Keyword suggestions"): the merged suggestions for one
/// language of a post's version, the Keyword values of its kind they go in, the dismissals, and each source's state.
/// </summary>
/// <param name="Values">The post kind's Keyword values and the fit each takes, so a suggestion can be added to the right one.</param>
public sealed record PostSuggestionsDto(
    string PostId,
    int Version,
    string Culture,
    DateTimeOffset ComputedAt,
    IReadOnlyList<SuggestionDto> Suggestions,
    IReadOnlyList<ConceptValue> Values,
    IReadOnlyList<DismissedDto> Dismissed,
    IReadOnlyList<SuggestionSourceDto> Sources);

/// <summary>
/// The keyword suggestions of a post (design.md, "Keyword suggestions"). It reads the post's text as the caller (so only
/// someone who may read the post gets them), asks the sources, keeps their answers per post version, language and the
/// language of the reasons (<see cref="StoredSuggestions"/>), and merges them on every read with the post's concepts and
/// the dismissals. The sources are the platform's <see cref="IKeywordSuggesters"/> (every module's declared providers:
/// this module's <c>seo.text</c>, <c>seo.together</c>, <c>seo.section</c>, and Module.Ai's in wave 8b); a host without
/// it asks this module's own sources in process.
/// </summary>
public sealed class KeywordSuggestionService(PostChecker checker, SuggestionInputs inputs, ISuggestionStore store, IEnumerable<IKeywordSuggester> own,
    IServiceProvider services, IAccessScopes access, TimeProvider clock, ILogger<KeywordSuggestionService> log)
{
    public const string OwnModule = "seo";

    /// <summary>The most suggestions asked of each source.</summary>
    public const int TakePerSource = 20;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The suggestions for one language of a post (null: its original language): the kept answers when they are for the
    /// post's current version, else the cheap sources asked again. With <paramref name="onRequest"/> (the editor's
    /// "Suggest with AI") every source is asked, those that run only on request too, and their answers are kept for
    /// this version.
    /// </summary>
    public async Task<Result<PostSuggestionsDto>> SuggestAsync(string postId, string? culture, bool onRequest, CancellationToken ct)
    {
        var read = await checker.ReadTextAsync(postId, culture, ct);
        if (!read.IsSuccess) return read.Map(_ => default(PostSuggestionsDto)!);
        var text = read.Value;
        var id = int.Parse(text.PostId, NumberStyles.None, CultureInfo.InvariantCulture);
        if (onRequest && !await MayEditAsync(postId, ct))
            return Result<PostSuggestionsDto>.Forbidden(Texts.T("Asking for more suggestions needs the right to edit the post."));
        inputs.Keep(text);

        var language = SuggestionWords.Language;
        var stored = await store.StoredAsync(id, text.Culture, language, ct);
        var dismissed = await store.DismissedAsync(id, ct);
        IReadOnlyList<SourceAnswer> answers;
        if (!onRequest && stored is not null && stored.Version == text.Version)
        {
            answers = Read(stored.Answers);
        }
        else
        {
            var request = new KeywordSuggestionRequest(text.PostId, text.Version, text.Culture)
            {
                OnRequest = onRequest,
                Chosen = [.. text.Named.Keys.Take(KeywordSuggestionRequest.MaxConcepts)],
                Dismissed = [.. dismissed.Select(d => d.Key).Where(k => !k.StartsWith(DismissedSuggestion.NamePrefix, StringComparison.Ordinal)).Take(KeywordSuggestionRequest.MaxConcepts)],
                Take = TakePerSource
            };
            answers = await AskAsync(request, ct);
            if (stored is null)
            {
                stored = new StoredSuggestions(id, text.Culture, language);
                store.Add(stored);
            }
            stored.Replace(text.Version, JsonSerializer.Serialize(answers, Json), clock.GetUtcNow());
            await store.SaveAsync(ct);
        }
        return Answer(text, stored!.ComputedAt, answers, dismissed);
    }

    /// <summary>Dismisses a concept (by id) or a new name on a post; dismissing twice is the same as once.</summary>
    public async Task<Result<DismissedDto>> DismissAsync(string postId, string? conceptId, string? name, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<DismissedDto>.Unauthorized(Texts.T("Sign in first."));
        if (KeyOf(conceptId, name) is not { } key)
            return Result<DismissedDto>.Invalid(new ValidationError("conceptId", Texts.T("Name the concept (its id) or the new name (at most {0} characters) to dismiss.", DismissedSuggestion.KeyMaxLength - 5)));
        var editable = await EditableAsync(postId, ct);
        if (!editable.IsSuccess) return editable.Map(_ => default(DismissedDto)!);
        var id = editable.Value;

        var existing = (await store.DismissedAsync(id, ct)).FirstOrDefault(d => d.Key == key);
        if (existing is null)
        {
            existing = new DismissedSuggestion(id, key, me, clock.GetUtcNow());
            store.Add(existing);
            await store.SaveAsync(ct);
        }
        return DtoOf(existing);
    }

    /// <summary>Undoes a dismissal: the suggestion may come back.</summary>
    public async Task<Result> RestoreAsync(string postId, string? conceptId, string? name, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result.Unauthorized(Texts.T("Sign in first."));
        if (KeyOf(conceptId, name) is not { } key)
            return Result.Invalid(new ValidationError("conceptId", Texts.T("Name the concept (its id) or the new name to suggest again.")));
        var editable = await EditableAsync(postId, ct);
        if (!editable.IsSuccess) return Plain(editable);
        var id = editable.Value;
        if ((await store.DismissedAsync(id, ct)).FirstOrDefault(d => d.Key == key) is not { } existing)
            return Result.NotFound(Texts.T("That suggestion is not dismissed on this post."));
        store.Remove(existing);
        await store.SaveAsync(ct);
        return Result.Success();
    }

    private async Task<IReadOnlyList<SourceAnswer>> AskAsync(KeywordSuggestionRequest request, CancellationToken ct)
    {
        if (services.GetService<IKeywordSuggesters>() is { } host)
            return [.. (await host.SuggestAsync(request, ct)).Select(a => new SourceAnswer(a.Module, a.Key, a.Result, a.Problem))];

        // A host without the platform's provider contracts (tests, an older host): this module's own sources, in process.
        var answers = new List<SourceAnswer>();
        foreach (var source in own)
        {
            if (source.OnRequestOnly && !request.OnRequest) continue;
            try
            {
                var found = await source.SuggestAsync(request, ct);
                answers.Add(new SourceAnswer(OwnModule, source.Key, [.. found.Where(s => s is not null && s.IsValid()).Take(request.Take)]));
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogWarning(e, "Keyword source {Source} failed for post {Post}", source.Key, request.PostId);
                answers.Add(new SourceAnswer(OwnModule, source.Key, null, e.Message));
            }
        }
        return answers;
    }

    private static PostSuggestionsDto Answer(PostText text, DateTimeOffset at, IReadOnlyList<SourceAnswer> answers, IReadOnlyList<DismissedSuggestion> dismissed)
    {
        var chosen = text.Named.Keys.ToHashSet(StringComparer.Ordinal);
        var away = dismissed.Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
        var merged = SuggestionMerger.Merge(answers, chosen, away, fits => text.ValueFor(fits)?.Key);
        return new PostSuggestionsDto(text.PostId, text.Version, text.Culture, at, merged, text.Values, [.. dismissed.Select(DtoOf)],
            [.. answers.Select(a => new SuggestionSourceDto(a.Module, a.Key, a.Answered, a.Suggestions?.Count ?? 0, a.Problem))]);
    }

    private static IReadOnlyList<SourceAnswer> Read(string json)
    {
        try { return JsonSerializer.Deserialize<List<SourceAnswer>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static DismissedDto DtoOf(DismissedSuggestion d) => d.Key.StartsWith(DismissedSuggestion.NamePrefix, StringComparison.Ordinal)
        ? new DismissedDto(d.Key, null, d.Key[DismissedSuggestion.NamePrefix.Length..], d.DismissedBy, d.DismissedAt)
        : new DismissedDto(d.Key, d.Key, null, d.DismissedBy, d.DismissedAt);

    /// <summary>A concept's id, or a new name's key; null when neither is given or it is too long.</summary>
    public static string? KeyOf(string? conceptId, string? name)
    {
        if (!string.IsNullOrWhiteSpace(conceptId))
        {
            var id = conceptId.Trim();
            return id.Length <= IndexedConceptIdMax && !id.Any(char.IsControl) ? id : null;
        }
        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl)) return null;
        var key = DismissedSuggestion.KeyOfName(name);
        return key.Length <= DismissedSuggestion.KeyMaxLength ? key : null;
    }

    private const int IndexedConceptIdMax = Core.LinkGraph.IndexedConcept.ConceptIdMaxLength;

    private async Task<bool> MayEditAsync(string postId, CancellationToken ct) =>
        (await checker.ReadPostAsync(postId, ct)) is { IsSuccess: true } read && read.Value.CallerMayEdit;

    /// <summary>The post's id when the caller may edit it; else the problem (404 when they may not read it, 403 when only read).</summary>
    private async Task<Result<int>> EditableAsync(string postId, CancellationToken ct)
    {
        var read = await checker.ReadPostAsync(postId, ct);
        if (!read.IsSuccess) return read.Map(p => p.Id);
        if (!read.Value.CallerMayEdit) return Result<int>.Forbidden(Texts.T("Dismissing a suggestion needs the right to edit the post."));
        return read.Value.Id;
    }

    private static Result Plain(Result<int> failure) => failure.Status switch
    {
        ResultStatus.Forbidden => Result.Forbidden([.. failure.Errors]),
        ResultStatus.NotFound => Result.NotFound([.. failure.Errors]),
        ResultStatus.Unauthorized => Result.Unauthorized([.. failure.Errors]),
        ResultStatus.Invalid => Result.Invalid([.. failure.ValidationErrors]),
        ResultStatus.Unavailable => Result.Unavailable([.. failure.Errors]),
        _ => Result.Error(new ErrorList([.. failure.Errors]))
    };
}

/// <summary><c>GET /suggestions/{postId}?culture=</c>: the stored keyword suggestions (cheap sources), merged.</summary>
public sealed record GetSuggestionsQuery(string PostId, string? Culture) : IQuery<Result<PostSuggestionsDto>>;

/// <summary><c>POST /suggestions/{postId}/ai?culture=</c>: ask every source, those that run only on request (AI) too.</summary>
public sealed record AskSuggestionsCommand(string PostId, string? Culture) : ICommand<Result<PostSuggestionsDto>>;

/// <summary><c>POST /suggestions/{postId}/dismiss</c>: dismiss a concept or a new name on the post.</summary>
public sealed record DismissSuggestionCommand(string PostId, string? ConceptId, string? Name) : ICommand<Result<DismissedDto>>;

/// <summary><c>DELETE /suggestions/{postId}/dismiss?conceptId=&amp;name=</c>: suggest it again.</summary>
public sealed record RestoreSuggestionCommand(string PostId, string? ConceptId, string? Name) : ICommand<Result>;

public sealed class SuggestionHandlers(KeywordSuggestionService suggestions) :
    IQueryHandler<GetSuggestionsQuery, Result<PostSuggestionsDto>>,
    ICommandHandler<AskSuggestionsCommand, Result<PostSuggestionsDto>>,
    ICommandHandler<DismissSuggestionCommand, Result<DismissedDto>>,
    ICommandHandler<RestoreSuggestionCommand, Result>
{
    public async ValueTask<Result<PostSuggestionsDto>> Handle(GetSuggestionsQuery query, CancellationToken ct) =>
        await suggestions.SuggestAsync(query.PostId, query.Culture, false, ct);

    public async ValueTask<Result<PostSuggestionsDto>> Handle(AskSuggestionsCommand command, CancellationToken ct) =>
        await suggestions.SuggestAsync(command.PostId, command.Culture, true, ct);

    public async ValueTask<Result<DismissedDto>> Handle(DismissSuggestionCommand command, CancellationToken ct) =>
        await suggestions.DismissAsync(command.PostId, command.ConceptId, command.Name, ct);

    public async ValueTask<Result> Handle(RestoreSuggestionCommand command, CancellationToken ct) =>
        await suggestions.RestoreAsync(command.PostId, command.ConceptId, command.Name, ct);
}
