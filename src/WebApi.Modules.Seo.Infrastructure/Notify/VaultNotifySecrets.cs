using System.Security.Cryptography;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Notify;

/// <summary>
/// The notification secrets in the platform's secret vault (<see cref="ISecretVault"/>): by default the value is protected
/// with the host's Data Protection key ring and the reference holds it; a deployment can register a real vault. The scope
/// is the purpose, the tenant and the subject, so a reference copied to another tenant reads nothing.
/// </summary>
public sealed class VaultNotifySecrets(ISecretVault vault) : INotifySecrets
{
    public const string Purpose = "soft.square.net.Seo.NotifySecrets.v1";

    private static SecretScope Scope(string tenantId, string subject) => new(Purpose, tenantId, subject);

    public Task<string> StoreAsync(string tenantId, string subject, string secret, CancellationToken ct) =>
        vault.StoreAsync(Scope(tenantId, subject), secret, ct);

    public async Task<string?> RevealAsync(string tenantId, string subject, string reference, CancellationToken ct)
    {
        try { return await vault.RevealAsync(Scope(tenantId, subject), reference, ct); }
        catch (CryptographicException) { return null; } // the key ring was lost: the tenant saves the key again
    }

    public Task DeleteAsync(string tenantId, string subject, string reference, CancellationToken ct) =>
        vault.DeleteAsync(Scope(tenantId, subject), reference, ct);
}
