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

    [Fact]
    public void SelectsAccountsByRunnerRoleAndExcludesDisabledAccounts()
    {
        var configuration = new RuntimeConfiguration(
        [
            new AccountConfiguration("a", "A", "Resident", "PASS_A", [], false, "local"),
            new AccountConfiguration("b", "B", "Resident", "PASS_B", [], false, "cloud"),
            new AccountConfiguration("c", "C", "Resident", "PASS_C", [], false, "disabled")
        ]);

        Assert.Equal(["a"], configuration.SelectAccounts("local", 1, 0).Select(x => x.AccountId));
        Assert.Equal(["b"], configuration.SelectAccounts("cloud", 1, 0).Select(x => x.AccountId));
        Assert.Equal(["a", "b"], configuration.SelectAccounts(null, 1, 0).Select(x => x.AccountId));
    }

    [Fact]
    public void ChecksMissingPasswordsOnlyForSelectedRunnerRole()
    {
        var configuration = new RuntimeConfiguration(
        [
            new AccountConfiguration("a", "A", "Resident", "PASS_A", [], false, "local"),
            new AccountConfiguration("b", "B", "Resident", "PASS_B", [], false, "cloud"),
            new AccountConfiguration("c", "C", "Resident", "PASS_C", [], false, "disabled")
        ]);

        var missingForLocal = configuration.GetMissingPasswordEnvironmentVariables(
            name => name == "PASS_A" ? "ok" : null,
            runnerRole: "local");

        Assert.Empty(missingForLocal);

        var missingForCloud = configuration.GetMissingPasswordEnvironmentVariables(
            name => name == "PASS_A" ? "ok" : null,
            runnerRole: "cloud");

        Assert.Equal(["PASS_B"], missingForCloud);
    }
}
