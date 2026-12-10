using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Caching.Distributed;
using MM.Common.Core.Types;
using MM.Common.Models.Auth;
using MM.Common.Models.Dashboard;
using MM.Common.Models.Profile;
using System.Text.Json;

namespace MM.API.Functions.Anonymous;

public class CacheFunction(CosmosCacheRepository cacheRepo, CosmosMainRepository repo, CosmosProfileOffRepository repoOff, CosmosProfileOnRepository repoOn, CosmosColdRepository repoCold, IDistributedCache cache)
{
    [Function("Dashboard")]
    public async Task<HttpResponseData?> Dashboard(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/cache/sum-users")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var cacheKey = "dashboard";

        var doc = await KeyedAsyncLock.GetOrCreateAsync(
        cacheKey,
        async cancellationToken => await cache.Get<SumUsersCache>(cacheKey, cancellationToken),
        async cancellationToken => await cacheRepo.ReadItemAsync<SumUsersCache>(new CacheIdentity(cacheKey), cancellationToken),
        async cancellationToken =>
        {
            var obj = new SumUsers();

            var offProfiles = await repoOff.Query<ProfileModel>(predicate: null, transform: null, cancellationToken);
            var onProfiles = await repoOn.Query<ProfileModel>(predicate: null, transform: null, cancellationToken);
            var profiles = offProfiles.Union(onProfiles);
            var oneWeekAgo = DateTime.UtcNow.AddDays(-7);

            var principals = await repo.Query<AuthPrincipal>(MainType.Principal, predicate: null, transform: null, cancellationToken);

            obj.Countries = profiles.Select(s => s.Country).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            obj.Cities = profiles.Select(s => s.Location).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            obj.TotalUsers = principals.Count;
            obj.RecentlyJoined = principals.Count(w => w.DateTimeCreated > oneWeekAgo);

            obj.Regions = [.. profiles
                    .GroupBy(g => g.Country, StringComparer.OrdinalIgnoreCase)
                    .Select(s => new SumUsersRegion
                    {
                        Name = s.Key,
                        //Cities = s.Select(s => s.City!).Distinct().ToList()
                    })];

            return await cacheRepo.CreateItemAsync(new SumUsersCache(cacheKey, obj));
        },
        async (value, cancellationToken) => await SaveCache(value, cacheKey, TtlCache.HalfDay, cancellationToken),
        cancellationToken);

        return await req.CreateResponse(doc, TtlCache.HalfDay, CacheMode.Public, cancellationToken);
    }

    [Function("LastUsers")]
    public async Task<HttpResponseData?> LastUsers(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/cache/last-users")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var cacheKey = "last-users";

        var doc = await KeyedAsyncLock.GetOrCreateAsync(
        cacheKey,
        async cancellationToken => await cache.Get<LastUsersCache>(cacheKey, cancellationToken),
        async cancellationToken => await cacheRepo.ReadItemAsync<LastUsersCache>(new CacheIdentity(cacheKey), cancellationToken),
        async cancellationToken =>
        {
            var obj = new LastUsers();

            var logins = await repoCold.Query<AuthLogin>(ColdType.Login,
                predicate: null,
                p => p.OrderByDescending(x => x.TimestampCreated).Take(20),
                cancellationToken);

            foreach (var login in logins)
            {
                var loginCountry = login.Accesses.LastOrDefault()?.Country;
                var enumCountry = loginCountry.NotEmpty() ? EnumHelper.ParseToEnum<Common.Enums.Country>(loginCountry) : (Country?)null;

                obj.Items.Add(new LastUsersItem { Created = login.DateTimeCreated ?? DateTime.Now, Country = enumCountry });
            }

            return await cacheRepo.CreateItemAsync(new LastUsersCache(cacheKey, obj));
        },
        async (value, cancellationToken) => await SaveCache(value, cacheKey, TtlCache.HalfDay, cancellationToken),
        cancellationToken);

        return await req.CreateResponse(doc, TtlCache.HalfDay, CacheMode.Public, cancellationToken);
    }

    [Function("LastRegionUsers")]
    public async Task<HttpResponseData?> LastRegionUsers(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/cache/last-region-users/{mode}/{country}")] HttpRequestData req, string mode, string country, CancellationToken cancellationToken)
    {
        mode.ValidateParameter("mode", allowedValues: ["full"]);
        country.ValidateParameter("country", allowedValues: [.. EnumHelper.GetValues<Country>().Select(c => c.ToString())]);

        var cacheKey = $"last-region-users-{mode}-{country.ToLowerInvariant()}";

        var doc = await KeyedAsyncLock.GetOrCreateAsync(
        cacheKey,
        async cancellationToken => await cache.Get<LastRegionUsersCache>(cacheKey, cancellationToken),
        async cancellationToken => await cacheRepo.ReadItemAsync<LastRegionUsersCache>(new CacheIdentity(cacheKey), cancellationToken),
        async cancellationToken =>
        {
            var obj = new LastRegionUsers();

            var logins = await repoCold.Query<AuthLogin>(ColdType.Login,
                p => p.Accesses.Any(x => x.Country == country),
                p => p.OrderByDescending(x => x.TimestampCreated).Take(string.Equals(mode, "compact", StringComparison.OrdinalIgnoreCase) ? 20 : 40),
                cancellationToken);

            foreach (var login in logins)
            {
                if (string.Equals(login.Accesses.LastOrDefault()?.Country, country, StringComparison.OrdinalIgnoreCase))
                {
                    var profile = await repoOff.ReadItemAsync<ProfileModel>(new ProfileIdentity(login.UserId), cancellationToken);

                    profile ??= await repoOn.ReadItemAsync<ProfileModel>(new ProfileIdentity(login.UserId), cancellationToken);

                    if (string.Equals(profile?.NickName, "drma-tech", StringComparison.OrdinalIgnoreCase)) continue;

                    obj.Items.Add(new LastRegionUsersItem { Id = login.UserId, Nickname = profile?.NickName, State = profile?.State });
                }
            }

            return await cacheRepo.CreateItemAsync(new LastRegionUsersCache(cacheKey, obj));
        },
        async (value, cancellationToken) => await SaveCache(value, cacheKey, TtlCache.OneWeek, cancellationToken),
        cancellationToken);

        return await req.CreateResponse(doc, TtlCache.OneWeek, CacheMode.Public, cancellationToken);
    }

    private async Task SaveCache<TData>(CacheDocumentData<TData>? doc, string cacheKey, TtlCache ttl, CancellationToken cancellationToken) where TData : class, new()
    {
        if (doc != null)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(doc);
            await cache.SetAsync(cacheKey, bytes, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds((int)ttl) }, cancellationToken);
        }
    }
}