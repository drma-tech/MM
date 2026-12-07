using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using MM.API.Core.Auth;
using MM.API.Core.Models;
using MM.Common.Core.Types;
using MM.Common.Models.Auth;
using MM.Common.Models.Profile;
using MM.Common.Models.Safety;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static MM.Common.Core.Helper.ImageHelper;

namespace MM.API.Functions.Auth;

public class VerificationFunction(CosmosMainRepository repo, CosmosSafetyRepository repoSafety, StorageHelper storageHelper, IHttpClientFactory factory)
{
    private static readonly JsonSerializerOptions JsonSerializerOptions = new() { PropertyNameCaseInsensitive = true };

    [Function("GetSafetyGalleryPhoto")]
    public async Task<HttpResponseData> GetSafetyGalleryPhoto(
    [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "safety/get-photo-gallery")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var safety = await repoSafety.ReadItemAsync<SafetyModel>(new SafetyIdentity(userId), cancellationToken);

        await using var faceStream = await storageHelper.GetSafetyPhoto(SafetyType.Gallery, safety?.GalleryPhotoId, cancellationToken);

        var response = req.CreateResponse(HttpStatusCode.OK);
        response.Headers.Add("Content-Type", "image/jpeg");
        if (faceStream != null) await faceStream.CopyToAsync(response.Body, cancellationToken);

        return response;
    }

    //[Function("CreateVerificationSession")]
    //public async Task<string> CreateVerificationSession(
    //  [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "didit/create-verification-session")] HttpRequestData req, CancellationToken cancellationToken)
    //{
    //    var userId = await req.GetUserIdAsync();
    //    var ip = req.GetUserIP(includePort: true);
    //    var url = req.GetQueryParameter("url");
    //    var email = req.GetQueryParameter("email", required: false);

    //    var principal = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("principal null");

    //    if (!principal.HasSparks(1))
    //    {
    //        throw new NotificationException("You need at least 1 Spark to verify your identity.");
    //    }

    //    //var safety = await repoSafety.Get<SafetyModel>(userId, cancellationToken);
    //    //using var faceStream = await storageHelper.GetSafetyPhoto(SafetyType.Gallery, safety?.GalleryPhotoId, cancellationToken) ?? throw new NotificationException("validation photo not available");
    //    //var image64 = await faceStream.ConvertFromStreamToBase64Async();

    //    // create session payload
    //    var sessionRequest = new
    //    {
    //        workflow_id = ApiStartup.Configurations.Didit?.WorkflowId,
    //        vendor_data = userId,
    //        callback = url,
    //        contact_details = new { email },
    //        //portrait_image = image64
    //    };

    //    using var client = factory.CreateClient();
    //    client.DefaultRequestHeaders.Add("x-api-key", ApiStartup.Configurations.Didit?.ApiKey);

    //    var response = await client.PostAsJsonAsync("https://verification.didit.me/v3/session/", sessionRequest, cancellationToken);
    //    response.EnsureSuccessStatusCode();

    //    var data = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
    //    var verificationUrl = data.GetProperty("url").GetString() ?? throw new InvestigationException("url missing");

    //    principal.Events.Add(new EventItem("Didit", $"Session created with URL = {verificationUrl}", ip));

    //    await repo.UpsertItemAsync(principal);

    //    return verificationUrl;
    //}

    //[Function("PostDiditWebhook")]
    //public async Task<HttpResponseData> PostDiditWebhook(
    //  [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "public/didit/webhook")] HttpRequestData req, CancellationToken cancellationToken)
    //{
    //    var ip = req.GetUserIP(includePort: true);

    //    var response = req.CreateResponse(System.Net.HttpStatusCode.OK);
    //    await response.WriteStringAsync("ok", cancellationToken);

    //    var bodyRaw = await new StreamReader(req.Body).ReadToEndAsync(cancellationToken);
    //    using var document = JsonDocument.Parse(bodyRaw);
    //    var jsonBody = document.RootElement;

    //    // Headers (case-insensitive in Azure Functions, but keep exact names)
    //    var signature = req.Headers.TryGetValues("X-Signature-V2", out var sigValues) ? sigValues.FirstOrDefault() : null;
    //    var timestamp = req.Headers.TryGetValues("X-Timestamp", out var tsValues) ? tsValues.FirstOrDefault() : null;

    //    if (!DiditVerify.VerifySignatureV2(jsonBody, signature, timestamp, ApiStartup.Configurations.Didit?.SecretKey))
    //    {
    //        var unauthorized = req.CreateResponse(System.Net.HttpStatusCode.Unauthorized);
    //        await unauthorized.WriteStringAsync("invalid signature", cancellationToken);
    //        return unauthorized;
    //    }

    //    var payload = JsonSerializer.Deserialize<DiditResponse>(bodyRaw, JsonSerializerOptions) ?? throw new InvestigationException("invalid payload");
    //    var userId = payload.vendor_data ?? throw new InvestigationException("vendor_data missing");

    //    if (string.Equals(payload.status, "Not Started", StringComparison.OrdinalIgnoreCase)) return response;
    //    if (string.Equals(payload.status, "In Progress", StringComparison.OrdinalIgnoreCase)) return response;
    //    if (string.Equals(payload.status, "Expired", StringComparison.OrdinalIgnoreCase)) return response;

    //    var principalTask = repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken);
    //    var validationTask = repo.ReadItemAsync<ValidationModel>(new MainIdentity(MainType.Validation, userId), cancellationToken);

    //    await Task.WhenAll(principalTask, validationTask);

    //    var principal = await principalTask ?? throw new InvestigationException("principal null");
    //    var validation = await validationTask ?? throw new InvestigationException("validation null");

    //    principal.Events.Add(new EventItem("Didit (Webhooks)", $"Status = {payload.status} for SessionId = {payload.session_id}", ip));

    //    if (string.Equals(payload.status, "Approved", StringComparison.OrdinalIgnoreCase))
    //    {
    //        validation.Kyc = true;

    //        //delete session (required by privacy laws)
    //        var sessionUrl = $"https://verification.didit.me/v3/session/{payload.session_id}/delete/";
    //        using var sessionRequest = new HttpRequestMessage(HttpMethod.Delete, sessionUrl);

    //        sessionRequest.Headers.Add("x-api-key", ApiStartup.Configurations.Didit?.ApiKey);

    //        using var http = factory.CreateClient();
    //        await http.SendAsync(sessionRequest, cancellationToken);
    //    }
    //    else
    //    {
    //        validation.Kyc = false;
    //        req.LogWarning($"verification not succceded (user-id: {userId}): status={payload.status}");
    //    }

    //    var user = payload.decision?.id_verifications?.LastOrDefault();
    //    SafetyModel? safety = null;

    //    if (user == null) throw new InvestigationException("user not found");
    //    if (user.nationality == null) throw new InvestigationException("nationality not found");
    //    if (user.date_of_birth == null) throw new InvestigationException("date_of_birth not found");
    //    if (user.full_name == null) throw new InvestigationException("full_name not found");

    //    safety = await repoSafety.ReadItemAsync<SafetyModel>(new SafetyIdentity(userId), cancellationToken);
    //    safety ??= new SafetyModel(userId);

    //    safety.provider = "didit";
    //    safety.session_id = payload.session_id;
    //    safety.workflow_id = payload.workflow_id;

    //    safety.ComposeHash(user.nationality, user.date_of_birth, user.full_name);

    //    var ipAnalyse = payload?.decision?.ip_analyses?.LastOrDefault();

    //    if (ipAnalyse != null)
    //    {
    //        safety.ip_address = ipAnalyse.ip_address;
    //    }

    //    await Task.WhenAll(
    //        repo.UpsertItemAsync(principal),
    //        repo.UpsertItemAsync(validation),
    //        repoSafety.UpsertItemAsync(safety)
    //    );

    //    return response;
    //}
}