using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Application.Companies;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Companies;

namespace QuickKsef.Application.Ksef;

public sealed record KsefConnectionDto(
    bool Connected,
    DateTimeOffset? ConnectedAt,
    string Environment,
    bool CanCreateTestToken);

/// <param name="Token">A KSeF token generated in the Ministry's app, with the InvoiceWrite permission.</param>
public sealed record ConnectKsefRequest([Required] string Token);

internal static class KsefConnectionErrors
{
    public static Error TokenRefused(string reason) => new(
        "Ksef.TokenRefused",
        "KSeF did not accept the token.",
        ErrorType.Validation,
        new Dictionary<string, string[]> { ["token"] = [$"KSeF did not accept the token: {reason}"] });

    public static Error TestTokenFailed(string reason) => new(
        "Ksef.TestTokenFailed", $"Could not create a KSeF test token: {reason}", ErrorType.Unavailable);

    public static readonly Error TestTokensUnavailable = new(
        "Ksef.TestTokensUnavailable",
        "Test tokens can only be created on the KSeF TEST environment. Generate a token in the Ministry's app.",
        ErrorType.Conflict);
}

internal static class CompanyLoader
{
    public static Task<Company?> ForUserAsync(IApplicationDbContext db, Guid ownerId, CancellationToken cancellationToken) =>
        db.Companies.SingleOrDefaultAsync(c => c.OwnerId == ownerId, cancellationToken);

    public static KsefConnectionDto ToDto(Company company, IKsefClient ksef) =>
        new(company.IsConnectedToKsef, company.KsefConnectedAt, ksef.EnvironmentName, ksef.CanCreateTestTokens);
}

public sealed class GetKsefConnectionHandler(IApplicationDbContext db, ICurrentUser currentUser, IKsefClient ksef)
{
    public async Task<Result<KsefConnectionDto>> HandleAsync(CancellationToken cancellationToken)
    {
        var company = await CompanyLoader.ForUserAsync(db, currentUser.Id, cancellationToken);
        return company is null ? CompanyErrors.NotSetUp : CompanyLoader.ToDto(company, ksef);
    }
}

/// <summary>Saves a KSeF token after checking with KSeF that it works for the company's NIP.</summary>
public sealed class ConnectKsefHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    IKsefClient ksef,
    ISecretProtector protector,
    TimeProvider timeProvider)
{
    public async Task<Result<KsefConnectionDto>> HandleAsync(ConnectKsefRequest request, CancellationToken cancellationToken)
    {
        var company = await CompanyLoader.ForUserAsync(db, currentUser.Id, cancellationToken);
        if (company is null)
        {
            return CompanyErrors.NotSetUp;
        }

        var token = request.Token.Trim();
        try
        {
            await ksef.VerifyCredentialsAsync(new KsefCredentials(company.Nip, token), cancellationToken);
        }
        catch (KsefException exception)
        {
            return KsefConnectionErrors.TokenRefused(exception.Message);
        }

        company.ConnectToKsef(protector.Protect(token), timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return CompanyLoader.ToDto(company, ksef);
    }
}

/// <summary>
/// TEST environment only: the app creates a token itself (self-signed certificate + XAdES),
/// so the whole flow can be tried without a qualified signature.
/// </summary>
public sealed class CreateKsefTestTokenHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    IKsefClient ksef,
    ISecretProtector protector,
    TimeProvider timeProvider)
{
    public async Task<Result<KsefConnectionDto>> HandleAsync(CancellationToken cancellationToken)
    {
        if (!ksef.CanCreateTestTokens)
        {
            return KsefConnectionErrors.TestTokensUnavailable;
        }

        var company = await CompanyLoader.ForUserAsync(db, currentUser.Id, cancellationToken);
        if (company is null)
        {
            return CompanyErrors.NotSetUp;
        }

        string token;
        try
        {
            token = await ksef.CreateTestTokenAsync(company.Nip, cancellationToken);
        }
        catch (KsefException exception)
        {
            return KsefConnectionErrors.TestTokenFailed(exception.Message);
        }

        company.ConnectToKsef(protector.Protect(token), timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return CompanyLoader.ToDto(company, ksef);
    }
}

public sealed class DisconnectKsefHandler(IApplicationDbContext db, ICurrentUser currentUser, IKsefClient ksef)
{
    public async Task<Result<KsefConnectionDto>> HandleAsync(CancellationToken cancellationToken)
    {
        var company = await CompanyLoader.ForUserAsync(db, currentUser.Id, cancellationToken);
        if (company is null)
        {
            return CompanyErrors.NotSetUp;
        }

        company.DisconnectFromKsef();
        await db.SaveChangesAsync(cancellationToken);
        return CompanyLoader.ToDto(company, ksef);
    }
}
