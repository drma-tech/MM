using Clerk.BackendAPI;
using Clerk.BackendAPI.Models.Operations;
using MM.Common.Core.Types;
using MM.Common.Models.Auth;
using MM.Common.Models.Profile;
using MM.Common.Models.Safety;
using System.Text;
using System.Text.Json;

namespace MM.API.Services
{
    internal static class UserService
    {
        public static async Task DeleteUser(CosmosMainRepository repo, CosmosProfileOffRepository repoOff, CosmosProfileOnRepository repoOn, CosmosSafetyRepository repoSafety, CosmosColdRepository repoCold,
            IHttpClientFactory factory, StorageHelper storageHelper, string? userId, bool deleteClerk, CancellationToken cancellationToken)
        {
            if (userId.Empty()) throw new InvestigationException("UserId is empty");

            var principal = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken);

            if (principal != null && principal.StripeCustomerId.NotEmpty())
            {
                var service = new Stripe.CustomerService();
                await service.DeleteAsync(principal.StripeCustomerId, cancellationToken: cancellationToken);
            }

            if (principal != null)
            {
                await repo.DeleteItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId));
            }

            var myLogins = await repoCold.ReadItemAsync<AuthLogin>(new ColdIdentity(ColdType.Login, userId), cancellationToken);
            if (myLogins != null)
            {
                await repoCold.DeleteItemAsync<AuthLogin>(new ColdIdentity(ColdType.Login, userId));
            }

            var myProfileOff = await repoOff.ReadItemAsync<ProfileModel>(new ProfileIdentity(userId), cancellationToken);
            if (myProfileOff != null)
            {
                if (myProfileOff.Gallery?.FaceId != null) await storageHelper.DeletePhoto(ImageHelper.PhotoType.Face, myProfileOff.Gallery.FaceId, cancellationToken);
                if (myProfileOff.Gallery?.BodyId != null) await storageHelper.DeletePhoto(ImageHelper.PhotoType.Body, myProfileOff.Gallery.BodyId, cancellationToken);

                await repoOff.DeleteItemAsync<ProfileModel>(new ProfileIdentity(userId));
            }

            var myProfileOn = await repoOn.ReadItemAsync<ProfileModel>(new ProfileIdentity(userId), cancellationToken);
            if (myProfileOn != null)
            {
                if (myProfileOn.Gallery?.FaceId != null) await storageHelper.DeletePhoto(ImageHelper.PhotoType.Face, myProfileOn.Gallery.FaceId, cancellationToken);
                if (myProfileOn.Gallery?.BodyId != null) await storageHelper.DeletePhoto(ImageHelper.PhotoType.Body, myProfileOn.Gallery.BodyId, cancellationToken);

                await repoOn.DeleteItemAsync<ProfileModel>(new ProfileIdentity(userId));
            }

            //todo: delete also safety photos

            await repo.DeleteItemAsync<FilterModel>(new MainIdentity(MainType.Filter, userId));
            await repo.DeleteItemAsync<SettingModel>(new MainIdentity(MainType.Setting, userId));
            await repo.DeleteItemAsync<MySuggestionsModel>(new MainIdentity(MainType.Suggestions, userId));
            await repo.DeleteItemAsync<MyLikesModel>(new MainIdentity(MainType.Likes, userId));
            await repo.DeleteItemAsync<MyMatchesModel>(new MainIdentity(MainType.Matches, userId));

            //todo: interactions belongs to two users. decide what to do.
            //var myInteractions = await repo.Get<InteractionModel>(DocumentType.Interaction, userId, cancellationToken);
            //await repo.Delete(myInteractions, cancellationToken);

            await repo.DeleteItemAsync<ValidationModel>(new MainIdentity(MainType.Validation, userId));

            //delete didit data if exists
            var safety = await repoSafety.ReadItemAsync<SafetyModel>(new SafetyIdentity(userId), cancellationToken);
            if (safety != null)
            {
                using var http = factory.CreateClient();

                //todo: delete only after 6/12 months
                if (safety.Id.NotEmpty())
                {
                    var userUrl = "https://verification.didit.me/v3/users/delete/";
                    var payload = new
                    {
                        vendor_data_list = new[] { safety.Id },
                    };

                    using var userRequest = new HttpRequestMessage(HttpMethod.Post, userUrl);

                    userRequest.Headers.Add("x-api-key", ApiStartup.Configurations.Didit?.ApiKey);
                    userRequest.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

                    await http.SendAsync(userRequest, cancellationToken);
                }
            }

            if (deleteClerk)
            {
                await DeleteClerkUser(userId);
            }

            //todo: delete userjot account if exists

            //todo: delete jobs records if exists
        }

        public static async Task DeleteClerkUser(string userId)
        {
            var sdk = new ClerkBackendApi(bearerAuth: ApiStartup.Configurations.ClerkAuth!.SecretKey);
            await sdk.Users.DeleteAsync(userId);
        }

#pragma warning disable MA0016 // Prefer using collection abstraction instead of implementation
        public static async Task<GetUserListResponse> ListClerkUsers(List<string>? userIds)
#pragma warning restore MA0016 // Prefer using collection abstraction instead of implementation
        {
            var sdk = new ClerkBackendApi(bearerAuth: ApiStartup.Configurations.ClerkAuth!.SecretKey);

            var request = new GetUserListRequest() { UserId = userIds, Limit = 100 };
            return await sdk.Users.ListAsync(request);
        }
    }
}