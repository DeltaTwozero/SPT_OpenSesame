using OpenSesame.Server.Services;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;

namespace OpenSesame.Server.OnLoad;

[Injectable(TypePriority = OnLoadOrder.Preload)]
public class LoadConfig(ConfigService configService) : IOnLoad
{
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        await configService.LoadAsync(cancellationToken);
    }
}
