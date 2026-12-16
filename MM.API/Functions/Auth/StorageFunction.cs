using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using MM.API.Core.AI;
using MM.Common.Core.Types;
using MM.Common.Models.Profile;
using MM.Common.Models.Safety;
using MM.Common.Requests;
using static MM.Common.Core.Helper.ImageHelper;

namespace MM.API.Functions.Auth;

public class StorageFunction(CosmosMainRepository repoGen, CosmosSafetyRepository repoSafety, CosmosProfileOffRepository repo, StorageHelper storageHelper, IHttpClientFactory factory)
{
    [Function("StorageUploadPhoto")]
    public async Task<ProfileModel> StorageUploadPhoto(
        [HttpTrigger(AuthorizationLevel.Function, Method.Post, Route = "storage/upload-photo")]
        HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var request = await req.GetBody<PhotoRequest>(cancellationToken);

        var profile = await repo.ReadItemAsync<ProfileModel>(new ProfileIdentity(userId), cancellationToken) ?? throw new NotificationException("Profile not found");
        var currentPictureId = profile.Gallery?.GetPictureId(request.PhotoType);

        using var stream1 = new MemoryStream(request.Buffer);

        profile.Gallery ??= new ProfileGalleryModel();

        var photoId = Guid.NewGuid() + ".jpg";

        profile.Gallery.UpdatePictureId(request.PhotoType, photoId); //reset current photo data

        var responseAdult = await AwsFaceAI.DetectAdultContent(stream1, cancellationToken);

        if (responseAdult.ModerationLabels.Exists(x => x.Confidence >= 80f))
            throw new NotificationException("Image content is inappropriate. Please use another one.");

        var responseFace = await AwsFaceAI.DetectFaces(stream1, cancellationToken);
        var faces = responseFace.FaceDetails;

        if (faces.Count == 0)
            throw new NotificationException("We cannot clearly identify a face in this photo. Please use another one.");

        if (faces.Count > 1)
            throw new NotificationException("Your photo must feature only you.");

        var face = faces.Single();

        if (face.FaceOccluded.Value == true && face.FaceOccluded.Confidence >= 80f)
            throw new NotificationException("Ideally, use a photo where your face is clearly visible.");

        ////todo: improve body detection using labels and bounding boxes, to avoid false positives with photos that have a clear face but no body(e.g.selfies, close - ups, etc.)
        //if (request.PhotoType == PhotoType.Body)
        //{
        //    var responseLabels = await AwsFaceAI.DetectLabels(stream1, cancellationToken);

        //    var personObjects = responseLabels.Labels.Where(l => l.Name == "Person" && l.Confidence >= 80);

        //    if (!personObjects.Any())
        //        throw new NotificationException("We were unable to detect a body in this photo. Please choose a photo that best shows your body.");

        //    if (personObjects.Count() > 1)
        //        throw new NotificationException("We detected more than one person in this photo. Please choose a photo where you are alone.");
        //}

        if (currentPictureId != null) //delete old picture from azure storage
        {
            //if you keep the photo with the same id, the browser cache will not update the photo
            await storageHelper.DeletePhoto(request.PhotoType, currentPictureId, cancellationToken);

            //reset validation flag
            var validation = await repoGen.ReadItemAsync<ValidationModel>(new MainIdentity(MainType.Validation, userId), cancellationToken);
            if (validation != null)
            {
                validation.Gallery = false;
                await repoGen.UpsertItemAsync(validation);
            }
        }

        using var stream2 = new MemoryStream(request.Buffer);

        await storageHelper.UploadPhoto(request.PhotoType, stream2, photoId, cancellationToken);

        profile.UpdatePhoto(profile.Gallery);
        GeneratePhotoSasTokens(profile);

        return await repo.UpsertItemAsync(profile);
    }

    [Function("StorageDeletePhoto")]
    public async Task<ProfileModel> StorageDeletePhoto(
        [HttpTrigger(AuthorizationLevel.Function, Method.Post, Route = "storage/delete-photo/{photoType}")]
        HttpRequestData req, PhotoType photoType, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var profile = await repo.ReadItemAsync<ProfileModel>(new ProfileIdentity(userId), cancellationToken) ?? throw new NotificationException("Profile not found");

        profile.Gallery ??= new ProfileGalleryModel();

        await storageHelper.DeletePhoto(photoType, profile.Gallery.GetPictureId(photoType), cancellationToken);

        profile.Gallery.UpdatePictureId(photoType, pictureId: null); //reset current photo data

        profile.UpdatePhoto(profile.Gallery);
        GeneratePhotoSasTokens(profile);

        //reset validation flag
        var validation = await repoGen.ReadItemAsync<ValidationModel>(new MainIdentity(MainType.Validation, userId), cancellationToken);
        if (validation != null)
        {
            validation.Gallery = false;
            await repoGen.UpsertItemAsync(validation);
        }

        return await repo.UpsertItemAsync(profile);
    }

    [Function("StorageUploadPhotoValidation")]
    public async Task<ValidationModel> UploadPhotoValidation(
       [HttpTrigger(AuthorizationLevel.Function, Method.Post, Route = "storage/upload-photo-validation")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var request = await req.GetBody<PhotoValidationRequest>(cancellationToken);

        var profile = await repo.ReadItemAsync<ProfileModel>(new ProfileIdentity(userId), cancellationToken) ?? throw new NotificationException("Profile not found");
        if (profile == null || string.IsNullOrEmpty(profile.Gallery?.FaceId)) throw new NotificationException("Validation photo not found. Please insert your face photo first.");

        using var http = factory.CreateClient();
        await using var faceStream = await http.GetImageStreamFromUrlAsync(profile.GetPhoto(PhotoType.Face, live: false), cancellationToken);
        await using var bodyStream = await http.GetImageStreamFromUrlAsync(profile.GetPhoto(PhotoType.Body, live: false), cancellationToken);
        using var streamValidation = new MemoryStream(request.Stream);
        var responsFace = await AwsFaceAI.CompareFaces(faceStream, streamValidation, cancellationToken);
        var responsBody = await AwsFaceAI.CompareFaces(bodyStream, streamValidation, cancellationToken);

        if (responsFace.FaceMatches.Count == 0 || responsBody.FaceMatches.Count == 0)
        {
            throw new NotificationException("We were unable to detect a matching face. Make sure both images are clear and show only one person.");
        }

        var face = responsFace.FaceMatches[0];
        var body = responsBody.FaceMatches[0];

        if (face.Similarity < 90 || body.Similarity < 90)
        {
            throw new NotificationException("We were unable to detect a matching face. Make sure both images are clear and show only one person.");
        }

        if (responsFace.UnmatchedFaces.Count > 0)
        {
            throw new NotificationException("More than one face was detected. Please ensure only one person is in the image.");
        }

        var safety = await repoSafety.ReadItemAsync<SafetyModel>(new SafetyIdentity(userId), cancellationToken);
        safety ??= new SafetyModel(userId);

        using var streamStorage = new MemoryStream(request.Stream);

        var idNewPhoto = Guid.NewGuid().ToString();
        var photoName = idNewPhoto + ".jpg";

        await storageHelper.UploadSafetyPhoto(SafetyType.Gallery, streamStorage, photoName, cancellationToken);
        if (safety.GalleryPhotoId.NotEmpty()) await storageHelper.DeleteSafetyPhoto(SafetyType.Gallery, safety.GalleryPhotoId, cancellationToken);

        //todo: remove email and get it from clerk
        safety.GalleryPhotoId = photoName;
        safety.email = request.Email;

        _ = await repoSafety.UpsertItemAsync(safety);

        var validation = await repoGen.ReadItemAsync<ValidationModel>(new MainIdentity(MainType.Validation, userId), cancellationToken);
        validation ??= new ValidationModel(userId);
        validation.Gallery = true;

        return await repoGen.UpsertItemAsync(validation);
    }

    private void GeneratePhotoSasTokens(ProfileModel profile)
    {
        var expiration = DateTimeOffset.UtcNow.AddHours(1);

        profile.GenerateSasTokens(
            storageHelper.GeneratePhotoToken(PhotoType.Face, profile.Gallery?.FaceId, expiration),
            storageHelper.GeneratePhotoToken(PhotoType.Body, profile.Gallery?.BodyId, expiration)
        );
    }
}