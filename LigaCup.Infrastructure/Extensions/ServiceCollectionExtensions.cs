using LigaCup.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Infrastructure.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddLigaCupPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        if (DatabaseConfiguration.GetProvider(configuration) == DatabaseProvider.MySql)
        {
            var connectionString = DatabaseConfiguration.GetMySqlConnectionString(configuration);
            services.AddDbContext<LigaCupContext, MySqlLigaCupContext>(options => options.UseMySQL(connectionString));
        }
        else
        {
            services.AddDbContext<LigaCupContext>(options => options.UseSqlite(DatabaseConfiguration.GetSqliteConnectionString(configuration)));
        }
        return services;
    }
}
