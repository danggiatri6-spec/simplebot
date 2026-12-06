using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace CloudSLBot.Core.Accounts;

/// <summary>Assigns each account to exactly one stable shard across runtime instances.</summary>
public static class AccountShard
{
    public static int GetIndex(string accountId, int shardCount)
    {
        if (string.IsNullOrWhiteSpace(accountId))
            throw new ArgumentException("Account ID is required.", nameof(accountId));
        if (shardCount < 1)
            throw new ArgumentOutOfRangeException(nameof(shardCount), "Shard count must be at least one.");

        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(accountId.Trim().ToLowerInvariant()));
        var value = BinaryPrimitives.ReadUInt32LittleEndian(digest);
        return (int)(value % (uint)shardCount);
    }
}
