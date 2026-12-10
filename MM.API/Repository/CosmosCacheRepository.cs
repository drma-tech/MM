using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging;
using MM.API.Repository.Core;

namespace MM.API.Repository;

/// <summary>
/// low write / high read (by ID)
/// 
/// includedPaths": [],
/// </summary>
/// <param name="client"></param>
/// <param name="logger"></param>
public class CosmosCacheRepository(CosmosClient client, ILogger<CosmosCacheRepository> logger)
     : BaseRepository<CosmosCacheRepository, CacheDocument, CacheIdentity>(client, logger, "cache")
{
}
