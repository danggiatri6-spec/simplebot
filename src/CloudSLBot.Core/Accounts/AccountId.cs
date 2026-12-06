namespace CloudSLBot.Core.Accounts;

public readonly record struct AccountId(string Value)
{
    public static AccountId Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Account ID cannot be empty.", nameof(value));

        return new AccountId(value.Trim());
    }
}
