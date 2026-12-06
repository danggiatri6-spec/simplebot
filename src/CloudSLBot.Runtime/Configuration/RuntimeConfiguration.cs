using System.Text.Json;

namespace CloudSLBot.Runtime.Configuration;

public sealed record RuntimeConfiguration(IReadOnlyList<AccountConfiguration> Accounts)
{
    public IReadOnlyList<string> GetMissingPasswordEnvironmentVariables(
        Func<string, string?>? getEnvironmentVariable = null)
    {
        getEnvironmentVariable ??= Environment.GetEnvironmentVariable;
        return Accounts
            .Select(account => account.PasswordEnvironmentVariable)
            .Distinct(StringComparer.Ordinal)
            .Where(name => string.IsNullOrWhiteSpace(getEnvironmentVariable(name)))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    public static async Task<RuntimeConfiguration> LoadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var configuration = await JsonSerializer.DeserializeAsync<RuntimeConfiguration>(
            stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true },
            cancellationToken).ConfigureAwait(false);

        if (configuration is null || configuration.Accounts.Count == 0)
        {
            throw new InvalidDataException("Configuration must contain at least one account.");
        }

        var duplicateIds = configuration.Accounts
            .GroupBy(account => account.AccountId, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();

        if (duplicateIds.Length > 0)
        {
            throw new InvalidDataException("Account IDs must be unique.");
        }

        foreach (var account in configuration.Accounts)
        {
            if (string.IsNullOrWhiteSpace(account.AccountId)
                || string.IsNullOrWhiteSpace(account.FirstName)
                || string.IsNullOrWhiteSpace(account.LastName)
                || string.IsNullOrWhiteSpace(account.PasswordEnvironmentVariable))
            {
                throw new InvalidDataException("Each account requires an ID, first name, last name, and password environment-variable name.");
            }

            if (account.AllowedHostAvatarIds.Any(id => !Guid.TryParse(id, out var parsed) || parsed == Guid.Empty))
            {
                throw new InvalidDataException($"Account '{account.AccountId}' contains an invalid host Avatar UUID.");
            }
        }

        return configuration;
    }
}

public sealed record AccountConfiguration(
    string AccountId,
    string FirstName,
    string LastName,
    string PasswordEnvironmentVariable,
    IReadOnlyList<string> AllowedHostAvatarIds,
    bool EnableInstantMessageNotifications = false);
