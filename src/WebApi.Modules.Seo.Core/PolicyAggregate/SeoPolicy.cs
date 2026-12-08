namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>
/// A tenant's SEO policy: the current version, and every version saved before it (<see cref="PolicyVersion"/>, never
/// changed once written), so a check can name the version it used and the history says who changed what and when.
/// One per tenant: version 1 is the starter policy, saved by <see cref="StarterActor"/> when the module is activated
/// for the tenant.
/// <para>The aggregate is saved with its newest version only (the history is not loaded to add to it); its
/// <see cref="Version"/> is a concurrency token, so two saves based on the same version cannot both win.</para>
/// </summary>
public sealed class SeoPolicy : AggregateRoot<int>, ITenantOwned
{
    public const int CommentMaxLength = 500;

    /// <summary>Who saved the starter policy when the module was activated for the tenant: the module, not a person.</summary>
    public const string StarterActor = "seo:starter";

    private readonly List<PolicyVersion> _versions = [];

    private SeoPolicy() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the policy is saved.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The current version's number: 1 for the first save, one more for each save after it.</summary>
    public int Version { get; private set; }

    /// <summary>The current version's policy, as JSON (<see cref="PolicyJson"/>).</summary>
    public string Document { get; private set; } = "";

    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The versions added since the policy was loaded (the stored history is read with a query, not loaded here).</summary>
    public IReadOnlyCollection<PolicyVersion> Versions => _versions.AsReadOnly();

    /// <summary>The first save of a tenant's policy: version 1.</summary>
    public static SeoPolicy Create(PolicyDocument policy, Func<string, RuleDefinition?> findRule, string savedBy, DateTimeOffset now, string? comment)
    {
        var created = new SeoPolicy();
        created.Save(0, policy, findRule, savedBy, now, comment);
        return created;
    }

    /// <summary>
    /// Saves <paramref name="policy"/> as the next version. <paramref name="basedOn"/> is the version the editor read;
    /// when another save came first, the editor's change would undo it, so it is refused.
    /// </summary>
    public PolicyVersion Save(int basedOn, PolicyDocument policy, Func<string, RuleDefinition?> findRule, string savedBy, DateTimeOffset now,
        string? comment)
    {
        if (string.IsNullOrWhiteSpace(savedBy)) throw new DomainException(Texts.T("A policy version needs who saved it."));
        if (basedOn != Version)
            throw new DomainException(Texts.T("The policy changed since you opened it (you had version {0}, it is now {1}). Reload it and make your change again.", basedOn, Version));
        var (normalized, problems) = PolicyValidation.Normalize(policy, findRule);
        if (problems.Count > 0) throw new DomainException(string.Join(" ", problems));
        var note = PolicyText.Text(comment);
        if (note is { Length: > CommentMaxLength }) throw new DomainException(Texts.T("The comment is at most {0} characters.", CommentMaxLength));

        Version++;
        Document = PolicyJson.Write(normalized);
        UpdatedBy = savedBy;
        UpdatedAt = now;
        var version = new PolicyVersion(Version, Document, savedBy, now, note);
        _versions.Add(version);
        return version;
    }

    public PolicyDocument Read() => PolicyJson.Read(Document);
}

/// <summary>One saved version of a tenant's policy. Written once, never changed.</summary>
public sealed class PolicyVersion : EntityBase<int>, ITenantOwned
{
    private PolicyVersion() { } // EF Core

    internal PolicyVersion(int number, string document, string savedBy, DateTimeOffset savedAt, string? comment)
    {
        Number = number;
        Document = document;
        SavedBy = savedBy;
        SavedAt = savedAt;
        Comment = comment;
    }

    public string TenantId { get; set; } = "";
    public int PolicyId { get; private set; }

    /// <summary>The version number a check names.</summary>
    public int Number { get; private set; }

    public string Document { get; private set; } = "";
    public string SavedBy { get; private set; } = "";
    public DateTimeOffset SavedAt { get; private set; }

    /// <summary>What the editor said about the change, if anything.</summary>
    public string? Comment { get; private set; }

    public PolicyDocument Read() => PolicyJson.Read(Document);
}
