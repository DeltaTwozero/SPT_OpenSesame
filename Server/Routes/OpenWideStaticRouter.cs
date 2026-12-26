using OpenWide.Server.Services;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;

namespace OpenWide.Server.Routes;

/// <summary>
/// Gives the client plugin the current config. The client fetches this when it starts and when a raid loads.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.Routers)]
public class OpenWideStaticRouter(JsonUtil jsonUtil, ConfigService configService)
    : StaticRouter(
        jsonUtil,
        [
            new RouteAction<EmptyRequestData>(
                "/openwide/config",
                (url, info, sessionId, output, cancellationToken) => ValueTask.FromResult(jsonUtil.Serialize(configService.Config) ?? "{}")
            ),
        ]
    ) { }
