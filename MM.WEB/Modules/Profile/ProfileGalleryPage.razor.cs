using Microsoft.AspNetCore.Components;
using MM.Common.Models.Profile;
using MM.Common.Requests;
using MudBlazor;
using static MM.Common.Core.Helper.ImageHelper;

namespace MM.WEB.Modules.Profile
{
    public partial class ProfileGalleryPage
    {
        private ProfileModel? _profile = new(AppStateStatic.UserId);
        public RenderControlState<ProfileModel?> ProfileState { get; set; } = new(initialValue: null, obj => obj == null);

        private MudDialog? MudDialog { get; set; }

        protected override async Task LoadAuthenticatedDataAsync(CancellationToken token)
        {
            _profile = await ProfileApi.Get([ProfileState], token);
        }

        private async Task SelectPicture(PhotoType photoType)
        {
            try
            {
                await DialogService.SelectPicturePopup(photoType,
                    new EventCallbackFactory().Create(this, async ((PhotoType, byte[]) result) => await CroppedPictureChanged(result.Item1, result.Item2)));
            }
            catch (Exception ex)
            {
                await ProcessException(ex);
            }
        }

        private async Task DeletePhotoGallery(PhotoType type)
        {
            try
            {
                _profile = await StorageApi.DeletePhotoGallery(type, Cts.Token);
            }
            catch (Exception ex)
            {
                await ProcessException(ex);
            }
        }

        private async Task CroppedPictureChanged(PhotoType type, byte[] buffer)
        {
            try
            {
                var request = new PhotoRequest { PhotoType = type, Buffer = buffer };

                _profile = await StorageApi.UploadPhoto(request, Cts.Token);

                StateHasChanged();
            }
            catch (Exception ex)
            {
                await ProcessException(ex);
            }
        }
    }
}
