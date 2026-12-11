using LigaCup.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;

namespace LigaCup.Domain.Tests;

public class DatabaseConfigurationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("MySql8")]
    [InlineData("")]
    public void MissingOrUnknownProviderFails(string? value)
    {
        var config = new ConfigurationManager { ["Database:Provider"] = value };
        Assert.Throws<InvalidOperationException>(() => DatabaseConfiguration.GetProvider(config));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Server=localhost;User ID=test")]
    [InlineData("Database=test;User ID=test;Password=marker")]
    [InlineData("Server=localhost;Database=test;User ID=test")]
    [InlineData("Server=localhost;Database=test;User ID=test;Password=marker;Port=marker")]
    [InlineData("Server=one,two;Database=test;User ID=test;Password=marker")]
    [InlineData("Server=mysql.example.test;Database=test;User ID=test;Password=marker;SslMode=Disabled")]
    public void InvalidMySqlSettingsFailWithoutLeakingSuppliedValues(string value)
    {
        var config = new ConfigurationManager { ["ConnectionStrings:LigaCupMySql"] = value };
        var error = Assert.Throws<InvalidOperationException>(() => DatabaseConfiguration.GetMySqlConnectionString(config));
        Assert.DoesNotContain("marker", error.ToString());
    }

    [Fact]
    public void WrongEnvironmentDatabaseIsRejectedBeforeConnection()
    {
        var config = new ConfigurationManager
        {
            ["Database:ExpectedName"] = "expected",
            ["ConnectionStrings:LigaCupMySql"] = "Server=127.0.0.1;Database=other;User ID=test;Password=marker"
        };
        Assert.Throws<InvalidOperationException>(() => DatabaseConfiguration.GetMySqlConnectionString(config));
    }
}
