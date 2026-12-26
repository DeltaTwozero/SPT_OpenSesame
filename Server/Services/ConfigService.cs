using System.Reflection;
using OpenSesame.Server.Models;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace OpenSesame.Server.Services;

[Injectable(InjectionType.Singleton)]
public class ConfigService(ModHelper modHelper, JsonUtil jsonUtil, ISptLogger<ConfigService> logger)
{
    private readonly string _configPath = Path.Combine(modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()), "config.json");

    public OpenSesameConfig Config { get; private set; } = new();

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var loaded = await jsonUtil.DeserializeFromFileAsync<OpenSesameConfig>(_configPath, cancellationToken);

        if (loaded is null)
        {
            logger.Warning("[Open Sesame] Could not read config.json, using defaults");
            await SaveAsync(Config);
            return;
        }

        Config = loaded;
    }

    public async Task SaveAsync(OpenSesameConfig config)
    {
        Config = config;
        await File.WriteAllTextAsync(_configPath, jsonUtil.Serialize(config, true));
    }
}
