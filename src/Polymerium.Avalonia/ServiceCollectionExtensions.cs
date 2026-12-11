using System.IO;
using FreeSql;
using Microsoft.Extensions.DependencyInjection;
using MirrorChyan.Net;
using Polymerium.Avalonia.Adapters;
using Polymerium.Avalonia.Services;
using TridentCore.Abstractions;
using Velopack;
using Velopack.Sources;

namespace Polymerium.Avalonia;

public static class ServiceCollectionExtensions
{
    private const string MIRRORCHYAN_PRODUCT_ID = "Polymerium";

    #region Nested type: $extension

    extension(IServiceCollection services)
    {
        public IServiceCollection AddFreeSql()
        {
            services.AddSingleton<IFreeSql>(sp =>
            {
                var dir = PathDef.Default.PrivateDataDirectory();
                var path = Path.Combine(dir, "persistence.sqlite.db");
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var freeSql = new FreeSqlBuilder()
                             .UseConnectionString(DataType.Sqlite, $"Data Source=\"{path}\";Cache=Private")
                             .UseAutoSyncStructure(true)
                             .Build();
                try
                {
                    sp.GetRequiredService<MigrationService>().EnsureDatabase(freeSql);
                    return freeSql;
                }
                catch
                {
                    freeSql.Dispose();
                    throw;
                }
            });
            return services;
        }

        public IServiceCollection AddVelopackGithubSource()
        {
            services.AddSingleton<IFileDownloader, FactoryFileDownloader>();
            services.AddSingleton<GithubSource>(sp => new("https://github.com/d3ara1n/Polymerium",
                                                         null,
                                                         !string.IsNullOrEmpty(GitVersionInformation
                                                             .PreReleaseLabel),
                                                         sp.GetRequiredService<IFileDownloader>()));
            services.AddSingleton<IUpdateSource, GithubSource>(sp => sp.GetRequiredService<GithubSource>());
            return services;
        }

        public IServiceCollection AddVelopack()
        {
            services.AddSingleton<UpdateSourceSelector>();
            // WARNING: 不能作为 IUpdateSource，避免自引用。
            services.AddSingleton<UpdateManager>(sp => new(sp.GetRequiredService<UpdateSourceSelector>()));
            return services;
        }

        public IServiceCollection AddMirrorChyan()
        {
            services.AddMirrorChyan(MIRRORCHYAN_PRODUCT_ID, Program.Brand, Program.Version);
            return services;
        }
    }

    #endregion
}
