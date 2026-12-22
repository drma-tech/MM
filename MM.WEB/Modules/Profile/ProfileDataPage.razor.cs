using FluentValidation;
using Microsoft.AspNetCore.Components;
using MM.Common.Models.Profile;
using MM.Common.Models.Profile.Core;
using MM.WEB.Api.Modules.Cosmos.Authenticated;
using MM.WEB.Core.Component;
using MudBlazor;
using MudBlazor.Utilities;

namespace MM.WEB.Modules.Profile;

public partial class ProfileDataPage : PageCore<ProfileDataPage>
{
    [Inject] protected PrincipalApi PrincipalApi { get; set; } = default!;
    [Inject] protected ProfileApi ProfileApi { get; set; } = default!;
    [Inject] protected MapApi MapApi { get; set; } = default!;

    private ProfileModel? Profile { get; set; }
    public RenderControlState<ProfileModel?> State { get; set; } = new(initialValue: null, obj => obj == null);

    private MudDialog? MudDialog { get; set; }

    private bool _BioExpanded;

    private bool _LifeExpanded;

    private MudForm? _form;
    private bool IsDirty { get; set; }

    protected override void OnInitialized()
    {
        AppStateStatic.LocationChanged.Subscribe(async location =>
        {
            if (location is GeoLocation geoLocation)
            {
                await UpdateLocation(Profile!, geoLocation);
                StateHasChanged();
            }
        }, Cts.Token);
    }

#pragma warning disable MA0051 // Method is too long
    protected override async Task LoadAuthenticatedDataAsync(CancellationToken token)
#pragma warning restore MA0051 // Method is too long
    {
        State.StartLoading?.Invoke(null);

        Profile = await ProfileApi.Get(states: [], token);

        if (Profile == null && AppStateStatic.IsAuthenticated)
        {
            await ShowWarning(Translations.Module.Profile.BasicRequired);
        }

        Profile ??= new ProfileModel(AppStateStatic.UserId)
        {
            GenderIdentities = [GenderIdentity.Cisgender],
            SexualOrientations = [SexualOrientation.Heterosexual],
            //BirthDate = DateTime.UtcNow.Date,
            Diet = Diet.Omnivore,
        };

        State.FinishLoading?.Invoke(Profile);
    }

    private async Task SetLocation(ProfileModel profile)
    {
        try
        {
            if (profile != null)
            {
                await JsRuntime.Utils().UpdateLocation(Cts.Token);
            }
        }
        catch (Exception ex)
        {
            await ProcessException(ex);
        }
    }

    private async Task UpdateLocation(ProfileModel profile, GeoLocation? gps)
    {
        try
        {
            if (gps != null)
            {
                var here = await MapApi.GetLocationHere(gps.Latitude, gps.Longitude, Cts.Token);
                if (here != null && here.items.Count != 0)
                {
                    var address = here.items.First().address;
                    profile.Country = address?.GetCountry();
                    profile.State = address?.GetState();
                    profile.City = address?.GetCity();
                }

                if (gps.Accuracy > 1000) await ShowInfo(Translations.Module.Profile.GpsNotAccurate);
            }
            else
            {
                await ShowWarning(Translations.Module.Profile.UnableDetectGps);
            }
        }
        catch (Exception ex)
        {
            await ProcessException(ex);
        }
    }

    private async Task SaveHandle()
    {
        try
        {
            if (Profile == null) throw new InvalidOperationException("Profile is null");
            Profile.SanitizeOpenTextFields();

            var validator = new ProfileValidation();

            var result = await validator.ValidateAsync(Profile, options => options.IncludeRuleSets(nameof(Category.BASIC)), Cts.Token);

            if (result.IsValid)
            {
                State.StartProcessing?.Invoke(null);
                Profile = await ProfileApi.Update(Profile, Cts.Token);
                State.FinishProcessing?.Invoke(Profile);

                IsDirty = false; StateHasChanged();

                Navigation.NavigateTo($"/{Culture}/profile");
            }
            else
            {
                var message = result.Errors[0].ErrorMessage;

                await ShowWarning(message);

                if (message.Contains("spam-like", StringComparison.OrdinalIgnoreCase))
                {
                    await ProcessException(new NotificationException(Translations.Notification.SpamLike, new ValidationException(Profile.Description)), showMessage: false);
                }
            }
        }
        catch (Exception ex)
        {
            await ProcessException(ex);
        }
    }

    private async Task ShowErrors(ProfileModel? model)
    {
        if (model == null) return;

        var validator = new ProfileValidation();

        var result = await validator.ValidateAsync(model, options => options.IncludeAllRuleSets(), Cts.Token);

        if (!result.IsValid) await ShowWarning(result.Errors[0].ErrorMessage);
    }

    private void OnFieldChanged(FormFieldChangedEventArgs args)
    {
        IsDirty = true;
    }

    private void CountryChanged(Country? country)
    {
        if (Profile == null) return;

        Profile.Nationality = country;
        Profile.Languages = country.GetLanguages().ToHashSet();
    }
}