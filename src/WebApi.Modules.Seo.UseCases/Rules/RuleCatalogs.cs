namespace soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

/// <summary>
/// The rules that exist in this installation: the built-in page rules now; rules other modules add
/// (<c>[assembly: SeoRule(...)]</c>, design.md) join them when the checks are built (wave 3a).
/// </summary>
public interface IRuleCatalog
{
    IReadOnlyList<RuleDefinition> Rules { get; }

    RuleDefinition? Find(string key);
}

/// <summary>The built-in rules (<see cref="RuleCatalog.BuiltIn"/>).</summary>
public sealed class BuiltInRuleCatalog : IRuleCatalog
{
    public IReadOnlyList<RuleDefinition> Rules => RuleCatalog.BuiltIn;

    public RuleDefinition? Find(string key) => RuleCatalog.Find(key);
}

/// <summary>Every rule that exists, in the order the policy page lists them.</summary>
public sealed record ListRulesQuery : IQuery<Result<IReadOnlyList<RuleDefinition>>>;

public sealed class ListRulesHandler(IRuleCatalog catalog) : IQueryHandler<ListRulesQuery, Result<IReadOnlyList<RuleDefinition>>>
{
    public ValueTask<Result<IReadOnlyList<RuleDefinition>>> Handle(ListRulesQuery query, CancellationToken ct) =>
        ValueTask.FromResult(Result<IReadOnlyList<RuleDefinition>>.Success(catalog.Rules));
}
