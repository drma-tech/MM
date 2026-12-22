using MM.Common.Models.Profile;
using MM.Common.Requests;
using MM.WEB.Api.Core;
using static MM.Common.Core.Helper.ImageHelper;

namespace MM.WEB.Api;

public class StorageApi(IHttpClientFactory factory) : ApiCosmos<ProfileModel>(factory, ApiType.Authenticated, key: null, ["profile", "profile-validation"], ApiContext.Default.ProfileModel)
{
    public async Task<ProfileModel?> UploadPhoto(PhotoRequest request, CancellationToken cancellationToken)
    {
        SetNewVersion();
        return await PostAsync("storage/upload-photo", request, ApiContext.Default.PhotoRequest, states: [], cancellationToken);
    }

    public async Task<ProfileModel?> DeletePhotoGallery(PhotoType photoType, CancellationToken cancellationToken)
    {
        SetNewVersion();
        return await PostAsync($"storage/delete-photo/{(int)photoType}", null, ApiContext.Default.ProfileModel, states: [], cancellationToken);
    }
}