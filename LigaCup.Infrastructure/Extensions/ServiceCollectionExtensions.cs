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
            services.AddDbContext<LigaCupContext, MySqlLigaCupContext>((sp, options) => options.UseMySQL(connectionString).AddInterceptors(sp.GetServices<Microsoft.EntityFrameworkCore.Diagnostics.ISaveChangesInterceptor>()));
        }
        else
        {
            services.AddDbContext<LigaCupContext>((sp, options) => options.UseSqlite(DatabaseConfiguration.GetSqliteConnectionString(configuration)).AddInterceptors(sp.GetServices<Microsoft.EntityFrameworkCore.Diagnostics.ISaveChangesInterceptor>()));
        }
        return services;
    }
}
