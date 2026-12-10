using FluentValidation;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using MM.Common.Core.Types;
using MM.Common.Models.Auth;
using MM.Common.Models.Job;
using MM.Common.Models.Profile;
using MM.Common.Models.Profile.Core;

namespace MM.API.Functions.Auth;

public class PrincipalFunction(CosmosMainRepository repo, CosmosColdRepository repoCold, CosmosSafetyRepository repoSafety, StorageHelper storageHelper,
    CosmosProfileOffRepository repoOff, CosmosProfileOnRepository repoOn, CosmosJobRepository repoJob, IHttpClientFactory factory)
{
    //[Function("TransferColdData")]
    //public async Task TransferColdData(
    //   [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/transfer-cold-data")] HttpRequestData req, CancellationToken cancellationToken)
    //{
    //    var logins = await repo.Query<AuthLoginOld>(MainType.Login, predicate: null, transform: null, cancellationToken);

    //    foreach (var doc in logins)
    //    {
    //        var id = doc.Identity.RawId!;
    //        var authLogin = new AuthLogin(id)
    //        {
    //            UserId = doc.UserId,
    //            Notified = doc.Notified,
    //            Accesses = doc.Accesses,
    //        };

    //        await repoCold.CreateItemAsync(authLogin);
    //    }

    //    var principals = await repo.Query<AuthPrincipal>(MainType.Principal, predicate: null, transform: null, cancellationToken);

    //    foreach (var doc in principals)
    //    {
    //        var id = doc.Identity.RawId!;
    //        var authEvent = new AuthEvent(id)
    //        {
    //            Events = doc.Events,
    //        };

    //        await repoCold.CreateItemAsync(authEvent);
    //    }
    //}

    //[Function("DeleteOldData")]
    //public async Task DeleteOldData(
    //   [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/delete-old-data")] HttpRequestData req, CancellationToken cancellationToken)
    //{
    //    var logins = await repo.Query<AuthLoginOld>(MainType.Login, predicate: null, transform: null, cancellationToken);

    //    foreach (var doc in logins)
    //    {
    //        var id = doc.Identity.RawId!;

    //        await repo.DeleteItemAsync<AuthLoginOld>(new MainIdentity(MainType.Login, id));
    //    }

    //    var principals = await repo.Query<AuthPrincipal>(MainType.Principal, predicate: null, transform: null, cancellationToken);

    //    foreach (var doc in principals)
    //    {
    //        await repo.UpsertItemAsync(doc);
    //    }
    //}

    [Function("PrincipalGet")]
    public async Task<HttpResponseData?> PrincipalGet(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "principal/get")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var model = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken);

        return await req.CreateResponse(model, TtlCache.OneHour, CacheMode.Private, cancellationToken);
    }

    [Function("PrincipalAdd")]
    public async Task<AuthPrincipal?> PrincipalAdd(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/add")] HttpRequestData req, CancellationToken cancellationToken)
    {
        //note: its called once per user (first access)

        var userId = await req.GetUserIdAsync();
        var email = await req.GetUserEmailAsync();
        var displayName = await req.GetDisplayNameAsync();
        var body = await req.GetBody<AuthPrincipal>(cancellationToken);

        await req.ValidateUser(body.UserId, cancellationToken);

        var job7 = new GoPublicModel(userId, DateTimeOffset.UtcNow.AddDays(7))
        {
            Email = email,
        };

        await repoJob.UpsertItemAsync(job7);

        var job30 = new GoPublicModel(userId, DateTimeOffset.UtcNow.AddDays(30))
        {
            Email = email,
        };

        await repoJob.UpsertItemAsync(job30);

        var zepto = new ZeptoMailClient(factory, ApiStartup.Configurations.ZeptoMail!.ApiKey!);
        if (email.NotEmpty()) _ = zepto.SendWelcomeTemplate(userId, email, displayName, cancellationToken);

        var principal = new AuthPrincipal(userId);

        principal = await repo.CreateItemAsync(principal);

        var platform = req.GetQueryParameter("platform", required: false);
        var country = req.GetQueryParameter("country", required: false);
        var ip = req.GetUserIP(includePort: false) ?? throw new InvestigationException("Failed to retrieve IP");

        await LoginService.AddLogin(repoCold, userId, platform, country, ip, cancellationToken);
        await EventService.AddEvent(repoCold, userId, "User Registration", "Terms of use accepted", ip, cancellationToken);

        return principal;
    }

    [Function("PrincipalPublicMode")]
    public async Task<AuthPrincipal?> PrincipalPublicMode(
     [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/public")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var profile = await repoOff.ReadItemAsync<ProfileModel>(new ProfileIdentity(userId), cancellationToken) ?? throw new NotificationException("profile not found");
        var ProfileValidator = new ProfileValidation();
        var ProfileValid = (await ProfileValidator.ValidateAsync(profile, options => options.IncludeAllRuleSets(), cancellationToken)).IsValid;

        var filter = await repo.ReadItemAsync<FilterModel>(new MainIdentity(MainType.Filter, userId), cancellationToken) ?? throw new NotificationException("filter not found");
        var FilterValidator = new FilterValidation();
        var FilterValid = filter != null && (await FilterValidator.ValidateAsync(filter, cancellationToken)).IsValid;

        var setting = await repo.ReadItemAsync<SettingModel>(new MainIdentity(MainType.Setting, userId), cancellationToken) ?? throw new NotificationException("setting not found");
        var SettingValid = setting != null;

        var PhotoValidator = new PhotoValidation();
        var GalleryValid = profile.Gallery != null && (await PhotoValidator.ValidateAsync(profile.Gallery, cancellationToken)).IsValid;

        var validation = await repo.ReadItemAsync<ValidationModel>(new MainIdentity(MainType.Validation, userId), cancellationToken) ?? throw new NotificationException("validation not found");
        var ValidationsValid = validation != null && validation.Gallery;

        if (!ProfileValid || !FilterValid || !SettingValid || !GalleryValid || !ValidationsValid)
        {
            throw new NotificationException("Please complete all steps before making your profile public.");
        }

        await repoOn.UpsertItemAsync(profile);
        await repoOff.DeleteItemAsync<ProfileModel>(new ProfileIdentity(profile.Id));

        var principal = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("AuthPrincipal is null");
        principal.PublicProfile = true;

        return await repo.UpsertItemAsync(principal);
    }

    [Function("PrincipalPrivateMode")]
    public async Task<AuthPrincipal?> PrincipalPrivateMode(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/private")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var profile = await repoOn.ReadItemAsync<ProfileModel>(new ProfileIdentity(userId), cancellationToken) ?? throw new NotificationException("profile not found");
        await repoOff.UpsertItemAsync(profile);
        await repoOn.DeleteItemAsync<ProfileModel>(new ProfileIdentity(userId));

        var principal = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("AuthPrincipal is null");
        principal.PublicProfile = false;

        return await repo.UpsertItemAsync(principal);
    }
}
