using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using MM.Common.Core.Types;
using MM.Common.Models.Auth;

namespace MM.API.Functions.Admin;

public class PrincipalFunction(CosmosMainRepository repo, CosmosProfileOffRepository repoOff, CosmosProfileOnRepository repoOn)
{
    //[Function("PrincipalGetAll")]
    //public async Task<HttpResponseData?> PrincipalGetAll(
    //   [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "principal/get-all")] HttpRequestData req, CancellationToken cancellationToken)
    //{
    //    await req.ValidateAdminAsync();

    //    var data = await repo.Query<AuthPrincipal>(MainType.Principal, null, null, cancellationToken);

    //    return await req.CreateResponse(data, TtlCache.OneDay, CacheMode.NoCache, cancellationToken);
    //}

    //[Function("PrincipalPrivateModeUser")]
    //public async Task<AuthPrincipal?> PrincipalPrivateModeUser(
    //    [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/private/{userId}")] HttpRequestData req, string userId, CancellationToken cancellationToken)
    //{
    //    var profile = await repoOn.Get<ProfileModel>(userId, cancellationToken) ?? throw new NotificationException("profile not found");
    //    await repoOff.UpsertItemAsync(profile, cancellationToken);
    //    await repoOn.DeleteItemAsync(profile, cancellationToken);

    //    var principal = await repo.Get<AuthPrincipal>(MainType.Principal, userId, cancellationToken) ?? throw new UnhandledException("AuthPrincipal is null");
    //    principal.PublicProfile = false;

    //    var zepto = new ZeptoMailClient(ApiStartup.Configurations.ZeptoMail!.JobApiKey!);
    //    await zepto.SendGoPublicAgainEmail(principal.Email, userId, cancellationToken);

    //    return await repo.UpsertItemAsync(principal, cancellationToken);
    //}
}