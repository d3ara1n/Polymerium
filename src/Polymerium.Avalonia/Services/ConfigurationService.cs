using System;
using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TridentCore.Abstractions;

namespace Polymerium.Avalonia.Services;

public sealed class ConfigurationService : IDisposable
{
    private readonly string _filePath = PathDef.Default.FileOfConfiguration();
    private readonly bool _isReadOnly;

    #region Injected

    private readonly ILogger _logger;

    #endregion

    private readonly JsonSerializerOptions _serializerOptions = new(JsonSerializerDefaults.General)
    {
        WriteIndented = true
    };

    public ConfigurationService(ILogger<ConfigurationService> logger, MigrationService migrationService)
    {
        _logger = logger;

        Configuration? read = null;
        try
        {
            read = migrationService.DeserializeConfiguration(File.ReadAllText(_filePath), _serializerOptions);
        }
        catch (FileNotFoundException)
        {
        }
        catch (DirectoryNotFoundException)
        {
        }
        catch (Exception ex)
        {
            _isReadOnly = true;
            _logger.LogError(ex, "Failed to read configuration from disk, using default configuration");
        }

        Value = read ?? new Configuration();
    }

    public Configuration Value { get; }

    #region IDisposable Members

    public void Dispose()
    {
        // WARNING: Defaults after a failed load must not overwrite settings this version cannot read.
        if (_isReadOnly)
        {
            return;
        }

        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (dir != null && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(_filePath, JsonSerializer.Serialize(Value, _serializerOptions));
        }
        catch
        {
        }
    }

    #endregion
}
