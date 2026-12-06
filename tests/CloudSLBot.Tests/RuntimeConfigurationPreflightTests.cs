using CloudSLBot.Runtime.Configuration;

namespace CloudSLBot.Tests;

public sealed class RuntimeConfigurationPreflightTests
{
    [Fact]
    public void ReportsMissingOrEmptyPasswordVariablesWithoutExposingValues()
    {
        var configuration = new RuntimeConfiguration(
        [
            new AccountConfiguration("one", "First", "Resident", "BOT_ONE_PASSWORD", [], false),
            new AccountConfiguration("two", "Second", "Resident", "BOT_TWO_PASSWORD", [], false),
            new AccountConfiguration("three", "Third", "Resident", "BOT_ONE_PASSWORD", [], false)
        ]);

        var missing = configuration.GetMissingPasswordEnvironmentVariables(
            name => name == "BOT_ONE_PASSWORD" ? "secret-value" : " ");

        Assert.Equal(["BOT_TWO_PASSWORD"], missing);
    }

    [Fact]
    public void ReturnsNoMissingVariablesWhenAllArePresent()
    {
        var configuration = new RuntimeConfiguration(
        [
            new AccountConfiguration("one", "First", "Resident", "BOT_ONE_PASSWORD", [], false)
        ]);

        Assert.Empty(configuration.GetMissingPasswordEnvironmentVariables(_ => "present"));
    }
}
